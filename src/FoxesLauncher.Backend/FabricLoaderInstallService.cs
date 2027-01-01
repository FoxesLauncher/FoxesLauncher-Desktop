using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// Fabric 加载器安装：读取官方 Fabric Meta 的版本列表与 profile JSON，把 profile 写入新的版本目录，
/// 再复用 <see cref="IGameInstallService"/> 的补全流程下载 Fabric 库与原版资源。
///
/// 不使用 ProjBobcat 2.1.2 的 FabricInstaller：它不下载库、丢弃 profile 的 arguments.jvm，
/// 并且在目标目录已存在时会清空整个版本目录（可能删掉 mods/saves）。
/// </summary>
public sealed class FabricLoaderInstallService : ILoaderInstallService
{
    internal const string MetaBaseUrl = "https://meta.fabricmc.net";

    private const int RequestTimeoutSeconds = 30;

    private static readonly JsonSerializerOptions ProfileJsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IGameInstallService _installService;
    private readonly ILogger<FabricLoaderInstallService> _logger;

    public FabricLoaderInstallService(
        IHttpClientFactory httpClientFactory,
        IGameInstallService installService,
        ILogger<FabricLoaderInstallService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _installService = installService;
        _logger = logger;
    }

    public async Task<IReadOnlyList<LoaderVersionOption>> GetLoaderVersionsAsync(
        string minecraftVersion,
        GameLoaderKind loader,
        CancellationToken cancellationToken = default)
    {
        if (loader != GameLoaderKind.Fabric)
            throw new ArgumentOutOfRangeException(nameof(loader), "当前只支持 Fabric 加载器。");

        if (!InstallRequestValidator.IsSafeVersionId(minecraftVersion))
            throw new ArgumentException("Minecraft 版本 ID 包含无效字符。", nameof(minecraftVersion));

        var url = $"{MetaBaseUrl}/v2/versions/loader/{Uri.EscapeDataString(minecraftVersion)}";
        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);

