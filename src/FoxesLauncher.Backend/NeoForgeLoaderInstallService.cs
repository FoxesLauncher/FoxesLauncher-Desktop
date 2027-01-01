using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using FoxesLauncher.Core.Services;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// NeoForge 安装：从 ForgeCDN 读取版本列表与安装器，提取安装器内嵌的依赖清单并从 ForgeCDN 预取全部库，
/// 再用所选 Java 运行官方安装器（--installClient &lt;游戏目录&gt;），最后复用资源补全。
/// 本机到 maven.neoforged.net 不可达，因此元数据、安装器与安装器依赖都走 ForgeCDN 镜像；
/// 安装器固定生成 versions/neoforge-&lt;版本&gt;/neoforge-&lt;版本&gt;.json。
/// </summary>
public sealed class NeoForgeLoaderInstallService : ILoaderInstallService
{
    public const string ForgeCdnRoot = "https://neoforged.forgecdn.net";
    public const string ForgeCdnReleasesRoot = "https://neoforged.forgecdn.net/releases";
    public const string VersionsApiUrl = "https://neoforged.forgecdn.net/api/maven/versions/releases/net/neoforged/neoforge";

    private const int RequestTimeoutSeconds = 30;
    private const int InstallerDownloadTimeoutSeconds = 180;

    private static readonly Regex Sha1Regex = new("[0-9a-fA-F]{40}", RegexOptions.Compiled);
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IGameInstallService _installService;
    private readonly IJavaRuntimeProvider _javaRuntimeProvider;
    private readonly INeoForgeInstallerRunner _installerRunner;
    private readonly ILogger<NeoForgeLoaderInstallService> _logger;

    public NeoForgeLoaderInstallService(
        IHttpClientFactory httpClientFactory,
        IGameInstallService installService,
        IJavaRuntimeProvider javaRuntimeProvider,
        INeoForgeInstallerRunner installerRunner,
        ILogger<NeoForgeLoaderInstallService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _installService = installService;
        _javaRuntimeProvider = javaRuntimeProvider;
        _installerRunner = installerRunner;
        _logger = logger;
    }

    /// <summary>
    /// 把 Minecraft 版本映射为 NeoForge 的版本前缀：1.21.8 → 21.8.、1.21 → 21.0.；
    /// 旧版本使用 NeoForge 的历史编号（1.20.1 → 47.1.、1.20.2 → 20.2.、1.20.3/4 → 20.4.、1.20.5/6 → 20.6.）；无法映射返回 null。
    /// </summary>
    internal static string? ResolveVersionPrefix(string minecraftVersion)
    {
        var parts = minecraftVersion.Split('.');
        if (parts.Length < 2 || parts[0] != "1" || !int.TryParse(parts[1], out var minor))
            return null;

        if (minor >= 21)
        {
            var patch = 0;
            if (parts.Length >= 3 && !int.TryParse(parts[2], out patch))
                return null;
            return $"{minor}.{patch}.";
        }

        return minecraftVersion switch
        {
            "1.20.1" => "47.1.",
            "1.20.2" => "20.2.",
            "1.20.3" or "1.20.4" => "20.4.",
            "1.20.5" or "1.20.6" => "20.6.",
            _ => null
        };
    }

