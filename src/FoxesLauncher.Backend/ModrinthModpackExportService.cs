using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// 把本地实例导出为 Modrinth 整合包（.mrpack）：versions/&lt;id&gt;/mods 中能在 Modrinth 识别的已启用 .jar
/// 写入 modrinth.index.json 的 files（只记录下载地址、SHA1/SHA512、大小与环境，不打包进 zip）；
/// 无法识别的 mod 与 config/ 目录文件写入 overrides；只读实例，不修改实例文件。
/// </summary>
public sealed class ModrinthModpackExportService : IModpackExportService
{
    private const string IndexEntryName = "modrinth.index.json";
    private const string UserAgent = ModrinthService.UserAgent;
    private const int MaxIndexFiles = 2000;
    private const int MaxOverrideFiles = 2000;
    private const long MaxPackFileBytes = 512L * 1024 * 1024;
    private const long MaxPackTotalBytes = 4L * 1024 * 1024 * 1024;
    private const long MaxOverrideFileBytes = 256L * 1024 * 1024;
    private const long MaxOverrideTotalBytes = 512L * 1024 * 1024;
    private const long MaxArchiveBytes = 512L * 1024 * 1024;
    private const int MaxHashBatch = 64;
    private const int QueryTimeoutSeconds = 30;
    private const int MaxNameLength = 100;
    private const int MaxVersionLength = 40;

    private static readonly System.Text.RegularExpressions.Regex Sha512Regex = new("^[0-9a-fA-F]{128}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<ModrinthModpackExportService> _logger;

    public ModrinthModpackExportService(IHttpClientFactory httpClientFactory, ILogger<ModrinthModpackExportService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<ModpackExportResult> ExportAsync(ModpackExportRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryResolveInstance(request.GameDirectory, request.VersionId, out var instanceDirectory, out var pathError))
            return ModpackExportResult.Failure(pathError);

        var outputRaw = request.OutputPath ?? string.Empty;
        var outputPath = outputRaw.Trim();
        if (outputPath.Length == 0 || outputPath != outputRaw || !Path.IsPathFullyQualified(outputPath))
            return ModpackExportResult.Failure("输出路径必须是绝对路径的 .mrpack 文件。");
        if (!outputPath.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase))
            return ModpackExportResult.Failure("输出文件必须以 .mrpack 结尾。");
        if (File.Exists(outputPath) || Directory.Exists(outputPath))
            return ModpackExportResult.Failure("输出文件已存在，请更换文件名或先删除旧文件。");

        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length == 0)
            return ModpackExportResult.Failure("请填写整合包名称。");
        if (name.Length > MaxNameLength)
            return ModpackExportResult.Failure($"整合包名称过长（上限 {MaxNameLength} 个字符）。");
        if (name.Any(char.IsControl))
            return ModpackExportResult.Failure("整合包名称包含无效字符。");
        var packVersion = (request.Version ?? string.Empty).Trim();
        if (packVersion.Length == 0)
            packVersion = "1.0.0";
        if (packVersion.Length > MaxVersionLength)
            return ModpackExportResult.Failure($"整合包版本过长（上限 {MaxVersionLength} 个字符）。");
        if (packVersion.Any(char.IsControl))
            return ModpackExportResult.Failure("整合包版本包含无效字符。");

        var versionJsonPath = Path.Combine(instanceDirectory, request.VersionId + ".json");
        if (!TryReadInstanceInfo(versionJsonPath, request.VersionId, out var info, out var infoError))
            return ModpackExportResult.Failure(infoError);

