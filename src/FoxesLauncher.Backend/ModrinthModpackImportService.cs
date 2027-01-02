using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// 导入本地 Modrinth 整合包（.mrpack，formatVersion 1）：读取 modrinth.index.json，
/// 自动安装声明的 Minecraft 与加载器，下载并校验整合包文件，解压 overrides / client-overrides。
/// 只写目标实例目录与 Minecraft/加载器安装所需的版本目录；不修改系统 Java 或其它实例。
/// </summary>
public sealed class ModrinthModpackImportService : IModpackImportService
{
    public const string IndexFileName = "modrinth.index.json";

    private const string UserAgent = ModrinthService.UserAgent;
    private const long MaxArchiveBytes = 512L * 1024 * 1024;
    private const long MaxIndexBytes = 8L * 1024 * 1024;
    private const long MaxPackFileBytes = 512L * 1024 * 1024;
    private const long MaxPackTotalBytes = 4L * 1024 * 1024 * 1024;
    private const long MaxOverrideFileBytes = 256L * 1024 * 1024;
    private const long MaxOverridesTotalBytes = 512L * 1024 * 1024;
    private const int MaxPackFiles = 2000;
    private const int MaxOverrideFiles = 2000;
    private const int MaxArchiveEntries = 6000;
    private const int MaxDownloadsPerFile = 8;
    private const int FileDownloadTimeoutSeconds = 180;
    private const int MaxNameLength = 80;
    private const int MaxVersionLength = 40;
    private const int MaxVersionIdLength = 128;

    // 进度分段：Minecraft 安装 0–45%，加载器安装 45–60%，整合包文件 60–92%，overrides 92–100%。
    private const double MinecraftPhaseEnd = 0.45;
    private const double LoaderPhaseEnd = 0.60;
    private const double FilesPhaseEnd = 0.92;

    private static readonly Regex Sha1Regex = new("^[0-9a-fA-F]{40}$", RegexOptions.Compiled);
    private static readonly Regex Sha512Regex = new("^[0-9a-fA-F]{128}$", RegexOptions.Compiled);
    private static readonly char[] InvalidPathSegmentChars = ['<', '>', ':', '"', '|', '?', '*'];
    private static readonly char[] InvalidVersionIdChars = ['/', '\\', ':', '*', '?', '"', '<', '>', '|'];
    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private static readonly (string Key, GameLoaderKind Loader)[] LoaderKeys =
    [
        ("fabric-loader", GameLoaderKind.Fabric),
        ("quilt-loader", GameLoaderKind.Quilt),
        ("forge", GameLoaderKind.Forge),
        ("neoforge", GameLoaderKind.NeoForge)
    ];

    private readonly IGameInstallService _installService;
    private readonly ILoaderInstallService _loaderInstallService;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<ModrinthModpackImportService> _logger;

