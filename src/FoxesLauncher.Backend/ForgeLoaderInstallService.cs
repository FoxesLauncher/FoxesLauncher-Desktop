using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using FoxesLauncher.Core.Services;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// Forge 安装：下载官方 Forge 安装器并用所选 Java 运行 `--installClient`，再复用资源补全。
/// 安装器负责下载 Forge 库并运行处理器；本服务负责前置校验、launcher_profiles.json、Java 选择、日志与失败诊断。
/// 不使用 ProjBobcat 的 HighVersionForgeInstaller：它不检查处理器退出码，版本与快照支持也不完整。
/// </summary>
public sealed class ForgeLoaderInstallService : ILoaderInstallService
{
    public const string ForgeMavenOfficialRoot = "https://maven.minecraftforge.net";
    public const string ForgeMavenMirrorRoot = "https://bmclapi2.bangbang93.com/maven";

    private const string MetadataPath = "net/minecraftforge/forge/maven-metadata.xml";
    private const int RequestTimeoutSeconds = 30;
    private const int InstallerDownloadTimeoutSeconds = 180;

    private static readonly Regex Sha1Regex = new("[0-9a-fA-F]{40}", RegexOptions.Compiled);
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };
    private static readonly IComparer<string> ForgeVersionComparer = Comparer<string>.Create(CompareForgeVersions);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IGameInstallService _installService;
    private readonly IJavaRuntimeProvider _javaRuntimeProvider;
    private readonly IForgeInstallerRunner _installerRunner;
    private readonly ILogger<ForgeLoaderInstallService> _logger;

    public ForgeLoaderInstallService(
        IHttpClientFactory httpClientFactory,
        IGameInstallService installService,
        IJavaRuntimeProvider javaRuntimeProvider,
        IForgeInstallerRunner installerRunner,
        ILogger<ForgeLoaderInstallService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _installService = installService;
        _javaRuntimeProvider = javaRuntimeProvider;
        _installerRunner = installerRunner;
        _logger = logger;
    }

    public async Task<IReadOnlyList<LoaderVersionOption>> GetLoaderVersionsAsync(
        string minecraftVersion,
        GameLoaderKind loader,
        CancellationToken cancellationToken = default)
    {
        if (loader != GameLoaderKind.Forge)
            throw new ArgumentOutOfRangeException(nameof(loader), "此服务只支持 Forge 加载器。");

        if (!InstallRequestValidator.IsSafeVersionId(minecraftVersion))
            throw new ArgumentException("Minecraft 版本 ID 包含无效字符。", nameof(minecraftVersion));

        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
        var urls = new[]
        {
            $"{ForgeMavenOfficialRoot}/{MetadataPath}",
            $"{ForgeMavenMirrorRoot}/{MetadataPath}"
        };

        string? xml = null;
        Exception? lastError = null;
        foreach (var url in urls)
        {
            try
            {
                xml = await FetchStringAsync(client, url, cancellationToken).ConfigureAwait(false);
                break;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
            {
                lastError = exception;
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidOperationException)
            {
                lastError = exception;
            }
        }

        if (xml is null)
        {
            if (lastError is HttpRequestException { StatusCode: HttpStatusCode.NotFound })
                return [];

            _logger.LogWarning(
                "获取 Forge 版本列表失败：{ErrorType}: {ErrorMessage}",
                lastError?.GetType().Name ?? "未知错误",
                lastError is null ? "未知错误" : SensitiveDataRedactor.RedactAndTruncate(lastError.Message, 200));
            throw new InvalidOperationException(
                "获取 Forge 版本列表失败：" + SensitiveDataRedactor.RedactAndTruncate(lastError?.Message ?? "未知错误", 200),
                lastError);
        }

        try
        {
            var prefix = minecraftVersion + "-";
            return XDocument.Parse(xml)
                .Descendants()
                .Where(element => element.Name.LocalName == "version")
                .Select(element => element.Value.Trim())
                .Where(version => version.Length > prefix.Length && version.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Select(version => version[prefix.Length..])
                .Where(version => InstallRequestValidator.IsSafeVersionId(version))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(version => version, ForgeVersionComparer)
                .Select(version => new LoaderVersionOption
                {
                    Version = version,
                    // Forge 的 maven 元数据没有稳定版标记；不显示“稳定版”后缀，默认选择最新版本。
                    IsStable = false,
                    MinecraftVersion = minecraftVersion,
                    Loader = GameLoaderKind.Forge
                })
                .ToList();
        }
        catch (System.Xml.XmlException exception)
        {
            throw new InvalidOperationException("解析 Forge 版本列表失败：返回内容不是有效的 XML。", exception);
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

        if (request.Loader != GameLoaderKind.Forge)
            return InstallResult.Failure("此服务只支持 Forge 加载器。", request.VersionId ?? string.Empty);

        cancellationToken.ThrowIfCancellationRequested();

        var minecraftVersion = request.MinecraftVersion.Trim();
        var forgeVersion = request.LoaderVersion.Trim();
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
                $"请先安装 Minecraft {minecraftVersion} 原版版本，再为它安装 Forge 加载器。",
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

            var existingError = ValidateExistingForgeProfile(targetJsonPath, minecraftVersion, targetId);
            if (existingError is not null)
                return InstallResult.Failure(existingError, targetId);

            reuseExisting = true;
        }

        Report(progress, InstallStage.Preparing, "正在选择安装 Forge 所需的 Java…");
        var javaResolution = await ResolveJavaAsync(request, requiredJavaMajor, cancellationToken).ConfigureAwait(false);
        if (javaResolution.Error is not null)
            return InstallResult.Failure(javaResolution.Error, targetId);
        var java = javaResolution.Runtime!;

        var profilesError = EnsureLauncherProfiles(root, minecraftVersion);
        if (profilesError is not null)
            return InstallResult.Failure(profilesError, targetId);

        if (!reuseExisting)
        {
            Report(progress, InstallStage.Preparing, $"正在下载 Forge {forgeVersion} 安装器…");
            var tempDirectory = Path.Combine(Path.GetTempPath(), "FoxesLauncher", "forge-installers", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);
            var installerPath = Path.Combine(tempDirectory, $"forge-{minecraftVersion}-{forgeVersion}-installer.jar");

            try
            {
                var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
                var downloadError = await DownloadInstallerAsync(
                    client,
                    request.DownloadSource,
                    minecraftVersion,
                    forgeVersion,
                    installerPath,
                    cancellationToken).ConfigureAwait(false);
                if (downloadError is not null)
                    return InstallResult.Failure(downloadError, targetId);

                Report(progress, InstallStage.Preparing, $"正在运行 Forge 安装器（Java {java.MajorVersion}）…");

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
                        Report(progress, InstallStage.Preparing, "Forge 安装器：" + SensitiveDataRedactor.RedactAndTruncate(trimmed, 160));
                }

                ForgeInstallerRunResult run;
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
                        "运行 Forge 安装器失败：{VersionId}：{ExceptionType}: {ExceptionMessage}",
                        targetId,
                        exception.GetType().Name,
                        SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300));
                    return InstallResult.Failure(
                        "运行 Forge 安装器失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300),
                        targetId);
                }

                if (run.Error is not null || run.ExitCode != 0)
                {
                    var detail = run.Error ?? string.Join(" ", run.OutputTail.TakeLast(3));
                    _logger.LogWarning(
                        "Forge 安装器失败：{VersionId}，退出码 {ExitCode}；输出尾部：{Output}",
                        targetId,
                        run.ExitCode,
                        string.Join(" | ", run.OutputTail.TakeLast(5)));
                    return InstallResult.Failure(
                        $"Forge 安装器运行失败（退出码 {run.ExitCode}）：{SensitiveDataRedactor.RedactAndTruncate(detail, 400)}",
                        targetId);
                }

                if (!File.Exists(targetJsonPath))
                {
                    return InstallResult.Failure(
                        $"Forge 安装器已结束，但未生成 versions/{targetId}/{targetId}.json。请查看日志后重试。",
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
            _logger.LogInformation("Forge 版本 {VersionId} 已存在，跳过安装器并补全缺失资源", targetId);
        }

        Report(progress, InstallStage.Preparing, "正在补全 Forge 与原版资源…");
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
                return (null, $"运行 Forge 安装器需要 Java {requiredJavaMajor.Value} 或更高版本，但设置的 Java 为 {probed.MajorVersion}。请安装合适的 Java，或在设置中修改 Java 路径。");
            }

            return (probed, null);
        }

        var runtimes = await _javaRuntimeProvider.DiscoverAsync(cancellationToken).ConfigureAwait(false);
        var selected = JavaRuntimeSelector.Select(runtimes, requiredJavaMajor);
        if (selected is null)
        {
            return (null, "未检测到可用的 Java 运行时，无法运行 Forge 安装器。请先安装 Java，或在设置中指定 Java 可执行文件路径。");
        }

        if (requiredJavaMajor is > 0 && selected.MajorVersion < requiredJavaMajor.Value)
        {
            return (null, $"该版本需要 Java {requiredJavaMajor.Value} 或更高版本，但本机只检测到 Java {selected.MajorVersion}（{selected.ExecutablePath}）。请安装合适的 Java，或在设置中手动指定。");
        }

        return (selected, null);
    }

    private async Task<string?> DownloadInstallerAsync(
        HttpClient client,
        DownloadSource source,
        string minecraftVersion,
        string forgeVersion,
        string destinationPath,
        CancellationToken cancellationToken)
    {
        var fullVersion = $"{minecraftVersion}-{forgeVersion}";
        var official = $"{ForgeMavenOfficialRoot}/net/minecraftforge/forge/{fullVersion}/forge-{fullVersion}-installer.jar";
        var mirror = $"{ForgeMavenMirrorRoot}/net/minecraftforge/forge/{fullVersion}/forge-{fullVersion}-installer.jar";

        var urls = new List<string>();
        if (source == DownloadSource.Bmclapi)
            urls.Add(mirror);
        urls.Add(official);

        Exception? lastError = null;
        foreach (var url in urls)
        {
            var tempPath = destinationPath + ".part";
            try
            {
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(InstallerDownloadTimeoutSeconds));

                using var response = await client
                    .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                    .ConfigureAwait(false);

                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    lastError = new HttpRequestException("安装器不存在（HTTP 404）。", null, HttpStatusCode.NotFound);
                    continue;
                }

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
                lastError = exception;
            }
            finally
            {
                TryDeleteFile(tempPath);
            }
        }

        return "下载 Forge 安装器失败：" + SensitiveDataRedactor.RedactAndTruncate(lastError?.Message ?? "未知错误", 300);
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

            _logger.LogWarning("Forge 安装器 SHA1 校验失败：期望 {Expected}，实际 {Actual}", match.Value, actual);
            return "Forge 安装器 SHA1 校验失败，已取消安装。";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
        {
            // 拿不到 .sha1 附属文件时继续（安装器本身会校验它下载的内容；HTTPS 仍提供传输保护）。
            _logger.LogDebug("未能校验 Forge 安装器 SHA1：{ErrorType}", exception.GetType().Name);
            return null;
        }
    }

    private static string? EnsureLauncherProfiles(string root, string minecraftVersion)
    {
        var path = Path.Combine(root, "launcher_profiles.json");
        if (File.Exists(path))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                if (document.RootElement.ValueKind != JsonValueKind.Object ||
                    !document.RootElement.TryGetProperty("profiles", out var profiles) ||
                    profiles.ValueKind != JsonValueKind.Object)
                {
                    return "launcher_profiles.json 格式不正确（缺少 profiles 对象），无法运行 Forge 安装器。请先修复该文件（或备份后删除）再重试。";
                }

                return null;
            }
            catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
            {
                return "launcher_profiles.json 无法解析，无法运行 Forge 安装器。请先修复该文件（或备份后删除）再重试。";
            }
        }

        // Forge 官方安装器要求游戏目录中存在 launcher profile；缺失时创建一个最小有效档案。
        try
        {
            var profile = new JsonObject
            {
                ["name"] = minecraftVersion,
                ["type"] = "custom",
                ["lastVersionId"] = minecraftVersion,
                ["gameDir"] = root
            };
            var document = new JsonObject
            {
                ["profiles"] = new JsonObject { [minecraftVersion] = profile },
                ["selectedProfile"] = minecraftVersion,
                ["clientToken"] = "f0e5a0d1-7c3b-4a5e-9d2f-1b6c8e4a2d70",
                ["launcherVersion"] = new JsonObject { ["name"] = "2.1.3", ["format"] = 21 }
            };

            WriteTextAtomic(path, document.ToJsonString(IndentedJson));
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return "无法创建 launcher_profiles.json：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200);
        }
    }

    private static string? ValidateBaseVersion(string parentJsonPath, string minecraftVersion, out int? requiredJavaMajor)
    {
        requiredJavaMajor = null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(parentJsonPath));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return $"Minecraft {minecraftVersion} 的版本 JSON 格式不正确，无法安装 Forge。";

            if (!TryGetString(root, "mainClass", out var mainClass) || string.IsNullOrWhiteSpace(mainClass))
                return $"Minecraft {minecraftVersion} 的版本 JSON 缺少 mainClass，无法安装 Forge。";

            if (!TryGetString(root, "id", out var id) ||
                !string.Equals(id, minecraftVersion, StringComparison.OrdinalIgnoreCase))
            {
                return $"Minecraft {minecraftVersion} 的版本 JSON 的 id 与目录名不一致，无法安装 Forge（请使用标准原版版本目录）。";
            }

            if (root.TryGetProperty("javaVersion", out var javaVersion) &&
                javaVersion.ValueKind == JsonValueKind.Object &&
                javaVersion.TryGetProperty("majorVersion", out var majorElement) &&
                majorElement.ValueKind == JsonValueKind.Number &&
                majorElement.TryGetInt32(out var major) &&
                major > 0)
            {
                requiredJavaMajor = major;
            }

            return null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return "无法读取 Minecraft " + minecraftVersion + " 的版本 JSON：" +
                   SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200);
        }
    }

    private static string? ValidateExistingForgeProfile(string targetJsonPath, string minecraftVersion, string targetId)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(targetJsonPath));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return "目标版本目录中的版本 JSON 格式不正确，已取消安装以避免覆盖现有实例。";

            var inheritsFrom = TryGetString(root, "inheritsFrom", out var inherits) ? inherits : null;
            var mainClass = TryGetString(root, "mainClass", out var main) ? main : null;

            if (!string.Equals(inheritsFrom, minecraftVersion, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(mainClass) ||
                !mainClass.Contains("forge", StringComparison.OrdinalIgnoreCase))
            {
                return $"目标版本目录已存在且不是 Minecraft {minecraftVersion} 的 Forge 实例：{targetId}。为避免覆盖现有版本，已取消安装。";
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

    private static int CompareForgeVersions(string? left, string? right)
    {
        var leftParts = (left ?? string.Empty).Split('.', '-');
        var rightParts = (right ?? string.Empty).Split('.', '-');
        for (var index = 0; index < Math.Max(leftParts.Length, rightParts.Length); index++)
        {
            var leftPart = index < leftParts.Length ? leftParts[index] : "0";
            var rightPart = index < rightParts.Length ? rightParts[index] : "0";
            var leftIsNumber = int.TryParse(leftPart, out var leftNumber);
            var rightIsNumber = int.TryParse(rightPart, out var rightNumber);
            var compare = leftIsNumber && rightIsNumber
                ? leftNumber.CompareTo(rightNumber)
                : string.CompareOrdinal(leftPart, rightPart);
            if (compare != 0)
                return compare;
        }

        return string.CompareOrdinal(left, right);
    }

    private static bool TryGetString(JsonElement element, string name, out string? value)
    {
        if (element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String)
        {
            value = property.GetString();
            return true;
        }

        value = null;
        return false;
    }

    private static void WriteTextAtomic(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tempPath = path + ".foxes-tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(tempPath, content, new UTF8Encoding(false));
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            TryDeleteFile(tempPath);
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
