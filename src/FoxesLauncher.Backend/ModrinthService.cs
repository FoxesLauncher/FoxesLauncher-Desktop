using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// 通过 Modrinth v2 API 搜索与安装 mod：搜索按当前实例的 Minecraft 版本与加载器筛选；
/// 安装时取最新兼容版本（优先 release），下载主文件并校验 SHA1 与大小后写入 versions/&lt;id&gt;/mods。
/// 只写目标实例的 mods 目录，不覆盖同名文件、不跟随链接、不自动安装依赖。
/// </summary>
public sealed class ModrinthService : IModCatalogService
{
    public const string ApiRoot = "https://api.modrinth.com/v2";
    public const string UserAgent = "FoxesLauncher/0.1.0 (+https://github.com/FoxesLauncher/FoxesLauncher-Desktop)";

    private const int SearchTimeoutSeconds = 30;
    private const int VersionsTimeoutSeconds = 30;
    private const int DownloadTimeoutSeconds = 180;
    private const int MaxSearchLimit = 20;
    private const int MaxDescriptionLength = 240;
    private const int MaxQueryLength = 64;
    private const long MaxModFileBytes = 256L * 1024 * 1024;

    private static readonly Regex ProjectIdRegex = new("^[A-Za-z0-9_-]{1,64}$", RegexOptions.Compiled);
    private static readonly Regex Sha1Regex = new("^[0-9a-fA-F]{40}$", RegexOptions.Compiled);
    private static readonly char[] InvalidFileNameChars = ['/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<ModrinthService> _logger;

    public ModrinthService(IHttpClientFactory httpClientFactory, ILogger<ModrinthService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>仅 Fabric / Quilt / Forge / NeoForge 实例可以按加载器筛选并安装 Modrinth mod。</summary>
    public static bool IsSupportedLoader(GameLoaderKind loader) =>
        loader is GameLoaderKind.Fabric or GameLoaderKind.Quilt or GameLoaderKind.Forge or GameLoaderKind.NeoForge;

    public static string MapLoader(GameLoaderKind loader) => loader switch
    {
        GameLoaderKind.Fabric => "fabric",
        GameLoaderKind.Quilt => "quilt",
        GameLoaderKind.Forge => "forge",
        GameLoaderKind.NeoForge => "neoforge",
        _ => throw new ArgumentException("仅 Fabric、Quilt、Forge 与 NeoForge 实例支持 Modrinth。", nameof(loader))
    };

    internal static string BuildSearchUrl(string query, string minecraftVersion, GameLoaderKind loader, int limit)
    {
        var facets = JsonSerializer.Serialize(new[]
        {
            new[] { "project_type:mod" },
            new[] { $"versions:{minecraftVersion}" },
            new[] { $"categories:{MapLoader(loader)}" }
        });

        return $"{ApiRoot}/search?query={Uri.EscapeDataString(query)}&limit={limit}&index=relevance&facets={Uri.EscapeDataString(facets)}";
    }

    internal static string BuildVersionsUrl(string projectId, string minecraftVersion, GameLoaderKind loader)
    {
        var loaders = Uri.EscapeDataString(JsonSerializer.Serialize(new[] { MapLoader(loader) }));
        var gameVersions = Uri.EscapeDataString(JsonSerializer.Serialize(new[] { minecraftVersion }));
        return $"{ApiRoot}/project/{Uri.EscapeDataString(projectId)}/version?loaders={loaders}&game_versions={gameVersions}";
    }

    public async Task<IReadOnlyList<ModProjectSummary>> SearchModsAsync(
        string query,
        string minecraftVersion,
        GameLoaderKind loader,
        int limit = 8,
        CancellationToken cancellationToken = default)
    {
        if (!IsSupportedLoader(loader))
            throw new ArgumentException("仅 Fabric、Quilt、Forge 与 NeoForge 实例支持 Modrinth。", nameof(loader));
        if (!InstallRequestValidator.IsSafeVersionId(minecraftVersion))
            throw new ArgumentException("Minecraft 版本 ID 无效。", nameof(minecraftVersion));

        var normalizedQuery = (query ?? string.Empty).Trim();
        if (normalizedQuery.Length > MaxQueryLength)
            normalizedQuery = normalizedQuery[..MaxQueryLength];
        var effectiveLimit = Math.Clamp(limit, 1, MaxSearchLimit);
        var url = BuildSearchUrl(normalizedQuery, minecraftVersion, loader, effectiveLimit);
        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);

        string json;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(SearchTimeoutSeconds));
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"搜索 Modrinth 失败（HTTP {(int)response.StatusCode}）。请稍后重试。");
            }

            json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("搜索 Modrinth 超时，请检查网络后重试。");
        }
        catch (HttpRequestException exception)
        {
            throw new InvalidOperationException(
                "搜索 Modrinth 失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("hits", out var hits) ||
                hits.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidOperationException("Modrinth 返回了无法识别的搜索结果。");
            }

            var results = new List<ModProjectSummary>();
            foreach (var hit in hits.EnumerateArray())
            {
                if (hit.ValueKind != JsonValueKind.Object)
                    continue;

                var projectId = GetString(hit, "project_id");
                if (string.IsNullOrWhiteSpace(projectId) || !ProjectIdRegex.IsMatch(projectId))
                    continue;

                var slug = GetString(hit, "slug") ?? string.Empty;
                var title = GetString(hit, "title");
                if (string.IsNullOrWhiteSpace(title))
                    title = slug.Length > 0 ? slug : projectId;
                var description = GetString(hit, "description") ?? string.Empty;
                if (description.Length > MaxDescriptionLength)
                    description = description[..MaxDescriptionLength].TrimEnd() + "…";
                var author = GetString(hit, "author") ?? string.Empty;
                long downloads = 0;
                if (hit.TryGetProperty("downloads", out var downloadsElement) &&
                    downloadsElement.ValueKind == JsonValueKind.Number)
                {
                    downloadsElement.TryGetInt64(out downloads);
                }

                results.Add(new ModProjectSummary
                {
                    ProjectId = projectId,
                    Slug = slug,
                    Title = title,
                    Description = description,
                    Author = author,
                    Downloads = downloads
                });

                if (results.Count >= effectiveLimit)
                    break;
            }

            return results;
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Modrinth 返回了无法解析的数据。");
        }
    }

    public async Task<ModInstallResult> InstallLatestAsync(
        ModInstallRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!IsSupportedLoader(request.Loader))
            return ModInstallResult.Failure("仅 Fabric、Quilt、Forge 与 NeoForge 实例支持从 Modrinth 安装 mod。");
        if (!InstallRequestValidator.IsSafeVersionId(request.MinecraftVersion))
            return ModInstallResult.Failure("Minecraft 版本 ID 无效，无法筛选 mod 版本。");

        var projectId = (request.ProjectId ?? string.Empty).Trim();
        if (!ProjectIdRegex.IsMatch(projectId))
            return ModInstallResult.Failure("Modrinth 项目 ID 无效。");
        if (!TryResolveInstance(request.GameDirectory, request.VersionId, out var versionDirectory, out var modsDirectory, out var pathError))
            return ModInstallResult.Failure(pathError);

        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
        var versionsUrl = BuildVersionsUrl(projectId, request.MinecraftVersion, request.Loader);
        string json;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(VersionsTimeoutSeconds));
            using var httpRequest = new HttpRequestMessage(HttpMethod.Get, versionsUrl);
            httpRequest.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            httpRequest.Headers.TryAddWithoutValidation("Accept", "application/json");
            using var response = await client
                .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return ModInstallResult.Failure("Modrinth 上不存在该项目，或项目已被移除。");
            if (!response.IsSuccessStatusCode)
            {
                return ModInstallResult.Failure(
                    $"获取 Modrinth 版本列表失败（HTTP {(int)response.StatusCode}）。请稍后重试。");
            }

            json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ModInstallResult.Failure("获取 Modrinth 版本列表超时，请检查网络后重试。");
        }
        catch (HttpRequestException exception)
        {
            return ModInstallResult.Failure(
                "获取 Modrinth 版本列表失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        ModVersionFile? selected;
        try
        {
            selected = SelectCandidate(json, request.Loader, request.MinecraftVersion);
        }
        catch (JsonException)
        {
            return ModInstallResult.Failure("Modrinth 返回了无法解析的版本列表。");
        }

        if (selected is null)
        {
            return ModInstallResult.Failure(
                $"没有找到与 {LoaderLabel(request.Loader)} · Minecraft {request.MinecraftVersion} 兼容的 mod 版本。");
        }

        var targetPath = SafePath.ResolveUnder(modsDirectory, selected.FileName);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (targetPath is null ||
            !string.Equals(Path.GetDirectoryName(targetPath), Path.TrimEndingDirectorySeparator(modsDirectory), comparison))
        {
            return ModInstallResult.Failure("mod 文件名无效，已取消安装。");
        }

        try
        {
            Directory.CreateDirectory(modsDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ModInstallResult.Failure(
                "创建 mods 目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        if (File.Exists(targetPath))
        {
            try
            {
                string existingSha1;
                await using (var existing = File.OpenRead(targetPath))
                    existingSha1 = Convert.ToHexString(await SHA1.HashDataAsync(existing, cancellationToken).ConfigureAwait(false));

                if (existingSha1.Equals(selected.Sha1, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogInformation("mod 已存在且校验一致，跳过下载：{FileName}", selected.FileName);
                    return ModInstallResult.Success(
                        selected.FileName,
                        selected.VersionNumber,
                        selected.VersionType,
                        0,
                        alreadyInstalled: true);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return ModInstallResult.Failure(
                    "检查已有 mod 文件失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            }

            return ModInstallResult.Failure(
                $"mods 目录已存在同名文件 {selected.FileName}，为避免覆盖已取消安装。请先手动处理该文件。");
        }

        var tempPath = Path.Combine(modsDirectory, $".{selected.FileName}.{Guid.NewGuid():N}.part");
        try
        {
            using var downloadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            downloadCts.CancelAfter(TimeSpan.FromSeconds(DownloadTimeoutSeconds));
            using var httpRequest = new HttpRequestMessage(HttpMethod.Get, selected.Url);
            httpRequest.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            using var response = await client
                .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, downloadCts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return ModInstallResult.Failure(
                    $"下载 mod 失败（HTTP {(int)response.StatusCode}）。请稍后重试。");
            }

            await using (var source = await response.Content.ReadAsStreamAsync(downloadCts.Token).ConfigureAwait(false))
            await using (var destination = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await source.CopyToAsync(destination, downloadCts.Token).ConfigureAwait(false);
            }

            var info = new FileInfo(tempPath);
            if (info.Length != selected.SizeBytes)
            {
                _logger.LogWarning(
                    "下载的 mod 大小不符：{FileName}，期望 {Expected}，实际 {Actual}",
                    selected.FileName,
                    selected.SizeBytes,
                    info.Length);
                return ModInstallResult.Failure("下载的 mod 文件大小与 Modrinth 记录不一致，已取消安装。");
            }

            string actualSha1;
            await using (var stream = File.OpenRead(tempPath))
                actualSha1 = Convert.ToHexString(await SHA1.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
            if (!actualSha1.Equals(selected.Sha1, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning(
                    "下载的 mod SHA1 不符：{FileName}，期望 {Expected}，实际 {Actual}",
                    selected.FileName,
                    selected.Sha1,
                    actualSha1);
                return ModInstallResult.Failure("下载的 mod 文件 SHA1 校验失败，已取消安装并删除临时文件。");
            }

            File.Move(tempPath, targetPath, overwrite: false);
            _logger.LogInformation(
                "已从 Modrinth 安装 mod：{FileName}（{Version}，{Bytes} 字节）",
                selected.FileName,
                selected.VersionNumber,
                selected.SizeBytes);
            return ModInstallResult.Success(
                selected.FileName,
                selected.VersionNumber,
                selected.VersionType,
                selected.SizeBytes);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ModInstallResult.Failure("下载 mod 超时，请检查网络后重试。");
        }
        catch (HttpRequestException exception)
        {
            return ModInstallResult.Failure(
                "下载 mod 失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }
        catch (IOException exception)
        {
            return ModInstallResult.Failure(
                "写入 mods 目录或下载失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }
        catch (UnauthorizedAccessException exception)
        {
            return ModInstallResult.Failure(
                "没有权限写入 mods 目录：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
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
                // 临时文件清理失败不影响已返回的结果。
            }
        }
    }

    /// <summary>从版本列表中选出首个兼容版本：优先 version_type=release，否则取接口顺序中的首个兼容版本。</summary>
    private static ModVersionFile? SelectCandidate(string json, GameLoaderKind loader, string minecraftVersion)
    {
        var loaderKey = MapLoader(loader);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new JsonException("Modrinth 版本列表不是数组。");

        ModVersionFile? firstCompatible = null;
        foreach (var version in document.RootElement.EnumerateArray())
        {
            if (version.ValueKind != JsonValueKind.Object)
                continue;
            if (!ArrayContainsString(version, "loaders", loaderKey))
                continue;
            if (!ArrayContainsString(version, "game_versions", minecraftVersion))
                continue;

            var file = SelectFile(version);
            if (file is null)
                continue;

            var candidate = file with
            {
                VersionNumber = GetString(version, "version_number") ?? string.Empty,
                VersionType = GetString(version, "version_type") ?? string.Empty
            };
            firstCompatible ??= candidate;
            if (string.Equals(candidate.VersionType, "release", StringComparison.OrdinalIgnoreCase))
                return candidate;
        }

        return firstCompatible;
    }

    /// <summary>取版本的主文件（primary=true 优先，否则首个文件）；要求 https、安全 .jar 文件名、SHA1 与大小合法。</summary>
    private static ModVersionFile? SelectFile(JsonElement version)
    {
        if (!version.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array)
            return null;

        JsonElement? primary = null;
        JsonElement? first = null;
        foreach (var file in files.EnumerateArray())
        {
            if (file.ValueKind != JsonValueKind.Object)
                continue;
            first ??= file;
            if (file.TryGetProperty("primary", out var primaryElement) &&
                primaryElement.ValueKind == JsonValueKind.True)
            {
                primary = file;
                break;
            }
        }

        var chosen = primary ?? first;
        if (chosen is null)
            return null;

        var fileElement = chosen.Value;
        var url = GetString(fileElement, "url");
        var fileName = GetString(fileElement, "filename");
        if (url is null || fileName is null || !IsSafeModFileName(fileName))
            return null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return null;
        if (!fileElement.TryGetProperty("hashes", out var hashes) || hashes.ValueKind != JsonValueKind.Object)
            return null;
        var sha1 = GetString(hashes, "sha1");
        if (sha1 is null || !Sha1Regex.IsMatch(sha1))
            return null;
        if (!fileElement.TryGetProperty("size", out var sizeElement) ||
            sizeElement.ValueKind != JsonValueKind.Number ||
            !sizeElement.TryGetInt64(out var size) ||
            size <= 0 ||
            size > MaxModFileBytes)
        {
            return null;
        }

        return new ModVersionFile(uri.AbsoluteUri, fileName, sha1.ToLowerInvariant(), size, string.Empty, string.Empty);
    }

    internal static bool IsSafeModFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 180)
            return false;
        if (!fileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
            return false;
        if (fileName.Trim().Length != fileName.Length)
            return false;
        if (fileName.IndexOfAny(InvalidFileNameChars) >= 0 || fileName.Any(char.IsControl))
            return false;
        return string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal);
    }

    private static bool TryResolveInstance(
        string gameDirectory,
        string versionId,
        out string versionDirectory,
        out string modsDirectory,
        out string error)
    {
        versionDirectory = string.Empty;
        modsDirectory = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(gameDirectory) || !Path.IsPathFullyQualified(gameDirectory))
        {
            error = "游戏目录必须是绝对路径，无法安装 mod。";
            return false;
        }

        if (!InstallRequestValidator.IsSafeVersionId(versionId))
        {
            error = "版本 ID 无效，无法安装 mod。";
            return false;
        }

        try
        {
            var root = ProjBobcatGameLauncher.NormalizeDirectory(gameDirectory);
            var versionsRoot = Path.Combine(root, "versions");
            var target = SafePath.ResolveUnder(versionsRoot, versionId);
            if (target is null || !Directory.Exists(target))
            {
                error = "未找到该版本的目录，无法安装 mod。";
                return false;
            }

            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!string.Equals(
                    Path.GetDirectoryName(target),
                    Path.TrimEndingDirectorySeparator(versionsRoot),
                    comparison))
            {
                error = "版本目录不在 versions/ 下，已拒绝安装 mod。";
                return false;
            }

            if (IsReparsePoint(target))
            {
                error = "版本目录是链接（junction/符号链接），为避免写入外部目录，已取消安装 mod。";
                return false;
            }

            var mods = Path.Combine(target, "mods");
            if (Directory.Exists(mods) && IsReparsePoint(mods))
            {
                error = "mods 目录是链接（junction/符号链接），为避免写入外部目录，已取消安装 mod。";
                return false;
            }

            versionDirectory = target;
            modsDirectory = mods;
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            error = "版本目录无效，无法安装 mod。";
            return false;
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

    private static string LoaderLabel(GameLoaderKind loader) => loader switch
    {
        GameLoaderKind.Fabric => "Fabric",
        GameLoaderKind.Quilt => "Quilt",
        GameLoaderKind.Forge => "Forge",
        GameLoaderKind.NeoForge => "NeoForge",
        _ => loader.ToString()
    };

    private static bool ArrayContainsString(JsonElement element, string propertyName, string expected)
    {
        if (!element.TryGetProperty(propertyName, out var array) || array.ValueKind != JsonValueKind.Array)
            return false;

        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String &&
                string.Equals(item.GetString(), expected, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private sealed record ModVersionFile(
        string Url,
        string FileName,
        string Sha1,
        long SizeBytes,
        string VersionNumber,
        string VersionType);
}