    public ModrinthModpackImportService(
        IGameInstallService installService,
        ILoaderInstallService loaderInstallService,
        IHttpClientFactory httpClientFactory,
        ILogger<ModrinthModpackImportService> logger)
    {
        _installService = installService;
        _loaderInstallService = loaderInstallService;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<ModpackImportResult> ImportAsync(
        ModpackImportRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var packPath = (request.ModpackFilePath ?? string.Empty).Trim();
        if (packPath.Length == 0)
            return ModpackImportResult.Failure("请填写 .mrpack 文件的完整路径。");
        if (!Path.IsPathFullyQualified(packPath))
            return ModpackImportResult.Failure("整合包文件路径必须是绝对路径。");
        if (!packPath.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase))
            return ModpackImportResult.Failure("只支持 Modrinth 整合包（.mrpack）文件。");

        var gameDirectory = request.GameDirectory ?? string.Empty;
        if (string.IsNullOrWhiteSpace(gameDirectory) || !Path.IsPathFullyQualified(gameDirectory))
            return ModpackImportResult.Failure("游戏目录必须是绝对路径。");
        if (!Enum.IsDefined(request.DownloadSource))
            return ModpackImportResult.Failure("不支持的下载源。");

        string root;
        try
        {
            root = ProjBobcatGameLauncher.NormalizeDirectory(gameDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return ModpackImportResult.Failure("游戏目录路径无效：" + SafeError(exception));
        }

        FileInfo info;
        try
        {
            info = new FileInfo(packPath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return ModpackImportResult.Failure("整合包文件路径无效：" + SafeError(exception));
        }

        if (!info.Exists)
            return ModpackImportResult.Failure($"整合包文件不存在：{packPath}");
        if (info.Length <= 0)
            return ModpackImportResult.Failure("整合包文件为空，无法导入。");
        if (info.Length > MaxArchiveBytes)
            return ModpackImportResult.Failure($"整合包文件过大（上限 {MaxArchiveBytes / 1024 / 1024} MB），无法导入。");

        ZipArchive archive;
        try
        {
            archive = ZipFile.OpenRead(packPath);
        }
        catch (InvalidDataException)
        {
            return ModpackImportResult.Failure("无法打开整合包：文件不是有效的 .mrpack（zip）归档。");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return ModpackImportResult.Failure("无法读取整合包文件：" + SafeError(exception));
        }

        using (archive)
        {
            return await ImportArchiveAsync(request, root, archive, progress, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<ModpackImportResult> ImportArchiveAsync(
        ModpackImportRequest request,
        string root,
        ZipArchive archive,
        IProgress<InstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (archive.Entries.Count > MaxArchiveEntries)
            return ModpackImportResult.Failure($"整合包归档条目过多（{archive.Entries.Count} 个，上限 {MaxArchiveEntries}）。");

        var indexEntry = archive.Entries.FirstOrDefault(entry =>
            !entry.FullName.Contains('/') &&
            !entry.FullName.Contains('\\') &&
            string.Equals(entry.FullName, IndexFileName, StringComparison.OrdinalIgnoreCase));
        if (indexEntry is null)
            return ModpackImportResult.Failure("整合包缺少 modrinth.index.json，无法导入。");

        string? indexJson;
        try
        {
            indexJson = await ReadEntryTextAsync(indexEntry, MaxIndexBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            return ModpackImportResult.Failure("读取整合包索引失败：" + SafeError(exception));
        }

        if (indexJson is null)
            return ModpackImportResult.Failure("整合包索引过大（上限 8 MB），无法导入。");

        IndexData index;
        try
        {
            index = ParseIndex(indexJson);
        }
        catch (PackValidationException exception)
        {
            return ModpackImportResult.Failure(exception.Message);
        }

        List<RawOverride> overrides;
        try
        {
            overrides = CollectOverrides(archive);
        }
        catch (PackValidationException exception)
        {
            return ModpackImportResult.Failure(exception.Message);
        }

        var customName = string.IsNullOrWhiteSpace(request.InstanceName) ? null : request.InstanceName.Trim();
        if (customName is not null && !InstallRequestValidator.IsSafeVersionId(customName))
            return ModpackImportResult.Failure(
                "实例名包含无效字符（不能包含 / \\ : * ? \" < > | 或控制字符，首尾不能有空白，长度不超过 128）。",
                string.Empty,
                index.Name);

        string targetId;
        string? loaderRequestedVersionId;
        if (index.Loader is GameLoaderKind.Forge or GameLoaderKind.NeoForge)
        {
            var defaultId = new LoaderInstallRequest
            {
                MinecraftVersion = index.MinecraftVersion,
                Loader = index.Loader,
                LoaderVersion = index.LoaderVersion
            }.DefaultVersionId;
            if (customName is not null && !string.Equals(customName, defaultId, StringComparison.OrdinalIgnoreCase))
            {
                return ModpackImportResult.Failure(
                    $"{LoaderDisplayName(index.Loader)} 官方安装器使用固定的实例名“{defaultId}”，请将实例名留空或填写该名称。",
                    defaultId,
                    index.Name);
            }

            targetId = defaultId;
            loaderRequestedVersionId = customName;
        }
        else
        {
            targetId = customName ?? BuildDefaultInstanceId(
                index.Name,
                index.PackVersion,
                index.MinecraftVersion,
                index.Loader,
                index.LoaderVersion);
            loaderRequestedVersionId = targetId;
        }

        if (!InstallRequestValidator.IsSafeVersionId(targetId) || IsReservedDeviceName(targetId))
            return ModpackImportResult.Failure("实例名无效或为系统保留名，请修改实例名后重试。", string.Empty, index.Name);
        if (string.Equals(targetId, index.MinecraftVersion, StringComparison.OrdinalIgnoreCase))
            return ModpackImportResult.Failure("实例名不能与 Minecraft 原版版本名相同，请修改实例名后重试。", targetId, index.Name);

        var pathSafetyError = ValidateTargetPaths(index, overrides, targetId);
        if (pathSafetyError is not null)
            return ModpackImportResult.Failure(pathSafetyError, targetId, index.Name);

        var versionsRoot = Path.Combine(root, "versions");
        try
        {
            Directory.CreateDirectory(versionsRoot);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ModpackImportResult.Failure("无法创建 versions 目录：" + SafeError(exception), targetId, index.Name);
        }

        // 1. Minecraft 原版（已安装时 InstallVersionAsync 只补全缺失文件）。
        Report(progress, InstallStage.Preparing, $"正在安装 Minecraft {index.MinecraftVersion}（整合包：{index.Name}）…", 0.0);
        InstallResult mcResult;
        try
        {
            mcResult = await _installService.InstallVersionAsync(
                new InstallVersionRequest
                {
                    GameDirectory = root,
                    VersionId = index.MinecraftVersion,
                    DownloadSource = request.DownloadSource
                },
                MapProgress(progress, 0.0, MinecraftPhaseEnd),
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }

        if (!mcResult.Succeeded)
        {
            _logger.LogWarning(
                "导入整合包失败：安装 Minecraft {MinecraftVersion} 失败：{ErrorMessage}",
                index.MinecraftVersion,
                SensitiveDataRedactor.RedactAndTruncate(mcResult.ErrorMessage ?? string.Empty, 300));
            return ModpackImportResult.Failure(
                $"安装 Minecraft {index.MinecraftVersion} 失败：{mcResult.ErrorMessage ?? "未知错误。"}",
                targetId,
                index.Name);
        }

        // 2. 加载器（Fabric/Quilt 使用选定实例名；Forge/NeoForge 官方安装器使用固定实例名）。
        var loaderName = LoaderDisplayName(index.Loader);
        Report(progress, InstallStage.Preparing, $"正在安装 {loaderName} {index.LoaderVersion}…", MinecraftPhaseEnd);
        InstallResult loaderResult;
        try
        {
            loaderResult = await _loaderInstallService.InstallLoaderAsync(
                new LoaderInstallRequest
                {
                    GameDirectory = root,
                    MinecraftVersion = index.MinecraftVersion,
                    Loader = index.Loader,
                    LoaderVersion = index.LoaderVersion,
                    VersionId = loaderRequestedVersionId,
                    DownloadSource = request.DownloadSource,
                    JavaExecutablePath = string.IsNullOrWhiteSpace(request.JavaExecutablePath)
                        ? null
                        : request.JavaExecutablePath.Trim()
                },
                MapProgress(progress, MinecraftPhaseEnd, LoaderPhaseEnd - MinecraftPhaseEnd),
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }

        if (!loaderResult.Succeeded)
        {
            _logger.LogWarning(
                "导入整合包失败：安装 {Loader} {LoaderVersion} 失败：{ErrorMessage}",
                loaderName,
                index.LoaderVersion,
                SensitiveDataRedactor.RedactAndTruncate(loaderResult.ErrorMessage ?? string.Empty, 300));
            return ModpackImportResult.Failure(
                $"安装 {loaderName} {index.LoaderVersion} 失败：{loaderResult.ErrorMessage ?? "未知错误。"}",
                targetId,
                index.Name);
        }

        if (!string.IsNullOrWhiteSpace(loaderResult.VersionId))
            targetId = loaderResult.VersionId.Trim();

        var finalCheck = InstallRequestValidator.IsSafeVersionId(targetId) && !IsReservedDeviceName(targetId)
            ? ValidateTargetPaths(index, overrides, targetId)
            : "加载器安装返回了无效的实例名，已停止导入。";
        if (finalCheck is not null)
            return ModpackImportResult.Failure(finalCheck, targetId, index.Name);

        var instanceDir = Path.Combine(versionsRoot, targetId);
        try
        {
            Directory.CreateDirectory(instanceDir);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ModpackImportResult.Failure("无法创建实例目录：" + SafeError(exception), targetId, index.Name);
        }

        if ((File.GetAttributes(instanceDir) & FileAttributes.ReparsePoint) != 0)
            return ModpackImportResult.Failure("实例目录是链接/联接形式，已停止导入以保护现有文件。", targetId, index.Name);

        var downloaded = 0;
        var skipped = 0;
        var overrideFiles = 0;
        long downloadedBytes = 0;
        var fileTotal = index.Files.Count;

        ModpackImportResult FailPartial(string message) => new()
        {
            Succeeded = false,
            ErrorMessage = message,
            VersionId = targetId,
            ModpackName = index.Name,
            ModpackVersion = index.PackVersion,
            MinecraftVersion = index.MinecraftVersion,
            Loader = index.Loader,
            LoaderVersion = index.LoaderVersion,
            PlannedFileCount = fileTotal,
            DownloadedFiles = downloaded,
            SkippedFiles = skipped,
            UnsupportedFiles = index.UnsupportedFiles,
            OverrideFiles = overrideFiles,
            DownloadedBytes = downloadedBytes
        };

        // 3. 整合包文件（required / optional；unsupported 已在解析时忽略）。
        if (fileTotal > 0)
        {
            Report(
                progress,
                InstallStage.VersionFiles,
                $"正在下载整合包文件（共 {fileTotal} 个，{FormatByteSize(index.TotalBytes)}）…",
                LoaderPhaseEnd);
        }

        for (var i = 0; i < fileTotal; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = index.Files[i];
            var targetPath = SafePath.ResolveUnder(instanceDir, file.RelativePath);
            if (targetPath is null)
                return FailPartial($"整合包文件路径越界：{file.RelativePath}。");

            var fraction = LoaderPhaseEnd + (i + 1) / (double)fileTotal * (FilesPhaseEnd - LoaderPhaseEnd);
            if (await MatchesExistingAsync(targetPath, file, cancellationToken).ConfigureAwait(false))
            {
                skipped++;
                Report(progress, InstallStage.VersionFiles, $"整合包文件已存在且校验通过，跳过（{i + 1}/{fileTotal}）：{file.RelativePath}", fraction);
                continue;
            }

            var parentDirectory = Path.GetDirectoryName(targetPath);
            if (string.IsNullOrEmpty(parentDirectory))
                return FailPartial($"整合包文件路径无效：{file.RelativePath}。");

            try
            {
                Directory.CreateDirectory(parentDirectory);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return FailPartial($"无法创建整合包文件目录：{SafeError(exception)}");
            }

            var tempPath = Path.Combine(parentDirectory, $".{Path.GetFileName(targetPath)}.{Guid.NewGuid():N}.part");
            try
            {
                var downloadError = await DownloadVerifiedAsync(file, tempPath, cancellationToken).ConfigureAwait(false);
                if (downloadError is not null)
                    return FailPartial($"下载整合包文件 {file.RelativePath} 失败：{downloadError}");

                try
                {
                    File.Move(tempPath, targetPath, overwrite: true);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    return FailPartial($"写入整合包文件 {file.RelativePath} 失败：{SafeError(exception)}");
                }
            }
            finally
            {
                TryDeleteFile(tempPath);
            }

            downloaded++;
            downloadedBytes += file.Size;
            Report(progress, InstallStage.VersionFiles, $"正在下载整合包文件（{i + 1}/{fileTotal}）：{file.RelativePath}", fraction);
        }

        Report(
            progress,
            InstallStage.VersionFiles,
            $"整合包文件处理完成（下载 {downloaded} 个，跳过 {skipped} 个）",
            FilesPhaseEnd);

        // 4. overrides 先写、client-overrides 后写，覆盖实例内同名文件（版本 JSON 与 versions/ 受保护）。
        var orderedOverrides = overrides.OrderBy(item => item.IsClient ? 1 : 0).ToList();
        if (orderedOverrides.Count > 0)
        {
            Report(progress, InstallStage.Assets, $"正在解压整合包覆盖文件（共 {orderedOverrides.Count} 个）…", FilesPhaseEnd);
        }

        for (var i = 0; i < orderedOverrides.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = orderedOverrides[i];
            var targetPath = SafePath.ResolveUnder(instanceDir, item.RelativePath);
            if (targetPath is null)
                return FailPartial($"整合包覆盖文件路径越界：{item.RelativePath}。");

            var fraction = FilesPhaseEnd + (i + 1) / (double)orderedOverrides.Count * (1.0 - FilesPhaseEnd);
            var parentDirectory = Path.GetDirectoryName(targetPath);
            if (string.IsNullOrEmpty(parentDirectory))
                return FailPartial($"整合包覆盖文件路径无效：{item.RelativePath}。");

            var tempPath = Path.Combine(parentDirectory, $".{Path.GetFileName(targetPath)}.{Guid.NewGuid():N}.part");
            try
            {
                Directory.CreateDirectory(parentDirectory);
                await using (var source = item.Entry.Open())
                await using (var destination = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    var buffer = new byte[81920];
                    long written = 0;
                    int read;
                    while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        written += read;
                        if (written > MaxOverrideFileBytes)
                            throw new InvalidDataException("覆盖文件实际大小超过上限。");
                        await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    }
                }

                File.Move(tempPath, targetPath, overwrite: true);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return FailPartial($"解压整合包覆盖文件 {item.RelativePath} 失败：{SafeError(exception)}");
            }
            finally
            {
                TryDeleteFile(tempPath);
            }

            overrideFiles++;
            Report(progress, InstallStage.Assets, $"正在解压覆盖文件（{i + 1}/{orderedOverrides.Count}）：{item.RelativePath}", fraction);
        }

        if (orderedOverrides.Count == 0)
            Report(progress, InstallStage.Assets, "整合包没有需要解压的覆盖文件", FilesPhaseEnd);

        Report(progress, InstallStage.Completed, $"整合包“{index.Name}”导入完成", 1.0);
        _logger.LogInformation(
            "已导入 Modrinth 整合包“{ModpackName} {ModpackVersion}”到实例 {VersionId}：Minecraft {MinecraftVersion}，{Loader} {LoaderVersion}；下载 {DownloadedFiles} 个文件（{DownloadedBytes} 字节），跳过 {SkippedFiles} 个，忽略 {UnsupportedFiles} 个不支持的文件，解压 {OverrideFiles} 个覆盖文件",
            index.Name,
            index.PackVersion,
            targetId,
            index.MinecraftVersion,
            loaderName,
            index.LoaderVersion,
            downloaded,
            downloadedBytes,
            skipped,
            index.UnsupportedFiles,
            overrideFiles);

        return ModpackImportResult.Success(
            targetId,
            index.Name,
            index.PackVersion,
            index.MinecraftVersion,
            index.Loader,
            index.LoaderVersion,
            fileTotal,
            downloaded,
            skipped,
            index.UnsupportedFiles,
            overrideFiles,
            downloadedBytes);
    }

    private static IndexData ParseIndex(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw new PackValidationException("整合包索引不是有效的 JSON。");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new PackValidationException("整合包索引格式无效：根节点不是对象。");

            if (!root.TryGetProperty("formatVersion", out var formatVersion) ||
                formatVersion.ValueKind != JsonValueKind.Number ||
                !formatVersion.TryGetInt32(out var format) ||
                format != 1)
            {
                throw new PackValidationException("整合包格式不受支持：仅支持 Modrinth 整合包 formatVersion 1。");
            }

            if (!TryGetString(root, "game", out var game) ||
                !string.Equals(game?.Trim(), "minecraft", StringComparison.OrdinalIgnoreCase))
            {
                throw new PackValidationException("只支持 Minecraft（game = minecraft）的 Modrinth 整合包。");
            }

            var name = TryGetString(root, "name", out var rawName) && !string.IsNullOrWhiteSpace(rawName)
                ? rawName.Trim()
                : "未命名整合包";
            if (name.Length > 120)
                name = name[..120];

            var packVersion = TryGetString(root, "versionId", out var rawPackVersion)
                ? rawPackVersion?.Trim() ?? string.Empty
                : string.Empty;

            if (!root.TryGetProperty("dependencies", out var dependencies) || dependencies.ValueKind != JsonValueKind.Object)
                throw new PackValidationException("整合包索引缺少 dependencies。");
            if (!TryGetString(dependencies, "minecraft", out var rawMinecraft) ||
                !InstallRequestValidator.IsSafeVersionId(rawMinecraft?.Trim()))
            {
                throw new PackValidationException("整合包未声明有效的 Minecraft 版本。");
            }

            var minecraftVersion = rawMinecraft?.Trim() ?? string.Empty;
            var declaredLoaders = new List<(GameLoaderKind Loader, string Version)>();
            foreach (var (key, loader) in LoaderKeys)
            {
                if (!dependencies.TryGetProperty(key, out var versionElement))
                    continue;
                if (versionElement.ValueKind != JsonValueKind.String)
                    throw new PackValidationException($"整合包声明的 {key} 版本无效。");
                var loaderVersion = versionElement.GetString()?.Trim() ?? string.Empty;
                if (!InstallRequestValidator.IsSafeVersionId(loaderVersion))
                    throw new PackValidationException($"整合包声明的 {key} 版本无效。");
                declaredLoaders.Add((loader, loaderVersion));
            }

            if (declaredLoaders.Count == 0)
                throw new PackValidationException("整合包未声明受支持的加载器（Fabric / Quilt / Forge / NeoForge）。");
            if (declaredLoaders.Count > 1)
                throw new PackValidationException("整合包同时声明了多个加载器，无法确定要安装的加载器。");

            var (chosenLoader, chosenLoaderVersion) = declaredLoaders[0];

            if (!root.TryGetProperty("files", out var filesElement) || filesElement.ValueKind != JsonValueKind.Array)
                throw new PackValidationException("整合包索引缺少 files 数组。");

            var declaredFileCount = filesElement.GetArrayLength();
            if (declaredFileCount > MaxPackFiles)
                throw new PackValidationException($"整合包包含的文件过多（{declaredFileCount} 个，上限 {MaxPackFiles}）。");

            var files = new List<PackFile>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unsupportedFiles = 0;
            long totalBytes = 0;

            foreach (var item in filesElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    throw new PackValidationException("整合包 files 中存在格式无效的条目。");

                if (!TryGetString(item, "path", out var rawPath) || !TryNormalizeRelativePath(rawPath, out var relativePath))
                    throw new PackValidationException($"整合包包含不安全的文件路径：{rawPath ?? "(空)"}。");

                var clientEnvironment = "required";
                if (item.TryGetProperty("env", out var envElement) && envElement.ValueKind == JsonValueKind.Object &&
                    envElement.TryGetProperty("client", out var clientElement))
                {
                    if (clientElement.ValueKind != JsonValueKind.String)
                        throw new PackValidationException($"整合包文件 {relativePath} 的 env.client 无效。");
                    clientEnvironment = clientElement.GetString()?.Trim().ToLowerInvariant() ?? string.Empty;
                }

                if (clientEnvironment is not ("required" or "optional" or "unsupported"))
                    throw new PackValidationException($"整合包文件 {relativePath} 的 env.client 无效：{clientEnvironment}。");

                if (clientEnvironment == "unsupported")
                {
                    unsupportedFiles++;
                    continue;
                }

                if (!seenPaths.Add(relativePath))
                    throw new PackValidationException($"整合包包含重复的文件路径：{relativePath}。");

                if (!item.TryGetProperty("hashes", out var hashes) || hashes.ValueKind != JsonValueKind.Object ||
                    !TryGetString(hashes, "sha1", out var sha1) || string.IsNullOrEmpty(sha1) || !Sha1Regex.IsMatch(sha1))
                {
                    throw new PackValidationException($"整合包文件 {relativePath} 缺少有效的 SHA1。");
                }

                string? sha512 = null;
                if (hashes.TryGetProperty("sha512", out var sha512Element))
                {
                    if (sha512Element.ValueKind != JsonValueKind.String ||
                        !Sha512Regex.IsMatch(sha512Element.GetString() ?? string.Empty))
                    {
                        throw new PackValidationException($"整合包文件 {relativePath} 的 SHA512 无效。");
                    }

                    sha512 = sha512Element.GetString();
                }

                if (!item.TryGetProperty("fileSize", out var sizeElement) ||
                    sizeElement.ValueKind != JsonValueKind.Number ||
                    !sizeElement.TryGetInt64(out var fileSize) ||
                    fileSize <= 0 ||
                    fileSize > MaxPackFileBytes)
                {
                    throw new PackValidationException($"整合包文件 {relativePath} 的 fileSize 无效（需为 1 字节到 512 MB）。");
                }

                if (!item.TryGetProperty("downloads", out var downloadsElement) || downloadsElement.ValueKind != JsonValueKind.Array)
                    throw new PackValidationException($"整合包文件 {relativePath} 缺少 downloads 数组。");

                var urls = new List<string>();
                foreach (var urlElement in downloadsElement.EnumerateArray())
                {
                    if (urlElement.ValueKind != JsonValueKind.String)
                        continue;
                    var url = urlElement.GetString()?.Trim();
                    if (string.IsNullOrEmpty(url) ||
                        !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                        !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                        uri.Scheme != Uri.UriSchemeHttps)
                    {
                        continue;
                    }

                    if (!urls.Contains(url, StringComparer.Ordinal))
                        urls.Add(url);
                    if (urls.Count >= MaxDownloadsPerFile)
                        break;
                }

                if (urls.Count == 0)
                    throw new PackValidationException($"整合包文件 {relativePath} 没有可用的 HTTPS 下载地址。");

                totalBytes += fileSize;
                if (totalBytes > MaxPackTotalBytes)
                    throw new PackValidationException("整合包文件总大小超过上限（4 GB），无法导入。");

                files.Add(new PackFile(relativePath, sha1.ToLowerInvariant(), sha512?.ToLowerInvariant(), fileSize, urls));
            }

            return new IndexData(
                name,
                packVersion,
                minecraftVersion,
                chosenLoader,
                chosenLoaderVersion,
                files,
                unsupportedFiles,
                totalBytes);
        }
    }

    private static List<RawOverride> CollectOverrides(ZipArchive archive)
    {
        var result = new List<RawOverride>();
        long totalBytes = 0;
        foreach (var entry in archive.Entries)
        {
            var fullName = entry.FullName;
            if (fullName.EndsWith('/') || fullName.EndsWith('\\'))
                continue;

            string? relativeRaw = null;
            var isClientOverride = false;
            if (fullName.StartsWith("overrides/", StringComparison.OrdinalIgnoreCase))
                relativeRaw = fullName["overrides/".Length..];
            else if (fullName.StartsWith("client-overrides/", StringComparison.OrdinalIgnoreCase))
            {
                relativeRaw = fullName["client-overrides/".Length..];
                isClientOverride = true;
            }

            if (relativeRaw is null)
                continue;

            if (!TryNormalizeRelativePath(relativeRaw, out var relativePath))
                throw new PackValidationException($"整合包 overrides 包含不安全的路径：{fullName}。");

            if (entry.Length < 0 || entry.Length > MaxOverrideFileBytes)
                throw new PackValidationException($"整合包覆盖文件过大：{fullName}（单个文件上限 256 MB）。");

            totalBytes += entry.Length;
            if (result.Count >= MaxOverrideFiles || totalBytes > MaxOverridesTotalBytes)
                throw new PackValidationException("整合包覆盖文件过多或总大小超过上限，无法导入。");

            result.Add(new RawOverride(entry, relativePath, isClientOverride));
        }

        return result;
    }

    private static string? ValidateTargetPaths(IndexData index, IReadOnlyList<RawOverride> overrides, string targetId)
    {
        foreach (var file in index.Files)
        {
            if (IsReservedInstancePath(file.RelativePath, targetId))
                return $"整合包文件试图写入受保护的实例内容：{file.RelativePath}。";
        }

        foreach (var item in overrides)
        {
            if (IsReservedInstancePath(item.RelativePath, targetId))
                return $"整合包 overrides 试图覆盖受保护的实例内容：{item.RelativePath}。";
        }

        return null;
    }

    private static bool IsReservedInstancePath(string relativePath, string targetVersionId)
    {
        var firstSegment = relativePath.Split('/', 2)[0];
        if (string.Equals(firstSegment, "versions", StringComparison.OrdinalIgnoreCase))
            return true;
        return string.Equals(relativePath, targetVersionId + ".json", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool TryNormalizeRelativePath(string? raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var path = raw;
        if (path.Length > 400 || path != path.Trim())
            return false;
        if (path.Contains('\\') || path.StartsWith('/'))
            return false;
        if (path.Any(char.IsControl))
            return false;

        var segments = path.Split('/');
        foreach (var segment in segments)
        {
            if (segment.Length == 0 || segment.Length > 200)
                return false;
            if (segment is "." or "..")
                return false;
            if (segment.IndexOfAny(InvalidPathSegmentChars) >= 0)
                return false;
            if (segment.StartsWith(' ') || segment.EndsWith(' ') || segment.EndsWith('.'))
                return false;
            if (IsReservedDeviceName(segment))
                return false;
        }

        normalized = string.Join('/', segments);
        return true;
    }

    private static bool IsReservedDeviceName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return true;

        var trimmed = name.TrimEnd();
        var dot = trimmed.IndexOf('.');
        var baseName = dot >= 0 ? trimmed[..dot] : trimmed;
        return ReservedDeviceNames.Contains(baseName);
    }

    private static string BuildDefaultInstanceId(
        string packName,
        string packVersion,
        string minecraftVersion,
        GameLoaderKind loader,
        string loaderVersion)
    {
        var namePart = SanitizeNamePart(packName, MaxNameLength);
        var versionPart = SanitizeNamePart(packVersion, MaxVersionLength);
        var candidate = (string.IsNullOrEmpty(versionPart) ? namePart : $"{namePart} {versionPart}").Trim();

        if (candidate.Length == 0 || IsReservedDeviceName(candidate))
            candidate = $"modpack-{minecraftVersion}-{LoaderSuffix(loader)}-{SanitizeNamePart(loaderVersion, 40)}";

        if (candidate.Length > MaxVersionIdLength)
            candidate = candidate[..MaxVersionIdLength].Trim();
        if (string.Equals(candidate, minecraftVersion, StringComparison.OrdinalIgnoreCase))
            candidate += "-modpack";
        if (IsReservedDeviceName(candidate))
            candidate = "modpack-" + candidate;
        return candidate;
    }

    private static string SanitizeNamePart(string value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var builder = new StringBuilder(value.Length);
        var lastWasSpace = false;
        foreach (var ch in value.Trim())
        {
            if (char.IsControl(ch) || InvalidVersionIdChars.Contains(ch))
            {
                if (builder.Length > 0 && builder[^1] != '-')
                    builder.Append('-');
                lastWasSpace = false;
                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (!lastWasSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                    lastWasSpace = true;
                }

                continue;
            }

            builder.Append(ch);
            lastWasSpace = false;
        }

        var result = builder.ToString().Trim().TrimEnd('.');
        if (result.Length > maxLength)
            result = result[..maxLength].Trim().TrimEnd('.');
        return result;
    }

    private static string LoaderDisplayName(GameLoaderKind loader) => loader switch
    {
        GameLoaderKind.Fabric => "Fabric",
        GameLoaderKind.Quilt => "Quilt",
        GameLoaderKind.Forge => "Forge",
        GameLoaderKind.NeoForge => "NeoForge",
        _ => loader.ToString()
    };

    private static string LoaderSuffix(GameLoaderKind loader) => loader switch
    {
        GameLoaderKind.Fabric => "fabric",
        GameLoaderKind.Quilt => "quilt",
        GameLoaderKind.Forge => "forge",
        GameLoaderKind.NeoForge => "neoforge",
        _ => "loader"
    };

    private async Task<string?> DownloadVerifiedAsync(PackFile file, string tempPath, CancellationToken cancellationToken)
    {
        string? lastError = null;
        foreach (var url in file.Urls)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lastError = null;
            TryDeleteFile(tempPath);
            try
            {
                var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(FileDownloadTimeoutSeconds));
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                using var response = await client
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                    .ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    lastError = $"HTTP {(int)response.StatusCode}";
                    continue;
                }

                var declaredLength = response.Content.Headers.ContentLength;
                if (declaredLength is > 0 && declaredLength.Value != file.Size)
                {
                    lastError = $"文件大小与整合包声明不一致（期望 {file.Size} 字节，响应 {declaredLength.Value} 字节）";
                    continue;
                }

                await using (var source = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false))
                await using (var destination = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    var buffer = new byte[81920];
                    long written = 0;
                    int read;
                    while ((read = await source.ReadAsync(buffer, timeoutCts.Token).ConfigureAwait(false)) > 0)
                    {
                        written += read;
                        if (written > file.Size)
                            throw new InvalidDataException("下载内容超过整合包声明的文件大小。");
                        await destination.WriteAsync(buffer.AsMemory(0, read), timeoutCts.Token).ConfigureAwait(false);
                    }
                }

                var downloadedInfo = new FileInfo(tempPath);
                if (downloadedInfo.Length != file.Size)
                {
                    lastError = $"文件大小校验失败（期望 {file.Size} 字节，实际 {downloadedInfo.Length} 字节）";
                    continue;
                }

                var sha1 = await ComputeHashAsync(SHA1.Create(), tempPath, cancellationToken).ConfigureAwait(false);
                if (!sha1.Equals(file.Sha1, StringComparison.OrdinalIgnoreCase))
                {
                    lastError = "SHA1 校验失败";
                    continue;
                }

                if (file.Sha512 is not null)
                {
                    var sha512 = await ComputeHashAsync(SHA512.Create(), tempPath, cancellationToken).ConfigureAwait(false);
                    if (!sha512.Equals(file.Sha512, StringComparison.OrdinalIgnoreCase))
                    {
                        lastError = "SHA512 校验失败";
                        continue;
                    }
                }

                return null;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                lastError = "下载超时";
            }
            catch (HttpRequestException exception)
            {
                lastError = "网络错误：" + SafeError(exception);
            }
            catch (IOException exception)
            {
                lastError = "写入失败：" + SafeError(exception);
            }
            catch (UnauthorizedAccessException exception)
            {
                lastError = "没有写入权限：" + SafeError(exception);
            }
            finally
            {
                if (lastError is not null)
                    TryDeleteFile(tempPath);
            }
        }

        return lastError ?? "没有可用的下载地址";
    }

    private static async Task<bool> MatchesExistingAsync(string path, PackFile file, CancellationToken cancellationToken)
    {
        try
        {
            var existing = new FileInfo(path);
            if (!existing.Exists || existing.Length != file.Size)
                return false;

            var sha1 = await ComputeHashAsync(SHA1.Create(), path, cancellationToken).ConfigureAwait(false);
            return sha1.Equals(file.Sha1, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static async Task<string> ComputeHashAsync(HashAlgorithm algorithm, string path, CancellationToken cancellationToken)
    {
        using (algorithm)
        await using (var stream = File.OpenRead(path))
        {
            var hash = await algorithm.ComputeHashAsync(stream, cancellationToken).ConfigureAwait(false);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
    }

    private static async Task<string?> ReadEntryTextAsync(ZipArchiveEntry entry, long maxBytes, CancellationToken cancellationToken)
    {
        await using var stream = entry.Open();
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (memory.Length + read > maxBytes)
                return null;
            memory.Write(buffer, 0, read);
        }

        return Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 临时文件清理失败不影响结果。
        }
    }

    private static bool TryGetString(JsonElement element, string propertyName, out string? value)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(propertyName, out var property) &&
            property.ValueKind == JsonValueKind.String)
        {
            value = property.GetString();
            return true;
        }

        value = null;
        return false;
    }

    private static string SafeError(Exception exception) =>
        SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200);

    private static string FormatByteSize(long bytes) => bytes switch
    {
        >= 1024 * 1024 * 1024 => $"{bytes / 1024d / 1024d / 1024d:F2} GB",
        >= 1024 * 1024 => $"{bytes / 1024d / 1024d:F1} MB",
        >= 1024 => $"{bytes / 1024d:F0} KB",
        _ => $"{bytes} B"
    };

    private static void Report(IProgress<InstallProgress>? progress, InstallStage stage, string message, double fraction)
    {
        progress?.Report(new InstallProgress
        {
            Stage = stage,
            Message = message,
            Fraction = Math.Clamp(fraction, 0, 1)
        });
    }

    private static IProgress<InstallProgress>? MapProgress(IProgress<InstallProgress>? progress, double start, double span) =>
        progress is null ? null : new MappedProgress(progress, start, span);

    private sealed class MappedProgress(IProgress<InstallProgress> target, double start, double span) : IProgress<InstallProgress>
    {
        public void Report(InstallProgress value) =>
            target.Report(value with { Fraction = Math.Clamp(start + value.Fraction * span, 0, 1) });
    }

    private sealed class PackValidationException(string message) : Exception(message);

    private sealed record PackFile(
        string RelativePath,
        string Sha1,
        string? Sha512,
        long Size,
        IReadOnlyList<string> Urls);

    private sealed record RawOverride(ZipArchiveEntry Entry, string RelativePath, bool IsClient);

    private sealed record IndexData(
        string Name,
        string PackVersion,
        string MinecraftVersion,
        GameLoaderKind Loader,
        string LoaderVersion,
        IReadOnlyList<PackFile> Files,
        int UnsupportedFiles,
        long TotalBytes);
}