    public async Task<IReadOnlyList<LoaderVersionOption>> GetLoaderVersionsAsync(
        string minecraftVersion,
        GameLoaderKind loader,
        CancellationToken cancellationToken = default)
    {
        if (loader != GameLoaderKind.NeoForge)
            throw new ArgumentOutOfRangeException(nameof(loader), "此服务只支持 NeoForge 加载器。");

        if (!InstallRequestValidator.IsSafeVersionId(minecraftVersion))
            throw new ArgumentException("Minecraft 版本 ID 包含无效字符。", nameof(minecraftVersion));

        var prefix = ResolveVersionPrefix(minecraftVersion);
        if (prefix is null)
            return [];

        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
        string json;
        try
        {
            json = await FetchStringAsync(client, VersionsApiUrl, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return [];
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidOperationException)
        {
            _logger.LogWarning(
                "获取 NeoForge 版本列表失败：{ErrorType}: {ErrorMessage}",
                exception.GetType().Name,
                SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            throw new InvalidOperationException(
                "获取 NeoForge 版本列表失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200),
                exception);
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("versions", out var versionsElement) ||
                versionsElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var result = new List<LoaderVersionOption>();
            foreach (var element in versionsElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.String)
                    continue;

                var version = element.GetString();
                if (string.IsNullOrWhiteSpace(version) ||
                    !version.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                    !InstallRequestValidator.IsSafeVersionId(version))
                {
                    continue;
                }

                result.Add(new LoaderVersionOption
                {
                    Version = version,
                    // ForgeCDN 的 releases 列表也包含 beta 版本；带连字符后缀的视为非稳定版。
                    IsStable = !version.Contains('-'),
                    MinecraftVersion = minecraftVersion,
                    Loader = GameLoaderKind.NeoForge
                });
            }

            return result
                .DistinctBy(option => option.Version, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(option => option.IsStable)
                .ThenByDescending(option => option.Version, VersionStringComparer.Instance)
                .ToList();
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("解析 NeoForge 版本列表失败：返回内容不是有效的 JSON。", exception);
        }
    }

    public async Task<InstallResult> InstallLoaderAsync(
        LoaderInstallRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var validationErrors = InstallRequestValidator.Validate(request);
        if (validationErrors.Count > 0)
            return InstallResult.Failure(string.Join(" ", validationErrors), request.VersionId ?? string.Empty);

        if (request.Loader != GameLoaderKind.NeoForge)
            return InstallResult.Failure("此服务只支持 NeoForge 加载器。", request.VersionId ?? string.Empty);

        cancellationToken.ThrowIfCancellationRequested();

        var minecraftVersion = request.MinecraftVersion.Trim();
        var neoForgeVersion = request.LoaderVersion.Trim();
        var targetId = request.DefaultVersionId;

        string root;
        try
        {
            root = ProjBobcatGameLauncher.NormalizeDirectory(request.GameDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return InstallResult.Failure("游戏目录路径无效：" + exception.Message, targetId);
        }

        var versionsRoot = Path.Combine(root, "versions");
        var parentJsonPath = Path.Combine(versionsRoot, minecraftVersion, minecraftVersion + ".json");
        if (!File.Exists(parentJsonPath))
        {
            return InstallResult.Failure(
                $"请先安装 Minecraft {minecraftVersion} 原版版本，再为它安装 NeoForge 加载器。",
                targetId);
        }

        var parentError = ValidateBaseVersion(parentJsonPath, minecraftVersion, out var requiredJavaMajor);
        if (parentError is not null)
            return InstallResult.Failure(parentError, targetId);

        var targetDirectory = Path.Combine(versionsRoot, targetId);
        var targetJsonPath = Path.Combine(targetDirectory, targetId + ".json");
        var reuseExisting = false;
        if (Directory.Exists(targetDirectory))
        {
            if (!File.Exists(targetJsonPath))
            {
                return InstallResult.Failure(
                    $"目标版本目录 versions/{targetId} 已存在，但没有同名版本 JSON；为避免覆盖现有实例，已取消安装。",
                    targetId);
            }

            var existingError = ValidateExistingNeoForgeProfile(targetJsonPath, minecraftVersion, targetId);
            if (existingError is not null)
                return InstallResult.Failure(existingError, targetId);

            reuseExisting = true;
        }

        Report(progress, InstallStage.Preparing, "正在选择安装 NeoForge 所需的 Java…");
        var javaResolution = await ResolveJavaAsync(request, requiredJavaMajor, cancellationToken).ConfigureAwait(false);
        if (javaResolution.Error is not null)
            return InstallResult.Failure(javaResolution.Error, targetId);
        var java = javaResolution.Runtime!;

        var profilesError = EnsureLauncherProfiles(root, minecraftVersion);
        if (profilesError is not null)
            return InstallResult.Failure(profilesError, targetId);

        if (!reuseExisting)
        {
            Report(progress, InstallStage.Preparing, $"正在下载 NeoForge {neoForgeVersion} 安装器…");
            var tempDirectory = Path.Combine(Path.GetTempPath(), "FoxesLauncher", "neoforge-installers", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);
            var installerPath = Path.Combine(tempDirectory, $"neoforge-{neoForgeVersion}-installer.jar");

            try
            {
                var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
                var downloadError = await DownloadInstallerAsync(
                    client,
                    neoForgeVersion,
                    installerPath,
                    cancellationToken).ConfigureAwait(false);
                if (downloadError is not null)
                    return InstallResult.Failure(downloadError, targetId);

                Report(progress, InstallStage.Preparing, $"正在准备 NeoForge {neoForgeVersion} 的依赖…");
                var prefetchError = await PrefetchLibrariesAsync(
                    client,
                    root,
                    installerPath,
                    progress,
                    cancellationToken).ConfigureAwait(false);
                if (prefetchError is not null)
                    return InstallResult.Failure(prefetchError, targetId);

                Report(progress, InstallStage.Preparing, $"正在运行 NeoForge 安装器（Java {java.MajorVersion}）…");

                var tail = new ConcurrentQueue<string>();
                void OnOutputLine(string line)
                {
                    var trimmed = line.Trim();
                    if (trimmed.Length == 0)
                        return;

                    tail.Enqueue(trimmed);
                    while (tail.Count > 30)
                        tail.TryDequeue(out _);

                    if (IsInstallerProgressLine(trimmed))
                        Report(progress, InstallStage.Preparing, "NeoForge 安装器：" + SensitiveDataRedactor.RedactAndTruncate(trimmed, 160));
                }

                NeoForgeInstallerRunResult run;
                try
                {
                    run = await _installerRunner.RunAsync(
                        java.ExecutablePath,
                        installerPath,
                        root,
                        OnOutputLine,
                        cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    _logger.LogError(
                        "运行 NeoForge 安装器失败：{VersionId}：{ExceptionType}: {ExceptionMessage}",
                        targetId,
                        exception.GetType().Name,
                        SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300));
                    return InstallResult.Failure(
                        "运行 NeoForge 安装器失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300),
                        targetId);
                }

                if (run.Error is not null || run.ExitCode != 0)
                {
                    var detail = run.Error ?? string.Join(" ", run.OutputTail.TakeLast(3));
                    _logger.LogWarning(
                        "NeoForge 安装器失败：{VersionId}，退出码 {ExitCode}；输出尾部：{Output}",
                        targetId,
                        run.ExitCode,
                        string.Join(" | ", run.OutputTail.TakeLast(5)));
                    return InstallResult.Failure(
                        $"NeoForge 安装器运行失败（退出码 {run.ExitCode}）：{SensitiveDataRedactor.RedactAndTruncate(detail, 400)}",
                        targetId);
                }

                if (!File.Exists(targetJsonPath))
                {
                    return InstallResult.Failure(
                        $"NeoForge 安装器已结束，但未生成 versions/{targetId}/{targetId}.json。请查看日志后重试。",
                        targetId);
                }
            }
            finally
            {
                TryDeleteDirectory(tempDirectory);
            }
        }
        else
        {
            _logger.LogInformation("NeoForge 版本 {VersionId} 已存在，跳过安装器并补全缺失资源", targetId);
        }

        Report(progress, InstallStage.Preparing, "正在补全 NeoForge 与原版资源…");
        var result = await _installService.CompleteResourcesAsync(
            new CompleteResourcesRequest
            {
                GameDirectory = root,
                VersionId = targetId,
                DownloadSource = request.DownloadSource
            },
            progress,
            cancellationToken).ConfigureAwait(false);

        return result with { VersionId = targetId };
    }

    private sealed record EmbeddedLibrary(string Path, string Sha1, long Size);

    /// <summary>
    /// 安装器内部会从 maven.neoforged.net 拉取它自己的依赖；本机该主机不可达。
    /// 官方安装器（fat jar）内嵌 install_profile.json 与 version.json，列出全部依赖的 Maven 路径与 SHA1；
    /// 这里先从 ForgeCDN 镜像把这些文件预取到游戏 libraries 目录，安装器运行时就会按本地文件校验通过并跳过下载。
    /// 只写 libraries 下缺失/校验失败的文件，不触碰其它文件。
    /// </summary>
    private async Task<string?> PrefetchLibrariesAsync(
        HttpClient client,
        string root,
        string installerPath,
        IProgress<InstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        List<EmbeddedLibrary> embedded;
        try
        {
            embedded = ReadEmbeddedLibraries(installerPath);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            return "无法读取 NeoForge 安装器内的依赖清单：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200);
        }

        if (embedded.Count == 0)
            return null;

        var librariesRoot = Path.Combine(root, "libraries");
        var missing = new List<(EmbeddedLibrary Library, string Target)>();
        foreach (var library in embedded)
        {
            var target = ResolveUnderRoot(librariesRoot, library.Path);
            if (target is null)
                return "NeoForge 安装器依赖清单包含非法路径：" + library.Path;

            if (await IsLibraryValidAsync(target, library, cancellationToken).ConfigureAwait(false))
                continue;

            missing.Add((library, target));
        }

        if (missing.Count == 0)
            return null;

        Report(progress, InstallStage.Preparing, $"正在从 ForgeCDN 准备 NeoForge 依赖（0/{missing.Count}）…");
        using var gate = new SemaphoreSlim(8, 8);
        var completed = 0;
        var progressGate = new object();

        var tasks = missing.Select(async item =>
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var url = $"{ForgeCdnReleasesRoot}/{item.Library.Path}";
                await DownloadLibraryAsync(client, url, item.Target, item.Library, cancellationToken).ConfigureAwait(false);
                lock (progressGate)
                {
                    completed++;
                    Report(progress, InstallStage.Preparing, $"正在从 ForgeCDN 准备 NeoForge 依赖（{completed}/{missing.Count}）…");
                }
            }
            finally
            {
                gate.Release();
            }
        }).ToList();

        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
        {
            _logger.LogWarning(
                "准备 NeoForge 依赖失败：{ErrorType}: {ErrorMessage}",
                exception.GetType().Name,
                SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            return "准备 NeoForge 依赖失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300);
        }

        return null;
    }

    private static List<EmbeddedLibrary> ReadEmbeddedLibraries(string installerPath)
    {
        using var archive = ZipFile.OpenRead(installerPath);
        var result = new List<EmbeddedLibrary>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entryName in new[] { "install_profile.json", "version.json" })
        {
            var entry = archive.GetEntry(entryName);
            if (entry is null)
                continue;

            using var stream = entry.Open();
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("libraries", out var libraries) ||
                libraries.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var library in libraries.EnumerateArray())
            {
                if (library.ValueKind != JsonValueKind.Object ||
                    !library.TryGetProperty("downloads", out var downloads) ||
                    downloads.ValueKind != JsonValueKind.Object ||
                    !downloads.TryGetProperty("artifact", out var artifact) ||
                    artifact.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var path = artifact.TryGetProperty("path", out var pathElement) && pathElement.ValueKind == JsonValueKind.String
                    ? pathElement.GetString()
                    : null;
                var sha1 = artifact.TryGetProperty("sha1", out var shaElement) && shaElement.ValueKind == JsonValueKind.String
                    ? shaElement.GetString()
                    : null;
                var size = artifact.TryGetProperty("size", out var sizeElement) &&
                           sizeElement.ValueKind == JsonValueKind.Number &&
                           sizeElement.TryGetInt64(out var parsedSize)
                    ? parsedSize
                    : 0;
                if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(sha1))
                    continue;

                if (seen.Add(path!))
                    result.Add(new EmbeddedLibrary(path!, sha1!.ToLowerInvariant(), size));
            }
        }

        return result;
    }