        var mods = new List<InstalledMod>();
        try
        {
            var modsDirectory = Path.Combine(instanceDirectory, "mods");
            if (Directory.Exists(modsDirectory))
            {
                if (IsReparsePoint(modsDirectory))
                    return ModpackExportResult.Failure("mods 目录是链接（junction/符号链接），无法导出整合包。");
                foreach (var path in Directory.EnumerateFiles(modsDirectory, "*", SearchOption.TopDirectoryOnly)
                             .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (IsReparsePoint(path))
                        return ModpackExportResult.Failure("mods 目录中包含链接文件，无法导出整合包。");
                    var fileName = Path.GetFileName(path);
                    if (!ModrinthModpackImportService.TryNormalizeRelativePath("mods/" + fileName, out _))
                        return ModpackExportResult.Failure($"mod 文件名无法安全写入整合包：{fileName}。");
                    var size = new FileInfo(path).Length;
                    if (size > MaxPackFileBytes)
                        return ModpackExportResult.Failure($"mod 文件过大（单个文件上限 512 MB）：{fileName}。");
                    if (mods.Count >= MaxIndexFiles)
                        return ModpackExportResult.Failure($"mod 过多（上限 {MaxIndexFiles} 个），无法导出。");
                    var sha1 = await ComputeHashAsync(path, SHA1.Create(), cancellationToken).ConfigureAwait(false);
                    var sha512 = await ComputeHashAsync(path, SHA512.Create(), cancellationToken).ConfigureAwait(false);
                    mods.Add(new InstalledMod(path, fileName, size, sha1, sha512));
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ModpackExportResult.Failure(
                "读取 mods 目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        var identified = new Dictionary<string, IdentifiedModFile>(StringComparer.OrdinalIgnoreCase);
        if (mods.Count > 0)
        {
            var hashes = mods.Select(mod => mod.Sha1).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            for (var offset = 0; offset < hashes.Count; offset += MaxHashBatch)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var batch = hashes.Skip(offset).Take(MaxHashBatch).ToList();
                var outcome = await QueryModFilesAsync(batch, cancellationToken).ConfigureAwait(false);
                if (outcome.ErrorMessage is not null)
                    return ModpackExportResult.Failure(outcome.ErrorMessage);
                foreach (var pair in outcome.Files)
                    identified[pair.Key] = pair.Value;
            }
        }

        var indexFiles = new List<JsonObject>();
        var overrides = new List<(string RelativePath, string SourcePath)>();
        var bundledMods = 0;
        var configFiles = 0;
        long overrideBytes = 0;
        long packTotalBytes = 0;

        string? AddOverride(string relativePath, string sourcePath)
        {
            if (!ModrinthModpackImportService.TryNormalizeRelativePath(relativePath, out var normalized))
                return $"文件路径无法安全写入整合包：{relativePath}。";
            if (IsReparsePoint(sourcePath))
                return $"实例目录中包含链接文件，无法导出整合包：{relativePath}。";
            long size;
            try
            {
                size = new FileInfo(sourcePath).Length;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return $"读取文件信息失败：{relativePath}。";
            }

            if (size > MaxOverrideFileBytes)
                return $"覆盖文件过大（单个文件上限 256 MB）：{normalized}。";
            if (overrides.Count >= MaxOverrideFiles)
                return $"覆盖文件过多（上限 {MaxOverrideFiles} 个），无法导出。";
            overrideBytes += size;
            if (overrideBytes > MaxOverrideTotalBytes)
                return "覆盖文件总大小超过上限（512 MB），无法导出。";
            overrides.Add((normalized, sourcePath));
            return null;
        }

        foreach (var mod in mods)
        {
            if (identified.TryGetValue(mod.Sha1, out var file))
            {
                packTotalBytes += mod.SizeBytes;
                if (packTotalBytes > MaxPackTotalBytes)
                    return ModpackExportResult.Failure("Modrinth 文件总大小超过上限（4 GB），无法导出。");

                var hashesObject = new JsonObject
                {
                    ["sha1"] = mod.Sha1,
                    ["sha512"] = mod.Sha512
                };
                indexFiles.Add(new JsonObject
                {
                    ["path"] = "mods/" + mod.FileName,
                    ["hashes"] = hashesObject,
                    ["env"] = new JsonObject
                    {
                        ["client"] = file.ClientSide,
                        ["server"] = file.ServerSide
                    },
                    ["downloads"] = new JsonArray(file.Url),
                    ["fileSize"] = mod.SizeBytes
                });
            }
            else
            {
                var error = AddOverride("mods/" + mod.FileName, mod.FullPath);
                if (error is not null)
                    return ModpackExportResult.Failure(error);
                bundledMods++;
            }
        }

        try
        {
            var configDirectory = Path.Combine(instanceDirectory, "config");
            if (Directory.Exists(configDirectory))
            {
                if (IsReparsePoint(configDirectory))
                    return ModpackExportResult.Failure("config 目录是链接（junction/符号链接），无法导出整合包。");
                var pending = new Stack<string>();
                pending.Push(configDirectory);
                while (pending.Count > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var directory = pending.Pop();
                    if (IsReparsePoint(directory))
                        return ModpackExportResult.Failure("config 目录中包含链接目录，无法导出整合包。");
                    foreach (var subDirectory in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
                        pending.Push(subDirectory);
                    foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
                    {
                        var relative = "config/" + Path.GetRelativePath(configDirectory, file).Replace('\\', '/');
                        var error = AddOverride(relative, file);
                        if (error is not null)
                            return ModpackExportResult.Failure(error);
                        configFiles++;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ModpackExportResult.Failure(
                "读取 config 目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        var orderedIndexFiles = indexFiles
            .OrderBy(file => file["path"]?.GetValue<string>() ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var orderedOverrides = overrides
            .OrderBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var dependencies = new JsonObject
        {
            ["minecraft"] = info.MinecraftVersion,
            [info.LoaderKey] = info.LoaderVersion
        };
        var index = new JsonObject
        {
            ["formatVersion"] = 1,
            ["game"] = "minecraft",
            ["versionId"] = packVersion,
            ["name"] = name,
            ["files"] = new JsonArray(orderedIndexFiles.Select(file => (JsonNode)file).ToArray()),
            ["dependencies"] = dependencies
        };
        var indexJson = index.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

        var outputParent = Path.GetDirectoryName(outputPath);
        try
        {
            if (!string.IsNullOrEmpty(outputParent))
                Directory.CreateDirectory(outputParent);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ModpackExportResult.Failure(
                "创建输出目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        var tempPath = outputPath + ".part";
        try
        {
            await Task.Run(
                async () =>
                {
                    await using var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                    using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
                    var indexEntry = archive.CreateEntry(IndexEntryName, CompressionLevel.Optimal);
                    await using (var indexStream = indexEntry.Open())
                    {
                        var bytes = new UTF8Encoding(false).GetBytes(indexJson);
                        await indexStream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                    }

                    foreach (var (relativePath, sourcePath) in orderedOverrides)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var entry = archive.CreateEntry("overrides/" + relativePath, CompressionLevel.Optimal);
                        try
                        {
                            entry.LastWriteTime = new DateTimeOffset(File.GetLastWriteTimeUtc(sourcePath), TimeSpan.Zero);
                        }
                        catch (Exception exception) when (exception is ArgumentOutOfRangeException or IOException or UnauthorizedAccessException)
                        {
                        }

                        await using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
                        await using var output = entry.Open();
                        await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                    }
                },
                cancellationToken).ConfigureAwait(false);

            var archiveBytes = new FileInfo(tempPath).Length;
            if (archiveBytes > MaxArchiveBytes)
            {
                TryDeleteFile(tempPath);
                return ModpackExportResult.Failure("导出的整合包超过 512 MB 上限，无法导出。");
            }

            File.Move(tempPath, outputPath, overwrite: false);
            _logger.LogInformation(
                "已导出整合包「{Name} {Version}」：{OutputPath}（Modrinth 文件 {ModrinthFiles} 个，随包 mod {BundledMods} 个，config 文件 {ConfigFiles} 个，压缩包 {ArchiveBytes} 字节；MC {MinecraftVersion}，{Loader} {LoaderVersion}）",
                name,
                packVersion,
                outputPath,
                orderedIndexFiles.Count,
                bundledMods,
                configFiles,
                archiveBytes,
                info.MinecraftVersion,
                LoaderLabel(info.Loader),
                info.LoaderVersion);
            return ModpackExportResult.Success(
                outputPath,
                orderedIndexFiles.Count,
                bundledMods,
                configFiles,
                archiveBytes,
                name,
                packVersion,
                info.MinecraftVersion,
                info.Loader,
                info.LoaderVersion);
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(tempPath);
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDeleteFile(tempPath);
            _logger.LogWarning(exception, "导出整合包失败：{OutputPath}", outputPath);
            return ModpackExportResult.Failure(
                "导出整合包失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 250));
        }
    }

    private async Task<ModFilesQueryOutcome> QueryModFilesAsync(IReadOnlyList<string> hashes, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["hashes"] = hashes,
            ["algorithm"] = "sha1"
        });
        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
        string json;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(QueryTimeoutSeconds));
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{ModrinthService.ApiRoot}/version_files");
            httpRequest.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            httpRequest.Headers.TryAddWithoutValidation("Accept", "application/json");
            httpRequest.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await client
                .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return ModFilesQueryOutcome.Failure(
                    $"查询 Modrinth mod 信息失败（HTTP {(int)response.StatusCode}）。请稍后重试。");
            }

            json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ModFilesQueryOutcome.Failure("查询 Modrinth mod 信息超时，请检查网络后重试。");
        }
        catch (HttpRequestException exception)
        {
            return ModFilesQueryOutcome.Failure(
                "查询 Modrinth mod 信息失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return ModFilesQueryOutcome.Failure("Modrinth 返回了无法解析的 mod 文件信息。");

            var requested = new HashSet<string>(hashes, StringComparer.OrdinalIgnoreCase);
            var files = new Dictionary<string, IdentifiedModFile>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!requested.Contains(property.Name) || property.Value.ValueKind != JsonValueKind.Object)
                    continue;

                var version = property.Value;
                if (!version.TryGetProperty("files", out var fileArray) || fileArray.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var fileElement in fileArray.EnumerateArray())
                {
                    if (fileElement.ValueKind != JsonValueKind.Object)
                        continue;
                    var sha1 = TryGetNestedString(fileElement, "hashes", "sha1");
                    if (sha1 is null || !sha1.Equals(property.Name, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var url = TryGetString(fileElement, "url")?.Trim();
                    if (string.IsNullOrEmpty(url) ||
                        !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                        !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                        uri.Scheme != Uri.UriSchemeHttps)
                        continue;

                    files[property.Name.ToLowerInvariant()] = new IdentifiedModFile(
                        url,
                        NormalizeEnvironment(TryGetString(version, "client_side")),
                        NormalizeEnvironment(TryGetString(version, "server_side")));
                    break;
                }
            }

            return ModFilesQueryOutcome.Success(files);
        }
        catch (JsonException)
        {
            return ModFilesQueryOutcome.Failure("Modrinth 返回了无法解析的 mod 文件信息。");
        }
    }

    private static bool TryResolveInstance(string gameDirectory, string versionId, out string instanceDirectory, out string error)
    {
        instanceDirectory = string.Empty;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(gameDirectory) || !Path.IsPathFullyQualified(gameDirectory))
        {
            error = "游戏目录必须是绝对路径，无法导出整合包。";
            return false;
        }
        if (!InstallRequestValidator.IsSafeVersionId(versionId))
        {
            error = "版本 ID 无效，无法导出整合包。";
            return false;
        }

        try
        {
            var root = ProjBobcatGameLauncher.NormalizeDirectory(gameDirectory);
            var versionsRoot = Path.Combine(root, "versions");
            var target = SafePath.ResolveUnder(versionsRoot, versionId);
            if (target is null || !Directory.Exists(target))
            {
                error = "未找到该版本的目录，无法导出整合包。";
                return false;
            }
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!string.Equals(Path.GetDirectoryName(target), Path.TrimEndingDirectorySeparator(versionsRoot), comparison))
            {
                error = "版本目录不在 versions/ 下，已拒绝导出。";
                return false;
            }
            if (IsReparsePoint(target))
            {
                error = "版本目录是链接（junction/符号链接），无法导出整合包。";
                return false;
            }

            instanceDirectory = target;
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = "版本目录无效，无法导出整合包。";
            return false;
        }
    }

    private static bool TryReadInstanceInfo(string versionJsonPath, string versionId, out InstanceInfo info, out string error)
    {
        info = null!;
        error = string.Empty;
        if (!File.Exists(versionJsonPath))
        {
            error = $"未找到版本 JSON（versions/{versionId}/{versionId}.json），无法导出。";
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(versionJsonPath));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "版本 JSON 格式不正确，无法导出。";
                return false;
            }

            var inheritsFrom = TryGetString(root, "inheritsFrom")?.Trim();
            if (!InstallRequestValidator.IsSafeVersionId(inheritsFrom))
            {
                error = "版本 JSON 缺少有效的 inheritsFrom，无法确定 Minecraft 版本。";
                return false;
            }

            var mainClass = TryGetString(root, "mainClass");
            var libraryNames = new List<string?>();
            if (root.TryGetProperty("libraries", out var libraries) && libraries.ValueKind == JsonValueKind.Array)
            {
                foreach (var library in libraries.EnumerateArray())
                {
                    if (library.ValueKind == JsonValueKind.Object)
                        libraryNames.Add(TryGetString(library, "name"));
                }
            }

            var loader = ProjBobcatGameVersionMapper.DetectLoader(versionId, inheritsFrom, mainClass, libraryNames);
            if (loader is not (GameLoaderKind.Fabric or GameLoaderKind.Quilt or GameLoaderKind.Forge or GameLoaderKind.NeoForge))
            {
                error = "只支持导出 Fabric / Quilt / Forge / NeoForge 实例（当前实例未识别到受支持的加载器）。";
                return false;
            }

            var loaderVersion = ExtractLoaderVersion(loader, libraryNames, inheritsFrom!);
            if (loaderVersion is null)
            {
                error = $"无法从版本 JSON 确定 {LoaderLabel(loader)} 版本，无法导出整合包。";
                return false;
            }

            info = new InstanceInfo(inheritsFrom!, loader, LoaderKey(loader), loaderVersion);
            return true;
        }
        catch (JsonException)
        {
            error = "版本 JSON 无法解析，无法导出。";
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = "读取版本 JSON 失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200);
            return false;
        }
    }

    private static string? ExtractLoaderVersion(GameLoaderKind loader, IEnumerable<string?> libraryNames, string minecraftVersion)
    {
        foreach (var raw in libraryNames)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;
            var parts = raw.Trim().Split(':');
            if (parts.Length < 3)
                continue;
            var group = parts[0];
            var artifact = parts[1];
            var version = parts[2];
            var match = loader switch
            {
                GameLoaderKind.Fabric => group == "net.fabricmc" && artifact == "fabric-loader",
                GameLoaderKind.Quilt => group == "org.quiltmc" && artifact == "quilt-loader",
                GameLoaderKind.Forge => group == "net.minecraftforge" && artifact is "forge" or "fmlloader",
                GameLoaderKind.NeoForge => group == "net.neoforged" && artifact is "neoforge" or "fmlloader",
                _ => false
            };
            if (!match)
                continue;
            if (loader is GameLoaderKind.Forge or GameLoaderKind.NeoForge &&
                version.StartsWith(minecraftVersion + "-", StringComparison.OrdinalIgnoreCase))
            {
                version = version[(minecraftVersion.Length + 1)..];
            }
            if (InstallRequestValidator.IsSafeVersionId(version))
                return version;
        }

        return null;
    }

    private static string LoaderKey(GameLoaderKind loader) => loader switch
    {
        GameLoaderKind.Fabric => "fabric-loader",
        GameLoaderKind.Quilt => "quilt-loader",
        GameLoaderKind.Forge => "forge",
        GameLoaderKind.NeoForge => "neoforge",
        _ => throw new ArgumentOutOfRangeException(nameof(loader))
    };

    private static string LoaderLabel(GameLoaderKind loader) => loader switch
    {
        GameLoaderKind.Fabric => "Fabric",
        GameLoaderKind.Quilt => "Quilt",
        GameLoaderKind.Forge => "Forge",
        GameLoaderKind.NeoForge => "NeoForge",
        _ => loader.ToString()
    };

    private static string NormalizeEnvironment(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "optional" => "optional",
        "unsupported" => "unsupported",
        _ => "required"
    };

    private static string? TryGetString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string? TryGetNestedString(JsonElement element, string objectName, string name) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(objectName, out var nested) &&
        nested.ValueKind == JsonValueKind.Object &&
        nested.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static async Task<string> ComputeHashAsync(string path, HashAlgorithm algorithm, CancellationToken cancellationToken)
    {
        using (algorithm)
        {
            await using var stream = File.OpenRead(path);
            var hash = await algorithm.ComputeHashAsync(stream, cancellationToken).ConfigureAwait(false);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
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
        }
    }

    private sealed record InstanceInfo(string MinecraftVersion, GameLoaderKind Loader, string LoaderKey, string LoaderVersion);

    private sealed record InstalledMod(string FullPath, string FileName, long SizeBytes, string Sha1, string Sha512);

    private sealed record IdentifiedModFile(string Url, string ClientSide, string ServerSide);

    private sealed record ModFilesQueryOutcome(
        IReadOnlyDictionary<string, IdentifiedModFile> Files,
        string? ErrorMessage)
    {
        public static ModFilesQueryOutcome Success(IReadOnlyDictionary<string, IdentifiedModFile> files) => new(files, null);

        public static ModFilesQueryOutcome Failure(string errorMessage) => new(new Dictionary<string, IdentifiedModFile>(), errorMessage);
    }
}