        string json;
        try
        {
            json = await FetchStringAsync(client, url, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            // 该 Minecraft 版本没有可用的 Fabric 加载器。
            return [];
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidOperationException)
        {
            _logger.LogWarning(
                "获取 Fabric 加载器列表失败：{ErrorType}: {ErrorMessage}",
                exception.GetType().Name,
                SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            throw new InvalidOperationException(
                "获取 Fabric 加载器版本失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200),
                exception);
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                return [];

            var result = new List<LoaderVersionOption>();
            foreach (var entry in document.RootElement.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object)
                    continue;

                if (!entry.TryGetProperty("loader", out var loaderElement) || loaderElement.ValueKind != JsonValueKind.Object)
                    continue;

                if (!loaderElement.TryGetProperty("version", out var versionElement) || versionElement.ValueKind != JsonValueKind.String)
                    continue;

                var version = versionElement.GetString();
                if (!InstallRequestValidator.IsSafeVersionId(version))
                    continue;

                var stable = loaderElement.TryGetProperty("stable", out var stableElement) &&
                             stableElement.ValueKind == JsonValueKind.True;

                result.Add(new LoaderVersionOption
                {
                    Version = version!,
                    IsStable = stable,
                    MinecraftVersion = minecraftVersion,
                    Loader = GameLoaderKind.Fabric
                });
            }

            return result;
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("解析 Fabric 加载器列表失败：返回内容不是有效的 JSON。", exception);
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

        if (request.Loader != GameLoaderKind.Fabric)
            return InstallResult.Failure("此服务只支持 Fabric 加载器。", request.VersionId ?? string.Empty);

        cancellationToken.ThrowIfCancellationRequested();

        var targetId = request.ResolveVersionId();
        var minecraftVersion = request.MinecraftVersion.Trim();
        var loaderVersion = request.LoaderVersion.Trim();

        string root;
        try
        {
            root = ProjBobcatGameLauncher.NormalizeDirectory(request.GameDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return InstallResult.Failure("游戏目录路径无效：" + exception.Message, targetId);
        }

        if (string.Equals(targetId, minecraftVersion, StringComparison.OrdinalIgnoreCase))
            return InstallResult.Failure("目标版本 ID 不能与原版版本相同。", targetId);

        var versionsRoot = Path.Combine(root, "versions");
        var parentDirectory = Path.Combine(versionsRoot, minecraftVersion);
        var parentJsonPath = Path.Combine(parentDirectory, minecraftVersion + ".json");
        if (!Directory.Exists(parentDirectory) || !File.Exists(parentJsonPath))
        {
            return InstallResult.Failure(
                $"请先安装 Minecraft {minecraftVersion} 原版版本，再为它安装 Fabric 加载器。",
                targetId);
        }

        var parentError = ValidateBaseVersion(parentJsonPath, minecraftVersion);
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

            var existingError = ValidateExistingLoaderProfile(targetJsonPath, minecraftVersion, targetId);
            if (existingError is not null)
                return InstallResult.Failure(existingError, targetId);

            reuseExisting = true;
        }

        Report(progress, InstallStage.Preparing, $"正在获取 Fabric {loaderVersion} 的配置…");
        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
        var profileUrl = $"{MetaBaseUrl}/v2/versions/loader/{Uri.EscapeDataString(minecraftVersion)}/{Uri.EscapeDataString(loaderVersion)}/profile/json";

        string profileJson;
        try
        {
            profileJson = await FetchStringAsync(client, profileUrl, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return InstallResult.Failure(
                $"Fabric 加载器 {loaderVersion} 不支持 Minecraft {minecraftVersion}（未找到对应配置）。",
                targetId);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidOperationException)
        {
            return InstallResult.Failure(
                "获取 Fabric 配置失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300),
                targetId);
        }

        JsonObject profile;
        try
        {
            profile = BuildProfile(profileJson, targetId, minecraftVersion);
        }
        catch (InvalidOperationException exception)
        {
            return InstallResult.Failure(exception.Message, targetId);
        }

        if (!reuseExisting)
        {
            try
            {
                await WriteTextAtomicAsync(targetJsonPath, profile.ToJsonString(ProfileJsonOptions), cancellationToken)
                    .ConfigureAwait(false);
                _logger.LogInformation("已写入 Fabric 版本 JSON：{VersionJsonPath}", targetJsonPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return InstallResult.Failure(
                    "写入 Fabric 版本信息失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300),
                    targetId);
            }
        }
        else
        {
            _logger.LogInformation("Fabric 版本 {VersionId} 已存在，跳过写入并补全缺失资源", targetId);
        }

        Report(progress, InstallStage.Preparing, "正在补全 Fabric 运行库与原版资源…");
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

    private static JsonObject BuildProfile(string profileJson, string targetId, string minecraftVersion)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(profileJson);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Fabric 配置无法解析（返回内容不是有效的 JSON）。");
        }

        if (node is not JsonObject profile)
            throw new InvalidOperationException("Fabric 配置格式不正确。");

        var inheritsFrom = TryGetString(profile, "inheritsFrom");
        if (!string.Equals(inheritsFrom, minecraftVersion, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Fabric 配置与 Minecraft {minecraftVersion} 不匹配（inheritsFrom={inheritsFrom ?? "缺失"}）。");
        }

        var mainClass = TryGetString(profile, "mainClass");
        if (string.IsNullOrWhiteSpace(mainClass) || !mainClass.Contains("fabric", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("返回的配置不是 Fabric 加载器配置（缺少 Fabric mainClass）。");

        if (profile["libraries"] is not JsonArray { Count: > 0 })
            throw new InvalidOperationException("Fabric 配置缺少运行库列表。");

        // 只改写 id；arguments.jvm、libraries 等其它字段保持官方原样，确保 Fabric 的 JVM 参数完整保留。
        profile["id"] = targetId;
        return profile;
    }

    private static string? ValidateBaseVersion(string parentJsonPath, string minecraftVersion)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(parentJsonPath));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return $"Minecraft {minecraftVersion} 的版本 JSON 格式不正确，无法安装 Fabric。";

            if (!root.TryGetProperty("mainClass", out var mainClassElement) ||
                mainClassElement.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(mainClassElement.GetString()))
            {
                return $"Minecraft {minecraftVersion} 的版本 JSON 缺少 mainClass，无法安装 Fabric。";
            }

            if (!root.TryGetProperty("id", out var idElement) ||
                idElement.ValueKind != JsonValueKind.String ||
                !string.Equals(idElement.GetString(), minecraftVersion, StringComparison.OrdinalIgnoreCase))
            {
                return $"Minecraft {minecraftVersion} 的版本 JSON 的 id 与目录名不一致，无法安装 Fabric（请使用标准原版版本目录）。";
            }

            return null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return "无法读取 Minecraft " + minecraftVersion + " 的版本 JSON：" +
                   SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200);
        }
    }

    private static string? ValidateExistingLoaderProfile(string targetJsonPath, string minecraftVersion, string targetId)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(targetJsonPath));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return "目标版本目录中的版本 JSON 格式不正确，已取消安装以避免覆盖现有实例。";

            var inheritsFrom = root.TryGetProperty("inheritsFrom", out var inheritsElement) && inheritsElement.ValueKind == JsonValueKind.String
                ? inheritsElement.GetString()
                : null;
            var mainClass = root.TryGetProperty("mainClass", out var mainClassElement) && mainClassElement.ValueKind == JsonValueKind.String
                ? mainClassElement.GetString()
                : null;

            if (!string.Equals(inheritsFrom, minecraftVersion, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(mainClass) ||
                !mainClass.Contains("fabric", StringComparison.OrdinalIgnoreCase))
            {
                return $"目标版本目录已存在且不是 Minecraft {minecraftVersion} 的 Fabric 实例：{targetId}。为避免覆盖现有版本，已取消安装。";
            }

            return null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return "目标版本目录中的版本 JSON 无法解析，已取消安装以避免覆盖现有实例。";
        }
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

    private static async Task WriteTextAtomicAsync(string path, string content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tempPath = path + ".foxes-tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllTextAsync(tempPath, content, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // 临时文件清理失败不影响主流程。
            }
        }
    }

    private static string? TryGetString(JsonObject obj, string name) =>
        obj[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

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