    private static async Task<bool> IsLibraryValidAsync(string path, EmbeddedLibrary library, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
            return false;

        try
        {
            var info = new FileInfo(path);
            if (library.Size > 0 && info.Length != library.Size)
                return false;

            await using var stream = File.OpenRead(path);
            var actual = Convert.ToHexString(await SHA1.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
            return actual.Equals(library.Sha1, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task DownloadLibraryAsync(
        HttpClient client,
        string url,
        string destinationPath,
        EmbeddedLibrary library,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(120));

        using var response = await client
            .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
            .ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new HttpRequestException("依赖文件不存在（HTTP 404）：" + library.Path, null, HttpStatusCode.NotFound);
        response.EnsureSuccessStatusCode();

        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        var tempPath = destinationPath + ".part";
        try
        {
            await using (var input = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false))
            await using (var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await input.CopyToAsync(output, timeoutCts.Token).ConfigureAwait(false);
            }

            await using (var stream = File.OpenRead(tempPath))
            {
                var actual = Convert.ToHexString(await SHA1.HashDataAsync(stream, timeoutCts.Token).ConfigureAwait(false));
                if (!actual.Equals(library.Sha1, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("依赖文件 SHA1 不匹配：" + library.Path);
            }

            File.Move(tempPath, destinationPath, overwrite: true);
        }
        finally
        {
            TryDeleteFile(tempPath);
        }
    }

    private static string? ResolveUnderRoot(string root, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            return null;

        var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar);
        var fullRoot = Path.GetFullPath(root);
        var fullPath = Path.GetFullPath(Path.Combine(fullRoot, normalized));
        var prefix = fullRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? fullPath
            : null;
    }

    private async Task<(JavaRuntime? Runtime, string? Error)> ResolveJavaAsync(
        LoaderInstallRequest request,
        int? requiredJavaMajor,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.JavaExecutablePath))
        {
            var configuredPath = request.JavaExecutablePath.Trim();
            var probed = await _javaRuntimeProvider.ProbeAsync(configuredPath, cancellationToken).ConfigureAwait(false);
            if (probed is null)
            {
                return (null, $"无法识别设置中指定的 Java 可执行文件：{configuredPath}。请检查路径，或留空以自动检测。");
            }

            if (requiredJavaMajor is > 0 && probed.MajorVersion < requiredJavaMajor.Value)
            {
                return (null, $"运行 NeoForge 安装器需要 Java {requiredJavaMajor.Value} 或更高版本，但设置的 Java 为 {probed.MajorVersion}。请安装合适的 Java，或在设置中修改 Java 路径。");
            }

            return (probed, null);
        }

        var runtimes = await _javaRuntimeProvider.DiscoverAsync(cancellationToken).ConfigureAwait(false);
        var selected = JavaRuntimeSelector.Select(runtimes, requiredJavaMajor);
        if (selected is null)
        {
            return (null, "未检测到可用的 Java 运行时，无法运行 NeoForge 安装器。请先安装 Java，或在设置中指定 Java 可执行文件路径。");
        }

        if (requiredJavaMajor is > 0 && selected.MajorVersion < requiredJavaMajor.Value)
        {
            return (null, $"该版本需要 Java {requiredJavaMajor.Value} 或更高版本，但本机只检测到 Java {selected.MajorVersion}（{selected.ExecutablePath}）。请安装合适的 Java，或在设置中手动指定。");
        }

        return (selected, null);
    }

    private async Task<string?> DownloadInstallerAsync(
        HttpClient client,
        string neoForgeVersion,
        string destinationPath,
        CancellationToken cancellationToken)
    {
        var url = $"{ForgeCdnReleasesRoot}/net/neoforged/neoforge/{neoForgeVersion}/neoforge-{neoForgeVersion}-installer.jar";
        var tempPath = destinationPath + ".part";
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(InstallerDownloadTimeoutSeconds));

            using var response = await client
                .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return "下载 NeoForge 安装器失败：安装器不存在（HTTP 404）。";

            response.EnsureSuccessStatusCode();

            await using (var sourceStream = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false))
            await using (var targetStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await sourceStream.CopyToAsync(targetStream, timeoutCts.Token).ConfigureAwait(false);
            }

