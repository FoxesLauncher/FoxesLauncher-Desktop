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
/// 基于官方 Meta profile JSON 的加载器安装（Fabric 与 Quilt 共用）：读取版本列表与 profile，
/// 把 profile 写入新的版本目录，再复用 <see cref="IGameInstallService"/> 补全打包器库与原版资源。
///
/// 不使用 ProjBobcat 2.1.2 的 FabricInstaller/QuiltInstaller：它们不下载库、丢弃 profile 的 arguments.jvm，
/// 并可能在目标目录已存在时清空整个版本目录（可能删掉 mods/saves）。
/// </summary>
public abstract class MetaLoaderInstallService : ILoaderInstallService
{
    private const int RequestTimeoutSeconds = 30;

    private static readonly JsonSerializerOptions ProfileJsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IGameInstallService _installService;
    private readonly ILogger _logger;

    protected MetaLoaderInstallService(
        IHttpClientFactory httpClientFactory,
        IGameInstallService installService,
        ILogger logger)
    {
        _httpClientFactory = httpClientFactory;
        _installService = installService;
        _logger = logger;
    }

    /// <summary>此服务负责的加载器类型。</summary>
    protected abstract GameLoaderKind SupportedLoader { get; }

    /// <summary>面向用户的加载器名称（Fabric / Quilt）。</summary>
    protected abstract string LoaderDisplayName { get; }

    /// <summary>Meta 服务根地址，例如 https://meta.fabricmc.net。</summary>
    protected abstract string MetaBaseUrl { get; }

    /// <summary>Meta API 版本段（Fabric 为 v2，Quilt 为 v3）。</summary>
    protected abstract string MetaApiVersion { get; }

    /// <summary>版本列表是否提供 loader.stable 标记（Fabric 有，Quilt 没有）。</summary>
    protected abstract bool ReadsStableFlag { get; }

    /// <summary>校验 profile 的 mainClass 时使用的加载器特征字符串。</summary>
    protected abstract string MainClassToken { get; }

    /// <summary>对解析出的版本列表做排序或筛选；默认保持官方顺序。</summary>
    protected virtual IReadOnlyList<LoaderVersionOption> ArrangeVersions(IReadOnlyList<LoaderVersionOption> versions) => versions;