            var shaError = await VerifyInstallerSha1Async(client, url, tempPath, cancellationToken).ConfigureAwait(false);
            if (shaError is not null)
            {
                TryDeleteFile(tempPath);
                return shaError;
            }

            File.Move(tempPath, destinationPath, overwrite: true);
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            _logger.LogWarning(
                "下载 NeoForge 安装器失败：{ErrorType}: {ErrorMessage}",
                exception.GetType().Name,
                SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            return "下载 NeoForge 安装器失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300);
        }
        finally
        {
            TryDeleteFile(tempPath);
        }
    }

    private async Task<string?> VerifyInstallerSha1Async(
        HttpClient client,
        string installerUrl,
        string filePath,
        CancellationToken cancellationToken)
    {
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(RequestTimeoutSeconds));

            using var response = await client
                .GetAsync(installerUrl + ".sha1", HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            var sidecar = (await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false)).Trim();
            var match = Sha1Regex.Match(sidecar);
            if (!match.Success)
                return null;

            await using var stream = File.OpenRead(filePath);
            var actual = Convert.ToHexString(await SHA1.HashDataAsync(stream, timeoutCts.Token).ConfigureAwait(false));
            if (actual.Equals(match.Value, StringComparison.OrdinalIgnoreCase))
                return null;

            _logger.LogWarning("NeoForge 安装器 SHA1 校验失败：期望 {Expected}，实际 {Actual}", match.Value, actual);
            return "NeoForge 安装器 SHA1 校验失败，已取消安装。";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
        {
            // 拿不到 .sha1 附属文件时继续（安装器本身会校验它下载的内容；HTTPS 仍提供传输保护）。
            _logger.LogDebug("未能校验 NeoForge 安装器 SHA1：{ErrorType}", exception.GetType().Name);
            return null;
        }
    }

    private static string? EnsureLauncherProfiles(string root, string minecraftVersion) =>
        LoaderInstallerSupport.EnsureLauncherProfiles(root, minecraftVersion, "NeoForge");

    private static string? ValidateBaseVersion(string parentJsonPath, string minecraftVersion, out int? requiredJavaMajor) =>
        LoaderInstallerSupport.ValidateBaseVersion(parentJsonPath, minecraftVersion, "NeoForge", out requiredJavaMajor);

    private static string? ValidateExistingNeoForgeProfile(string targetJsonPath, string minecraftVersion, string targetId)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(targetJsonPath));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return "目标版本目录中的版本 JSON 格式不正确，已取消安装以避免覆盖现有实例。";

            var inheritsFrom = LoaderInstallerSupport.TryGetString(root, "inheritsFrom", out var inherits) ? inherits : null;
            var mainClass = LoaderInstallerSupport.TryGetString(root, "mainClass", out var main) ? main : null;
            var id = LoaderInstallerSupport.TryGetString(root, "id", out var idValue) ? idValue : null;

            var looksLikeNeoForge = mainClass is not null &&
                                    (mainClass.Contains("neoforge", StringComparison.OrdinalIgnoreCase) ||
                                     mainClass.Contains("bootstraplauncher", StringComparison.OrdinalIgnoreCase));
            if (!looksLikeNeoForge && root.TryGetProperty("libraries", out var libraries) && libraries.ValueKind == JsonValueKind.Array)
            {
                foreach (var library in libraries.EnumerateArray())
                {
                    if (library.ValueKind == JsonValueKind.Object &&
                        LoaderInstallerSupport.TryGetString(library, "name", out var name) &&
                        name is not null &&
                        (name.Contains("neoforged", StringComparison.OrdinalIgnoreCase) ||
                         name.Contains("neoforge", StringComparison.OrdinalIgnoreCase)))
                    {
                        looksLikeNeoForge = true;
                        break;
                    }
                }
            }

            if (!string.Equals(inheritsFrom, minecraftVersion, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(id, targetId, StringComparison.OrdinalIgnoreCase) ||
                !looksLikeNeoForge)
            {
                return $"目标版本目录已存在且不是 Minecraft {minecraftVersion} 的 NeoForge 实例：{targetId}。为避免覆盖现有版本，已取消安装。";
            }

            return null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return "目标版本目录中的版本 JSON 无法解析，已取消安装以避免覆盖现有实例。";
        }
    }

    private static bool IsInstallerProgressLine(string line)
    {
        if (line.StartsWith("Copying ", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("Patching ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return line.Contains("Downloading", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Installing", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Injecting", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Successfully", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("error", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Exception", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Running", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Processor", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Extracting", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Validating", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Checksum", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("Building", StringComparison.OrdinalIgnoreCase) ||
               line.StartsWith("Target Directory", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> FetchStringAsync(HttpClient client, string url, CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(RequestTimeoutSeconds));

        using var response = await client
            .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new HttpRequestException("资源不存在（HTTP 404）。", null, HttpStatusCode.NotFound);

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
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
            // 临时文件清理失败不影响主流程。
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 临时目录清理失败不影响主流程。
        }
    }

    private static void Report(IProgress<InstallProgress>? progress, InstallStage stage, string message)
    {
        try
        {
            progress?.Report(new InstallProgress
            {
                Stage = stage,
                Message = message,
                Fraction = 0
            });
        }
        catch (Exception)
        {
            // 进度回调属于 UI 层；其异常不应中断安装。
        }
    }
}