    public async Task<IReadOnlyList<LoaderVersionOption>> GetLoaderVersionsAsync(
        string minecraftVersion,
        GameLoaderKind loader,
        CancellationToken cancellationToken = default)
    {
        if (loader != SupportedLoader)
            throw new ArgumentOutOfRangeException(nameof(loader), $"此服务只支持 {LoaderDisplayName} 加载器。");

        if (!InstallRequestValidator.IsSafeVersionId(minecraftVersion))
            throw new ArgumentException("Minecraft 版本 ID 包含无效字符。", nameof(minecraftVersion));

        var url = $"{MetaBaseUrl}/{MetaApiVersion}/versions/loader/{Uri.EscapeDataString(minecraftVersion)}";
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
            // 该 Minecraft 版本没有可用的加载器。
            return [];
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidOperationException)
        {
            _logger.LogWarning(
                "获取 {Loader} 加载器列表失败：{ErrorType}: {ErrorMessage}",
                LoaderDisplayName,
                exception.GetType().Name,
                SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            throw new InvalidOperationException(
                $"获取 {LoaderDisplayName} 加载器版本失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200),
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

                var stableFlag = loaderElement.TryGetProperty("stable", out var stableElement) &&
                                 stableElement.ValueKind == JsonValueKind.True;
                // Quilt Meta v3 没有 stable 字段：带预发布后缀（例如 -beta.1）的版本不视为稳定版。
                var stable = ReadsStableFlag ? stableFlag : !version!.Contains('-');

                result.Add(new LoaderVersionOption
                {
                    Version = version!,
                    IsStable = stable,
                    MinecraftVersion = minecraftVersion,
                    Loader = SupportedLoader
                });
            }

            return ArrangeVersions(result);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"解析 {LoaderDisplayName} 加载器列表失败：返回内容不是有效的 JSON。", exception);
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

        if (request.Loader != SupportedLoader)
            return InstallResult.Failure($"此服务只支持 {LoaderDisplayName} 加载器。", request.VersionId ?? string.Empty);

        cancellationToken.ThrowIfCancellationRequested();

        var targetId = request.ResolveVersionId();
        var minecraftVersion = request.MinecraftVersion.Trim();
        var loaderVersion = request.LoaderVersion.Trim();
        var loaderName = LoaderDisplayName;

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
                $"请先安装 Minecraft {minecraftVersion} 原版版本，再为它安装 {loaderName} 加载器。",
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

        Report(progress, InstallStage.Preparing, $"正在获取 {loaderName} {loaderVersion} 的配置…");
        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
        var profileUrl = $"{MetaBaseUrl}/{MetaApiVersion}/versions/loader/{Uri.EscapeDataString(minecraftVersion)}/{Uri.EscapeDataString(loaderVersion)}/profile/json";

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
                $"{loaderName} 加载器 {loaderVersion} 不支持 Minecraft {minecraftVersion}（未找到对应配置）。",
                targetId);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidOperationException)
        {
            return InstallResult.Failure(
                $"获取 {loaderName} 配置失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300),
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
                _logger.LogInformation("已写入 {Loader} 版本 JSON：{VersionJsonPath}", loaderName, targetJsonPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return InstallResult.Failure(
                    $"写入 {loaderName} 版本信息失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300),
                    targetId);
            }
        }
        else
        {
            _logger.LogInformation("{Loader} 版本 {VersionId} 已存在，跳过写入并补全缺失资源", loaderName, targetId);
        }

        Report(progress, InstallStage.Preparing, $"正在补全 {loaderName} 运行库与原版资源…");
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

    private JsonObject BuildProfile(string profileJson, string targetId, string minecraftVersion)
    {
        var loaderName = LoaderDisplayName;
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(profileJson);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException($"{loaderName} 配置无法解析（返回内容不是有效的 JSON）。");
        }

        if (node is not JsonObject profile)
            throw new InvalidOperationException($"{loaderName} 配置格式不正确。");

        var inheritsFrom = TryGetString(profile, "inheritsFrom");
        if (!string.Equals(inheritsFrom, minecraftVersion, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"{loaderName} 配置与 Minecraft {minecraftVersion} 不匹配（inheritsFrom={inheritsFrom ?? "缺失"}）。");
        }

        var mainClass = TryGetString(profile, "mainClass");
        if (string.IsNullOrWhiteSpace(mainClass) || !mainClass.Contains(MainClassToken, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"返回的配置不是 {loaderName} 加载器配置（缺少 {loaderName} mainClass）。");

        if (profile["libraries"] is not JsonArray { Count: > 0 })
            throw new InvalidOperationException($"{loaderName} 配置缺少运行库列表。");

        // 只改写 id；arguments.jvm、libraries 等其它字段保持官方原样，确保加载器的 JVM 参数完整保留。
        profile["id"] = targetId;
        return profile;
    }

    private string? ValidateBaseVersion(string parentJsonPath, string minecraftVersion)
    {
        var loaderName = LoaderDisplayName;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(parentJsonPath));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return $"Minecraft {minecraftVersion} 的版本 JSON 格式不正确，无法安装 {loaderName}。";

            if (!root.TryGetProperty("mainClass", out var mainClassElement) ||
                mainClassElement.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(mainClassElement.GetString()))
            {
                return $"Minecraft {minecraftVersion} 的版本 JSON 缺少 mainClass，无法安装 {loaderName}。";
            }

            if (!root.TryGetProperty("id", out var idElement) ||
                idElement.ValueKind != JsonValueKind.String ||
                !string.Equals(idElement.GetString(), minecraftVersion, StringComparison.OrdinalIgnoreCase))
            {
                return $"Minecraft {minecraftVersion} 的版本 JSON 的 id 与目录名不一致，无法安装 {loaderName}（请使用标准原版版本目录）。";
            }

            return null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return $"无法读取 Minecraft {minecraftVersion} 的版本 JSON：" +
                   SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200);
        }
    }

    private string? ValidateExistingLoaderProfile(string targetJsonPath, string minecraftVersion, string targetId)
    {
        var loaderName = LoaderDisplayName;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(targetJsonPath));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return $"目标版本目录中的版本 JSON 格式不正确，已取消安装以避免覆盖现有实例。";

            var inheritsFrom = root.TryGetProperty("inheritsFrom", out var inheritsElement) && inheritsElement.ValueKind == JsonValueKind.String
                ? inheritsElement.GetString()
                : null;
            var mainClass = root.TryGetProperty("mainClass", out var mainClassElement) && mainClassElement.ValueKind == JsonValueKind.String
                ? mainClassElement.GetString()
                : null;

            if (!string.Equals(inheritsFrom, minecraftVersion, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(mainClass) ||
                !mainClass.Contains(MainClassToken, StringComparison.OrdinalIgnoreCase))
            {
                return $"目标版本目录已存在且不是 Minecraft {minecraftVersion} 的 {loaderName} 实例：{targetId}。为避免覆盖现有版本，已取消安装。";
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
