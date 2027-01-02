using System.Net;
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
/// 通过 Modrinth v2 API 搜索、安装与更新 mod：搜索按当前实例的 Minecraft 版本与加载器筛选；
/// 安装时取最新兼容版本（优先 release）并递归安装必需依赖，下载主文件并校验 SHA1 与大小后写入 versions/&lt;id&gt;/mods；
/// 更新时按已安装 jar 的 SHA1 识别 Modrinth 项目并用新版本安全替换旧文件。
/// 只写目标实例的 mods 目录，不跟随链接；安装不覆盖同名文件。
/// </summary>
public sealed class ModrinthService : IModCatalogService
{
    public const string ApiRoot = "https://api.modrinth.com/v2";
    public const string UserAgent = "FoxesLauncher/0.1.0 (+https://github.com/FoxesLauncher/FoxesLauncher-Desktop)";

    private const int SearchTimeoutSeconds = 30;
    private const int VersionsTimeoutSeconds = 30;
    private const int ProjectInfoTimeoutSeconds = 30;
    private const int DownloadTimeoutSeconds = 180;
    private const int MaxDependencies = 16;
    private const int MaxDependencyDepth = 8;
    private const int MaxUpdateHashBatch = 64;
    private const int MaxSearchLimit = 20;
    private const int MaxVersionListLimit = 20;
    private const int MaxDescriptionLength = 240;
    private const int MaxQueryLength = 64;
    private const long MaxModFileBytes = 256L * 1024 * 1024;

    private static readonly Regex ProjectIdRegex = new("^[A-Za-z0-9_-]{1,64}$", RegexOptions.Compiled);
    private static readonly Regex VersionIdRegex = new("^[A-Za-z0-9_-]{1,64}$", RegexOptions.Compiled);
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
        if (!TryResolveInstance(request.GameDirectory, request.VersionId, out _, out var modsDirectory, out var pathError))
            return ModInstallResult.Failure(pathError);

        var rootTitle = string.IsNullOrWhiteSpace(request.ProjectTitle) ? projectId : request.ProjectTitle.Trim();
        var rootSelection = await FetchLatestCompatibleAsync(
            projectId,
            rootTitle,
            request.MinecraftVersion,
            request.Loader,
            cancellationToken).ConfigureAwait(false);
        if (rootSelection.Version is null)
            return ModInstallResult.Failure(rootSelection.ErrorMessage ?? "没有找到兼容的 mod 版本。");

        return await InstallResolvedAsync(rootSelection.Version, request, modsDirectory, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>安装已选定的根版本：先检查根目标与同名冲突，再解析并安装必需依赖（传递依赖在前），最后安装根 mod。</summary>
    private async Task<ModInstallResult> InstallResolvedAsync(
        ModVersionFile root,
        ModInstallRequest request,
        string modsDirectory,
        CancellationToken cancellationToken)
    {
        var rootTargetPath = ResolveTargetPath(modsDirectory, root.FileName);
        if (rootTargetPath is null)
            return ModInstallResult.Failure("mod 文件名无效，已取消安装。");

        try
        {
            Directory.CreateDirectory(modsDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ModInstallResult.Failure(
                "创建 mods 目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        // 先检查根 mod 的目标文件，再解析/安装依赖：根 mod 同名冲突时不提前改动 mods 目录。
        var rootTarget = await InspectTargetAsync(rootTargetPath, root.Sha1, cancellationToken).ConfigureAwait(false);
        if (rootTarget.ErrorMessage is not null)
            return ModInstallResult.Failure(rootTarget.ErrorMessage);
        if (rootTarget.ExistsWithDifferentContent)
        {
            return ModInstallResult.Failure(
                $"mods 目录已存在同名文件 {root.FileName}，为避免覆盖已取消安装。请先手动处理该文件。");
        }

        var dependencyPlan = await ResolveDependencyPlanAsync(root, request, cancellationToken).ConfigureAwait(false);
        if (dependencyPlan.ErrorMessage is not null)
            return ModInstallResult.Failure(dependencyPlan.ErrorMessage);

        // 依赖按“传递依赖在前、直接依赖在后”的顺序安装；根 mod 最后安装。
        var dependencyResults = new List<ModDependencyInstallResult>();
        foreach (var dependency in dependencyPlan.Dependencies)
        {
            var dependencyTarget = ResolveTargetPath(modsDirectory, dependency.FileName);
            if (dependencyTarget is null)
            {
                dependencyResults.Add(ModDependencyInstallResult.Failure(
                    dependency.ProjectId,
                    dependency.Title,
                    dependency.FileName,
                    dependency.VersionNumber,
                    "mod 文件名无效，已取消安装。"));
                return ModInstallResult.Failure(
                    $"安装必需依赖 {dependency.Title} 失败：mod 文件名无效，已取消安装。",
                    dependencyResults);
            }

            var install = await InstallFileAsync(dependency, modsDirectory, dependencyTarget, cancellationToken).ConfigureAwait(false);
            if (!install.Succeeded)
            {
                var error = install.ErrorMessage ?? "安装失败。";
                dependencyResults.Add(ModDependencyInstallResult.Failure(
                    dependency.ProjectId,
                    dependency.Title,
                    dependency.FileName,
                    dependency.VersionNumber,
                    error));
                return ModInstallResult.Failure($"安装必需依赖 {dependency.Title} 失败：{error}", dependencyResults);
            }

            dependencyResults.Add(ModDependencyInstallResult.Success(
                dependency.ProjectId,
                dependency.Title,
                dependency.FileName,
                dependency.VersionNumber,
                install.AlreadyInstalled));
        }

        if (rootTarget.ExistsWithSameContent)
        {
            _logger.LogInformation("mod 已存在且校验一致，跳过下载：{FileName}", root.FileName);
            return ModInstallResult.Success(
                root.FileName,
                root.VersionNumber,
                root.VersionType,
                0,
                alreadyInstalled: true,
                dependencies: dependencyResults);
        }

        var rootInstall = await InstallFileAsync(root, modsDirectory, rootTargetPath, cancellationToken).ConfigureAwait(false);
        if (!rootInstall.Succeeded)
            return ModInstallResult.Failure(rootInstall.ErrorMessage ?? "安装 mod 失败。", dependencyResults);

        _logger.LogInformation(
            "已从 Modrinth 安装 mod：{FileName}（{Version}，{Bytes} 字节）",
            root.FileName,
            root.VersionNumber,
            rootInstall.BytesDownloaded);
        return ModInstallResult.Success(
            root.FileName,
            root.VersionNumber,
            root.VersionType,
            rootInstall.BytesDownloaded,
            alreadyInstalled: rootInstall.AlreadyInstalled,
            dependencies: dependencyResults);

    }

    public async Task<IReadOnlyList<ModVersionSummary>> GetVersionsAsync(
        string projectId,
        string minecraftVersion,
        GameLoaderKind loader,
        int limit = 10,
        CancellationToken cancellationToken = default)
    {
        if (!IsSupportedLoader(loader))
            throw new ArgumentException("仅 Fabric、Quilt、Forge 与 NeoForge 实例支持 Modrinth。", nameof(loader));
        if (!InstallRequestValidator.IsSafeVersionId(minecraftVersion))
            throw new ArgumentException("Minecraft 版本 ID 无效。", nameof(minecraftVersion));

        var normalizedProjectId = (projectId ?? string.Empty).Trim();
        if (!ProjectIdRegex.IsMatch(normalizedProjectId))
            throw new ArgumentException("Modrinth 项目 ID 无效。", nameof(projectId));

        var effectiveLimit = Math.Clamp(limit, 1, MaxVersionListLimit);
        var url = BuildVersionsUrl(normalizedProjectId, minecraftVersion, loader);
        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);

        string json;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(VersionsTimeoutSeconds));
            using var httpRequest = new HttpRequestMessage(HttpMethod.Get, url);
            httpRequest.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            httpRequest.Headers.TryAddWithoutValidation("Accept", "application/json");
            using var response = await client
                .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new InvalidOperationException("Modrinth 上不存在该项目，或项目已被移除。");
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"获取 Modrinth 版本列表失败（HTTP {(int)response.StatusCode}）。请稍后重试。");
            }

            json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("获取 Modrinth 版本列表超时，请检查网络后重试。");
        }
        catch (HttpRequestException exception)
        {
            throw new InvalidOperationException(
                "获取 Modrinth 版本列表失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("Modrinth 返回了无法解析的版本列表。");

            var results = new List<ModVersionSummary>();
            foreach (var version in document.RootElement.EnumerateArray())
            {
                var selected = SelectVersion(version, loader, minecraftVersion, normalizedProjectId, string.Empty);
                if (selected is null)
                    continue;
                if (string.IsNullOrWhiteSpace(selected.VersionId) || !VersionIdRegex.IsMatch(selected.VersionId))
                    continue;
                if (!selected.ProjectId.Equals(normalizedProjectId, StringComparison.OrdinalIgnoreCase))
                    continue;

                DateTimeOffset? publishedAt = null;
                var publishedRaw = GetString(version, "date_published");
                if (!string.IsNullOrWhiteSpace(publishedRaw) && DateTimeOffset.TryParse(publishedRaw, out var parsed))
                    publishedAt = parsed;

                results.Add(new ModVersionSummary
                {
                    VersionId = selected.VersionId,
                    VersionNumber = selected.VersionNumber,
                    VersionType = selected.VersionType,
                    FileName = selected.FileName,
                    FileSha1 = selected.Sha1,
                    FileSizeBytes = selected.SizeBytes,
                    PublishedAt = publishedAt
                });

                if (results.Count >= effectiveLimit)
                    break;
            }

            return results;
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Modrinth 返回了无法解析的版本列表。");
        }
    }

    public async Task<ModInstallResult> InstallSpecificVersionAsync(
        ModVersionInstallRequest request,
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
        var modVersionId = (request.ModVersionId ?? string.Empty).Trim();
        if (!VersionIdRegex.IsMatch(modVersionId))
            return ModInstallResult.Failure("Modrinth 版本 ID 无效。");
        if (!TryResolveInstance(request.GameDirectory, request.VersionId, out _, out var modsDirectory, out var pathError))
            return ModInstallResult.Failure(pathError);

        var rootTitle = string.IsNullOrWhiteSpace(request.ProjectTitle) ? projectId : request.ProjectTitle.Trim();
        var rootSelection = await FetchVersionByIdAsync(
            projectId,
            modVersionId,
            request.MinecraftVersion,
            request.Loader,
            rootTitle,
            selected: true,
            cancellationToken).ConfigureAwait(false);
        if (rootSelection.Version is null)
            return ModInstallResult.Failure(rootSelection.ErrorMessage ?? "没有找到所选的 mod 版本。");

        var baseRequest = new ModInstallRequest
        {
            GameDirectory = request.GameDirectory,
            VersionId = request.VersionId,
            MinecraftVersion = request.MinecraftVersion,
            Loader = request.Loader,
            ProjectId = projectId,
            ProjectTitle = rootTitle
        };
        return await InstallResolvedAsync(rootSelection.Version, baseRequest, modsDirectory, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ModUpdateCheckResult> CheckUpdatesAsync(
        ModUpdateCheckRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsSupportedLoader(request.Loader))
            return ModUpdateCheckResult.Failure("仅 Fabric、Quilt、Forge 与 NeoForge 实例支持检查 Modrinth 更新。");
        if (!InstallRequestValidator.IsSafeVersionId(request.MinecraftVersion))
            return ModUpdateCheckResult.Failure("Minecraft 版本 ID 无效，无法检查 mod 更新。");
        if (!TryResolveInstance(request.GameDirectory, request.VersionId, out _, out var modsDirectory, out var pathError))
            return ModUpdateCheckResult.Failure(pathError);

        List<string> jarFiles;
        try
        {
            jarFiles = Directory.Exists(modsDirectory)
                ? Directory.EnumerateFiles(modsDirectory, "*", SearchOption.TopDirectoryOnly)
                    .Where(path => path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                    .ToList()
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ModUpdateCheckResult.Failure(
                "扫描 mods 目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        var scannedCount = jarFiles.Count;
        var hashToFile = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in jarFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var hash = await ComputeSha1Async(path, cancellationToken).ConfigureAwait(false);
                if (!hashToFile.ContainsKey(hash))
                    hashToFile[hash] = Path.GetFileName(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(
                    "计算已安装 mod 的 SHA1 失败：{FileName}：{ExceptionType}",
                    Path.GetFileName(path),
                    exception.GetType().Name);
            }
        }

        if (hashToFile.Count == 0)
            return ModUpdateCheckResult.Success(scannedCount, 0, []);

        var candidates = new List<UpdateCandidate>();
        var identifiedHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hashes = hashToFile.Keys.ToList();
        for (var offset = 0; offset < hashes.Count; offset += MaxUpdateHashBatch)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batch = hashes.Skip(offset).Take(MaxUpdateHashBatch).ToList();
            var outcome = await QueryUpdatesAsync(batch, request, cancellationToken).ConfigureAwait(false);
            if (outcome.ErrorMessage is not null)
                return ModUpdateCheckResult.Failure(outcome.ErrorMessage, scannedCount, identifiedHashes.Count);

            foreach (var identified in outcome.IdentifiedHashes)
                identifiedHashes.Add(identified);
            candidates.AddRange(outcome.Candidates);
        }

        var updates = new List<ModUpdateInfo>();
        var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in candidates
                     .OrderBy(candidate => candidate.Latest.ProjectId, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(candidate => hashToFile[candidate.CurrentHash], StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!hashToFile.ContainsKey(candidate.CurrentHash))
                continue;
            // /version_files/update 对已是最新的 hash 也会原样返回当前版本；只有主文件 SHA1 不同才算有更新。
            if (candidate.Latest.Sha1.Equals(candidate.CurrentHash, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!titles.TryGetValue(candidate.Latest.ProjectId, out var title))
            {
                title = await TryGetProjectTitleAsync(candidate.Latest.ProjectId, cancellationToken).ConfigureAwait(false)
                        ?? candidate.Latest.ProjectId;
                titles[candidate.Latest.ProjectId] = title;
            }

            updates.Add(new ModUpdateInfo
            {
                ProjectId = candidate.Latest.ProjectId,
                ProjectTitle = title,
                CurrentFileName = hashToFile[candidate.CurrentHash],
                CurrentSha1 = candidate.CurrentHash.ToLowerInvariant(),
                LatestVersionNumber = candidate.Latest.VersionNumber,
                LatestVersionType = candidate.Latest.VersionType,
                LatestFileName = candidate.Latest.FileName,
                LatestFileSha1 = candidate.Latest.Sha1
            });
        }

        _logger.LogInformation(
            "Modrinth 更新检查完成：扫描 {Scanned} 个已启用 jar，识别 {Identified} 个 Modrinth mod，发现 {Updates} 个更新",
            scannedCount,
            identifiedHashes.Count,
            updates.Count);
        return ModUpdateCheckResult.Success(scannedCount, identifiedHashes.Count, updates);
    }

    public async Task<ModDuplicateCheckResult> CheckDuplicatesAsync(
        ModDuplicateCheckRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryResolveInstance(request.GameDirectory, request.VersionId, out _, out var modsDirectory, out var pathError))
            return ModDuplicateCheckResult.Failure(pathError);

        List<string> jarFiles;
        try
        {
            jarFiles = ListEnabledJarFiles(modsDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ModDuplicateCheckResult.Failure(
                "扫描 mods 目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        var scannedCount = jarFiles.Count;
        // 同一 SHA1 可能对应多个文件名（内容完全相同的 jar），按哈希收集全部文件名，避免漏掉重复。
        var hashToFiles = await HashJarFilesAsync(jarFiles, cancellationToken).ConfigureAwait(false);

        if (hashToFiles.Count == 0)
        {
            _logger.LogInformation(
                "Modrinth 重复 mod 检查完成：扫描 {Scanned} 个已启用 jar，识别 0 个 Modrinth mod，未发现重复",
                scannedCount);
            return ModDuplicateCheckResult.Success(scannedCount, 0, []);
        }

        var identifiedHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entriesByProject = new Dictionary<string, List<DuplicateEntry>>(StringComparer.OrdinalIgnoreCase);
        var hashes = hashToFiles.Keys.ToList();
        for (var offset = 0; offset < hashes.Count; offset += MaxUpdateHashBatch)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batch = hashes.Skip(offset).Take(MaxUpdateHashBatch).ToList();
            var outcome = await QueryVersionFilesAsync(batch, "重复 mod ", cancellationToken).ConfigureAwait(false);
            if (outcome.ErrorMessage is not null)
                return ModDuplicateCheckResult.Failure(outcome.ErrorMessage, scannedCount, identifiedHashes.Count);

            foreach (var identified in outcome.IdentifiedHashes)
                identifiedHashes.Add(identified);
            foreach (var version in outcome.Versions)
            {
                if (!hashToFiles.TryGetValue(version.Hash, out var fileNames))
                    continue;
                if (!entriesByProject.TryGetValue(version.ProjectId, out var entries))
                {
                    entries = [];
                    entriesByProject[version.ProjectId] = entries;
                }

                entries.Add(new DuplicateEntry(version, fileNames));
            }
        }

        var groups = new List<ModDuplicateGroup>();
        foreach (var (projectId, entries) in entriesByProject)
        {
            if (entries.Sum(entry => entry.FileNames.Count) < 2)
                continue;
            cancellationToken.ThrowIfCancellationRequested();
            var title = await TryGetProjectTitleAsync(projectId, cancellationToken).ConfigureAwait(false) ?? projectId;
            var files = entries
                .OrderBy(entry => entry.Version.PublishedAt is null)
                .ThenByDescending(entry => entry.Version.PublishedAt)
                .ThenByDescending(entry => entry.Version.VersionNumber, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.FileNames[0], StringComparer.OrdinalIgnoreCase)
                .SelectMany(entry => entry.FileNames
                    .OrderBy(fileName => fileName, StringComparer.OrdinalIgnoreCase)
                    .Select(fileName => new ModDuplicateFile
                    {
                        FileName = fileName,
                        VersionNumber = entry.Version.VersionNumber,
                        VersionId = entry.Version.VersionId,
                        VersionType = entry.Version.VersionType,
                        PublishedAt = entry.Version.PublishedAt
                    }))
                .ToList();
            groups.Add(new ModDuplicateGroup
            {
                ProjectId = projectId,
                ProjectTitle = title,
                Files = files
            });
        }

        var orderedGroups = groups
            .OrderBy(group => group.ProjectTitle, StringComparer.OrdinalIgnoreCase)
            .ThenBy(group => group.ProjectId, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _logger.LogInformation(
            "Modrinth 重复 mod 检查完成：扫描 {Scanned} 个已启用 jar，识别 {Identified} 个 Modrinth mod，发现 {Groups} 组重复",
            scannedCount,
            identifiedHashes.Count,
            orderedGroups.Count);
        return ModDuplicateCheckResult.Success(scannedCount, identifiedHashes.Count, orderedGroups);
    }

    public async Task<ModDependencyCheckResult> CheckDependenciesAsync(
        ModDependencyCheckRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsSupportedLoader(request.Loader))
            return ModDependencyCheckResult.Failure("仅 Fabric、Quilt、Forge 与 NeoForge 实例支持检查 Modrinth mod 依赖。");
        if (!InstallRequestValidator.IsSafeVersionId(request.MinecraftVersion))
            return ModDependencyCheckResult.Failure("Minecraft 版本 ID 无效，无法检查 mod 依赖。");
        if (!TryResolveInstance(request.GameDirectory, request.VersionId, out _, out var modsDirectory, out var pathError))
            return ModDependencyCheckResult.Failure(pathError);

        List<string> jarFiles;
        try
        {
            jarFiles = ListEnabledJarFiles(modsDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ModDependencyCheckResult.Failure(
                "扫描 mods 目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        var scannedCount = jarFiles.Count;
        var hashToFiles = await HashJarFilesAsync(jarFiles, cancellationToken).ConfigureAwait(false);
        if (hashToFiles.Count == 0)
        {
            _logger.LogInformation(
                "Modrinth 依赖检查完成：扫描 {Scanned} 个已启用 jar，识别 0 个 Modrinth mod，未发现缺失的必需依赖",
                scannedCount);
            return ModDependencyCheckResult.Success(scannedCount, 0, []);
        }

        var identifiedHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var installedVersions = new List<IdentifiedVersion>();
        var hashes = hashToFiles.Keys.ToList();
        for (var offset = 0; offset < hashes.Count; offset += MaxUpdateHashBatch)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batch = hashes.Skip(offset).Take(MaxUpdateHashBatch).ToList();
            var outcome = await QueryVersionFilesAsync(batch, "依赖", cancellationToken).ConfigureAwait(false);
            if (outcome.ErrorMessage is not null)
                return ModDependencyCheckResult.Failure(outcome.ErrorMessage, scannedCount, identifiedHashes.Count);

            foreach (var identified in outcome.IdentifiedHashes)
                identifiedHashes.Add(identified);
            foreach (var version in outcome.Versions)
            {
                if (hashToFiles.ContainsKey(version.Hash))
                    installedVersions.Add(version);
            }
        }

        var installedProjects = new HashSet<string>(
            installedVersions.Select(version => version.ProjectId),
            StringComparer.OrdinalIgnoreCase);
        var missingByProject = new Dictionary<string, MissingDependencyBuilder>(StringComparer.OrdinalIgnoreCase);
        foreach (var version in installedVersions)
        {
            foreach (var dependency in version.Dependencies)
            {
                if (!string.Equals(dependency.Type, "required", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.Equals(dependency.ProjectId, version.ProjectId, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (installedProjects.Contains(dependency.ProjectId))
                    continue;

                if (!missingByProject.TryGetValue(dependency.ProjectId, out var builder))
                {
                    builder = new MissingDependencyBuilder();
                    missingByProject[dependency.ProjectId] = builder;
                }

                foreach (var fileName in hashToFiles[version.Hash])
                    builder.RequiredByFiles.Add(fileName);
                if (!string.IsNullOrWhiteSpace(dependency.VersionId))
                    builder.PinnedVersionIds.Add(dependency.VersionId);
            }
        }

        var missingDependencies = new List<ModMissingDependency>();
        foreach (var (projectId, builder) in missingByProject)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var title = await TryGetProjectTitleAsync(projectId, cancellationToken).ConfigureAwait(false) ?? projectId;
            missingDependencies.Add(new ModMissingDependency
            {
                ProjectId = projectId,
                ProjectTitle = title,
                PinnedVersionId = builder.PinnedVersionIds.Count == 1 ? builder.PinnedVersionIds.First() : null,
                RequiredByFiles = builder.RequiredByFiles
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(fileName => fileName, StringComparer.OrdinalIgnoreCase)
                    .ToList()
            });
        }

        var ordered = missingDependencies
            .OrderBy(dependency => dependency.ProjectTitle, StringComparer.OrdinalIgnoreCase)
            .ThenBy(dependency => dependency.ProjectId, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _logger.LogInformation(
            "Modrinth 依赖检查完成：扫描 {Scanned} 个已启用 jar，识别 {Identified} 个 Modrinth mod，发现 {Missing} 个缺失的必需依赖",
            scannedCount,
            identifiedHashes.Count,
            ordered.Count);
        return ModDependencyCheckResult.Success(scannedCount, identifiedHashes.Count, ordered);
    }

    public async Task<ModInstallResult> InstallMissingDependencyAsync(
        ModMissingDependencyInstallRequest request,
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
        var pinnedVersionId = (request.PinnedVersionId ?? string.Empty).Trim();
        if (pinnedVersionId.Length > 0 && !VersionIdRegex.IsMatch(pinnedVersionId))
            return ModInstallResult.Failure("Modrinth 依赖版本 ID 无效。");
        if (!TryResolveInstance(request.GameDirectory, request.VersionId, out _, out var modsDirectory, out var pathError))
            return ModInstallResult.Failure(pathError);

        var title = string.IsNullOrWhiteSpace(request.ProjectTitle) ? projectId : request.ProjectTitle.Trim();
        var installRequest = new ModInstallRequest
        {
            GameDirectory = request.GameDirectory,
            VersionId = request.VersionId,
            MinecraftVersion = request.MinecraftVersion,
            Loader = request.Loader,
            ProjectId = projectId,
            ProjectTitle = title
        };
        // 复用自动安装依赖时的选择语义：固定版本可用就用它，否则回退到最新兼容版本。
        var selection = await ResolveDependencyVersionAsync(
            new ModDependency(projectId, pinnedVersionId.Length == 0 ? null : pinnedVersionId, "required"),
            title,
            installRequest,
            cancellationToken).ConfigureAwait(false);
        if (selection.Version is null)
            return ModInstallResult.Failure(selection.ErrorMessage ?? "没有找到可安装的依赖版本。");

        return await InstallResolvedAsync(selection.Version, installRequest, modsDirectory, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ModUpdateResult> UpdateInstalledAsync(
        ModUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsSupportedLoader(request.Loader))
            return ModUpdateResult.Failure("仅 Fabric、Quilt、Forge 与 NeoForge 实例支持更新 Modrinth mod。");
        if (!InstallRequestValidator.IsSafeVersionId(request.MinecraftVersion))
            return ModUpdateResult.Failure("Minecraft 版本 ID 无效，无法更新 mod。");

        var projectId = (request.ProjectId ?? string.Empty).Trim();
        if (!ProjectIdRegex.IsMatch(projectId))
            return ModUpdateResult.Failure("Modrinth 项目 ID 无效，无法更新。");
        if (!Sha1Regex.IsMatch(request.CurrentSha1 ?? string.Empty) ||
            !Sha1Regex.IsMatch(request.ExpectedLatestSha1 ?? string.Empty))
        {
            return ModUpdateResult.Failure("mod 校验信息无效，无法更新。");
        }
        if (!IsSafeModFileName(request.CurrentFileName))
            return ModUpdateResult.Failure("当前 mod 文件名无效，无法更新。");
        if (!TryResolveInstance(request.GameDirectory, request.VersionId, out _, out var modsDirectory, out var pathError))
            return ModUpdateResult.Failure(pathError);

        var oldTarget = ResolveTargetPath(modsDirectory, request.CurrentFileName);
        if (oldTarget is null)
            return ModUpdateResult.Failure("当前 mod 文件路径无效，无法更新。");
        if (!File.Exists(oldTarget))
            return ModUpdateResult.Failure($"未找到当前 mod 文件 {request.CurrentFileName}，请重新检查更新。");

        string localSha1;
        try
        {
            localSha1 = await ComputeSha1Async(oldTarget, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ModUpdateResult.Failure(
                "读取当前 mod 文件失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200),
                request.CurrentFileName);
        }
        if (!localSha1.Equals(request.CurrentSha1, StringComparison.OrdinalIgnoreCase))
            return ModUpdateResult.Failure("当前 mod 文件内容已变化，请重新检查更新。", request.CurrentFileName);

        var title = string.IsNullOrWhiteSpace(request.ProjectTitle) ? projectId : request.ProjectTitle.Trim();
        var latestSelection = await FetchLatestCompatibleAsync(
            projectId,
            title,
            request.MinecraftVersion,
            request.Loader,
            cancellationToken).ConfigureAwait(false);
        if (latestSelection.Version is null)
            return ModUpdateResult.Failure(latestSelection.ErrorMessage ?? "没有找到可更新的兼容版本。", request.CurrentFileName);

        var latest = latestSelection.Version;
        if (latest.Sha1.Equals(localSha1, StringComparison.OrdinalIgnoreCase))
            return ModUpdateResult.Failure("当前已是最新版本，无需更新。", request.CurrentFileName, latest.FileName);
        if (!latest.Sha1.Equals(request.ExpectedLatestSha1, StringComparison.OrdinalIgnoreCase))
            return ModUpdateResult.Failure("该 mod 的最新版本已变化，请重新检查更新。", request.CurrentFileName, latest.FileName);

        var newTarget = ResolveTargetPath(modsDirectory, latest.FileName);
        if (newTarget is null)
            return ModUpdateResult.Failure("新版本文件名无效，已取消更新。", request.CurrentFileName, latest.FileName);

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var sameTarget = string.Equals(oldTarget, newTarget, comparison);

        if (!sameTarget && File.Exists(newTarget))
        {
            string existingSha1;
            try
            {
                existingSha1 = await ComputeSha1Async(newTarget, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return ModUpdateResult.Failure(
                    "读取已存在的新版本文件失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200),
                    request.CurrentFileName,
                    latest.FileName);
            }

            if (!existingSha1.Equals(latest.Sha1, StringComparison.OrdinalIgnoreCase))
            {
                return ModUpdateResult.Failure(
                    $"mods 目录已存在同名文件 {latest.FileName}，无法更新；请先手动处理该文件。",
                    request.CurrentFileName,
                    latest.FileName);
            }

            // 新版本文件已经存在（例如同一项目的两个版本并存）：确认旧文件未变化后移除旧文件。
            try
            {
                var stillCurrent = await ComputeSha1Async(oldTarget, cancellationToken).ConfigureAwait(false);
                if (!stillCurrent.Equals(request.CurrentSha1, StringComparison.OrdinalIgnoreCase))
                    return ModUpdateResult.Failure("当前 mod 文件内容已变化，请重新检查更新。", request.CurrentFileName, latest.FileName);
                File.Delete(oldTarget);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return ModUpdateResult.Failure(
                    "删除旧版本文件失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) + "；请检查 mods 目录。",
                    request.CurrentFileName,
                    latest.FileName);
            }

            _logger.LogInformation(
                "已更新 Modrinth mod：{OldFileName} → {NewFileName}（新文件已存在，{Version}）",
                request.CurrentFileName,
                latest.FileName,
                latest.VersionNumber);
            return ModUpdateResult.Success(
                request.CurrentFileName,
                latest.FileName,
                latest.VersionNumber,
                latest.VersionType,
                0,
                newFileAlreadyPresent: true);
        }

        var download = await DownloadToTempAsync(latest, modsDirectory, cancellationToken).ConfigureAwait(false);
        if (download.TempPath is null)
        {
            return ModUpdateResult.Failure(
                download.ErrorMessage ?? "下载更新失败。",
                request.CurrentFileName,
                latest.FileName);
        }

        try
        {
            // 下载期间用户可能改动/删除旧文件；替换或删除前再次确认。
            string currentAgain;
            try
            {
                currentAgain = await ComputeSha1Async(oldTarget, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return ModUpdateResult.Failure(
                    "读取当前 mod 文件失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200),
                    request.CurrentFileName,
                    latest.FileName);
            }
            if (!currentAgain.Equals(request.CurrentSha1, StringComparison.OrdinalIgnoreCase))
                return ModUpdateResult.Failure("当前 mod 文件内容已变化，请重新检查更新。", request.CurrentFileName, latest.FileName);

            if (sameTarget)
            {
                try
                {
                    File.Move(download.TempPath, newTarget, overwrite: true);
                }
                catch (IOException exception)
                {
                    return ModUpdateResult.Failure(
                        "写入 mods 目录或更新失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200),
                        request.CurrentFileName,
                        latest.FileName);
                }
                catch (UnauthorizedAccessException exception)
                {
                    return ModUpdateResult.Failure(
                        "没有权限写入 mods 目录：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200),
                        request.CurrentFileName,
                        latest.FileName);
                }
            }
            else
            {
                try
                {
                    File.Move(download.TempPath, newTarget, overwrite: false);
                }
                catch (IOException exception)
                {
                    return ModUpdateResult.Failure(
                        "写入 mods 目录或更新失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200),
                        request.CurrentFileName,
                        latest.FileName);
                }
                catch (UnauthorizedAccessException exception)
                {
                    return ModUpdateResult.Failure(
                        "没有权限写入 mods 目录：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200),
                        request.CurrentFileName,
                        latest.FileName);
                }

                try
                {
                    File.Delete(oldTarget);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    var rollback = "已回滚新文件";
                    try
                    {
                        File.Delete(newTarget);
                    }
                    catch (Exception rollbackException) when (rollbackException is IOException or UnauthorizedAccessException)
                    {
                        rollback = "回滚新文件也失败，mods 目录中可能同时存在旧文件与新文件，请手动检查";
                    }

                    return ModUpdateResult.Failure(
                        "安装新版本后删除旧文件失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) +
                        "（" + rollback + "）。",
                        request.CurrentFileName,
                        latest.FileName);
                }
            }

            _logger.LogInformation(
                "已更新 Modrinth mod：{OldFileName} → {NewFileName}（{Version}，{Bytes} 字节）",
                request.CurrentFileName,
                latest.FileName,
                latest.VersionNumber,
                latest.SizeBytes);
            return ModUpdateResult.Success(
                request.CurrentFileName,
                latest.FileName,
                latest.VersionNumber,
                latest.VersionType,
                latest.SizeBytes);
        }
        finally
        {
            TryDeleteFile(download.TempPath);
        }
    }

    private async Task<UpdateQueryOutcome> QueryUpdatesAsync(
        IReadOnlyList<string> hashes,
        ModUpdateCheckRequest request,
        CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["hashes"] = hashes,
            ["algorithm"] = "sha1",
            ["loaders"] = new[] { MapLoader(request.Loader) },
            ["game_versions"] = new[] { request.MinecraftVersion }
        });

        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
        string json;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(VersionsTimeoutSeconds));
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{ApiRoot}/version_files/update");
            httpRequest.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            httpRequest.Headers.TryAddWithoutValidation("Accept", "application/json");
            httpRequest.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await client
                .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return UpdateQueryOutcome.Failure(
                    $"检查 Modrinth 更新失败（HTTP {(int)response.StatusCode}）。请稍后重试。");
            }

            json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpdateQueryOutcome.Failure("检查 Modrinth 更新超时，请检查网络后重试。");
        }
        catch (HttpRequestException exception)
        {
            return UpdateQueryOutcome.Failure(
                "检查 Modrinth 更新失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return UpdateQueryOutcome.Failure("Modrinth 返回了无法解析的更新数据。");

            var requested = new HashSet<string>(hashes, StringComparer.OrdinalIgnoreCase);
            var identified = new List<string>();
            var candidates = new List<UpdateCandidate>();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!requested.Contains(property.Name) || property.Value.ValueKind != JsonValueKind.Object)
                    continue;

                identified.Add(property.Name);
                var selected = SelectVersion(property.Value, request.Loader, request.MinecraftVersion, string.Empty, string.Empty);
                if (selected is null || string.IsNullOrWhiteSpace(selected.ProjectId))
                    continue;

                candidates.Add(new UpdateCandidate(property.Name.ToLowerInvariant(), selected));
            }

            return UpdateQueryOutcome.Success(identified, candidates);
        }
        catch (JsonException)
        {
            return UpdateQueryOutcome.Failure("Modrinth 返回了无法解析的更新数据。");
        }
    }

    private async Task<VersionSelection> FetchLatestCompatibleAsync(
        string projectId,
        string title,
        string minecraftVersion,
        GameLoaderKind loader,
        CancellationToken cancellationToken)
    {
        var url = BuildVersionsUrl(projectId, minecraftVersion, loader);
        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
        string json;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(VersionsTimeoutSeconds));
            using var httpRequest = new HttpRequestMessage(HttpMethod.Get, url);
            httpRequest.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            httpRequest.Headers.TryAddWithoutValidation("Accept", "application/json");
            using var response = await client
                .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return VersionSelection.Failure("Modrinth 上不存在该项目，或项目已被移除。");
            if (!response.IsSuccessStatusCode)
            {
                return VersionSelection.Failure(
                    $"获取 Modrinth 版本列表失败（HTTP {(int)response.StatusCode}）。请稍后重试。");
            }

            json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return VersionSelection.Failure("获取 Modrinth 版本列表超时，请检查网络后重试。");
        }
        catch (HttpRequestException exception)
        {
            return VersionSelection.Failure(
                "获取 Modrinth 版本列表失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        try
        {
            var selected = SelectCandidate(json, loader, minecraftVersion, projectId, title);
            if (selected is null)
            {
                return VersionSelection.Failure(
                    $"没有找到与 {LoaderLabel(loader)} · Minecraft {minecraftVersion} 兼容的 mod 版本。");
            }

            return VersionSelection.Success(selected);
        }
        catch (JsonException)
        {
            return VersionSelection.Failure("Modrinth 返回了无法解析的版本列表。");
        }
    }

    private async Task<VersionSelection> FetchVersionByIdAsync(
        string projectId,
        string versionId,
        string minecraftVersion,
        GameLoaderKind loader,
        string title,
        bool selected,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
        string json;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(VersionsTimeoutSeconds));
            using var httpRequest = new HttpRequestMessage(HttpMethod.Get, $"{ApiRoot}/version/{Uri.EscapeDataString(versionId)}");
            httpRequest.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            httpRequest.Headers.TryAddWithoutValidation("Accept", "application/json");
            using var response = await client
                .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return VersionSelection.Failure(
                    selected
                        ? response.StatusCode == HttpStatusCode.NotFound
                            ? "所选 mod 版本不存在或已被移除。"
                            : $"获取所选 Modrinth 版本失败（HTTP {(int)response.StatusCode}）。请稍后重试。"
                        : $"获取 Modrinth 依赖版本失败（HTTP {(int)response.StatusCode}）。");
            }

            json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return VersionSelection.Failure(selected
                ? "获取所选 Modrinth 版本超时，请检查网络后重试。"
                : "获取 Modrinth 依赖版本超时。");
        }
        catch (HttpRequestException exception)
        {
            return VersionSelection.Failure(
                (selected ? "获取所选 Modrinth 版本失败：" : "获取 Modrinth 依赖版本失败：") +
                SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return VersionSelection.Failure(selected ? "Modrinth 返回了无法解析的版本信息。" : "Modrinth 依赖版本格式无效。");

            var selectedVersion = SelectVersion(document.RootElement, loader, minecraftVersion, projectId, title);
            if (selectedVersion is null)
                return VersionSelection.Failure(selected
                    ? "所选版本与当前加载器或 Minecraft 版本不兼容。"
                    : "依赖指定的版本与当前加载器或 Minecraft 版本不兼容。");
            if (!selectedVersion.ProjectId.Equals(projectId, StringComparison.OrdinalIgnoreCase))
                return VersionSelection.Failure(selected ? "所选版本不属于该项目。" : "依赖指定的版本不属于该项目。");

            return VersionSelection.Success(selectedVersion);
        }
        catch (JsonException)
        {
            return VersionSelection.Failure(selected ? "Modrinth 返回了无法解析的版本信息。" : "Modrinth 依赖版本无法解析。");
        }
    }

    private async Task<DependencyPlan> ResolveDependencyPlanAsync(
        ModVersionFile root,
        ModInstallRequest request,
        CancellationToken cancellationToken)
    {
        var dependencies = new List<ModVersionFile>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root.ProjectId };
        var error = await VisitAsync(root, depth: 0).ConfigureAwait(false);
        return error is null ? DependencyPlan.Success(dependencies) : DependencyPlan.Failure(error);

        async Task<string?> VisitAsync(ModVersionFile parent, int depth)
        {
            foreach (var dependency in parent.Dependencies)
            {
                if (!string.Equals(dependency.Type, "required", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.IsNullOrWhiteSpace(dependency.ProjectId) || !ProjectIdRegex.IsMatch(dependency.ProjectId))
                    return "必需依赖的项目 ID 无效。";
                if (visited.Contains(dependency.ProjectId))
                    continue;
                if (visited.Count - 1 >= MaxDependencies)
                    return $"必需依赖数量超过上限（{MaxDependencies} 个）。";
                if (depth + 1 > MaxDependencyDepth)
                    return $"必需依赖层级超过上限（{MaxDependencyDepth} 层）。";

                visited.Add(dependency.ProjectId);
                var title = await TryGetProjectTitleAsync(dependency.ProjectId, cancellationToken).ConfigureAwait(false)
                            ?? dependency.ProjectId;
                var selection = await ResolveDependencyVersionAsync(dependency, title, request, cancellationToken).ConfigureAwait(false);
                if (selection.Version is null)
                    return $"必需依赖 {title}：{selection.ErrorMessage ?? "无法选择兼容版本。"}";

                var childError = await VisitAsync(selection.Version, depth + 1).ConfigureAwait(false);
                if (childError is not null)
                    return childError;

                dependencies.Add(selection.Version);
            }

            return null;
        }
    }

    private async Task<VersionSelection> ResolveDependencyVersionAsync(
        ModDependency dependency,
        string title,
        ModInstallRequest request,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(dependency.VersionId))
        {
            var pinned = await FetchVersionByIdAsync(
                dependency.ProjectId,
                dependency.VersionId,
                request.MinecraftVersion,
                request.Loader,
                title,
                selected: false,
                cancellationToken).ConfigureAwait(false);
            if (pinned.Version is not null)
                return pinned;

            _logger.LogInformation(
                "依赖 {Title} 指定的版本 {VersionId} 不可用（{Reason}），改为选择最新兼容版本。",
                title,
                dependency.VersionId,
                pinned.ErrorMessage ?? "未知原因");
        }

        return await FetchLatestCompatibleAsync(
            dependency.ProjectId,
            title,
            request.MinecraftVersion,
            request.Loader,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<string?> TryGetProjectTitleAsync(string projectId, CancellationToken cancellationToken)
    {
        try
        {
            var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(ProjectInfoTimeoutSeconds));
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{ApiRoot}/project/{Uri.EscapeDataString(projectId)}");
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            var title = GetString(document.RootElement, "title");
            if (string.IsNullOrWhiteSpace(title))
                return null;

            title = title.Trim();
            return title.Length > 120 ? title[..120] : title;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? ResolveTargetPath(string modsDirectory, string fileName)
    {
        var targetPath = SafePath.ResolveUnder(modsDirectory, fileName);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (targetPath is null ||
            !string.Equals(
                Path.GetDirectoryName(targetPath),
                Path.TrimEndingDirectorySeparator(modsDirectory),
                comparison))
        {
            return null;
        }

        return targetPath;
    }

    private static async Task<TargetInspection> InspectTargetAsync(
        string targetPath,
        string expectedSha1,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(targetPath))
            return TargetInspection.Missing;

        try
        {
            string existingSha1;
            await using (var existing = File.OpenRead(targetPath))
                existingSha1 = Convert.ToHexString(await SHA1.HashDataAsync(existing, cancellationToken).ConfigureAwait(false));

            return existingSha1.Equals(expectedSha1, StringComparison.OrdinalIgnoreCase)
                ? TargetInspection.Same
                : TargetInspection.Different;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return TargetInspection.Failed(
                "检查已有 mod 文件失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }
    }

    private async Task<FileInstallOutcome> InstallFileAsync(
        ModVersionFile selected,
        string modsDirectory,
        string targetPath,
        CancellationToken cancellationToken)
    {
        var target = await InspectTargetAsync(targetPath, selected.Sha1, cancellationToken).ConfigureAwait(false);
        if (target.ErrorMessage is not null)
            return FileInstallOutcome.Failure(target.ErrorMessage);
        if (target.ExistsWithDifferentContent)
        {
            return FileInstallOutcome.Failure(
                $"mods 目录已存在同名文件 {selected.FileName}，为避免覆盖已取消安装。请先手动处理该文件。");
        }
        if (target.ExistsWithSameContent)
        {
            _logger.LogInformation("mod 已存在且校验一致，跳过下载：{FileName}", selected.FileName);
            return FileInstallOutcome.Success(0, alreadyInstalled: true);
        }

        var download = await DownloadToTempAsync(selected, modsDirectory, cancellationToken).ConfigureAwait(false);
        if (download.TempPath is null)
            return FileInstallOutcome.Failure(download.ErrorMessage ?? "下载 mod 失败。");

        try
        {
            try
            {
                File.Move(download.TempPath, targetPath, overwrite: false);
            }
            catch (IOException exception)
            {
                return FileInstallOutcome.Failure(
                    "写入 mods 目录或下载失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            }
            catch (UnauthorizedAccessException exception)
            {
                return FileInstallOutcome.Failure(
                    "没有权限写入 mods 目录：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            }

            return FileInstallOutcome.Success(selected.SizeBytes, alreadyInstalled: false);
        }
        finally
        {
            TryDeleteFile(download.TempPath);
        }
    }

    /// <summary>下载到同目录的临时 .part 文件并校验大小/SHA1；成功时返回临时文件路径，由调用方负责移动或清理。</summary>
    private async Task<DownloadOutcome> DownloadToTempAsync(
        ModVersionFile selected,
        string modsDirectory,
        CancellationToken cancellationToken)
    {
        var tempPath = Path.Combine(modsDirectory, $".{selected.FileName}.{Guid.NewGuid():N}.part");
        var keepTemp = false;
        try
        {
            var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
            using var downloadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            downloadCts.CancelAfter(TimeSpan.FromSeconds(DownloadTimeoutSeconds));
            using var httpRequest = new HttpRequestMessage(HttpMethod.Get, selected.Url);
            httpRequest.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            using var response = await client
                .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, downloadCts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return DownloadOutcome.Failure(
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
                return DownloadOutcome.Failure("下载的 mod 文件大小与 Modrinth 记录不一致，已取消安装。");
            }

            var actualSha1 = await ComputeSha1Async(tempPath, cancellationToken).ConfigureAwait(false);
            if (!actualSha1.Equals(selected.Sha1, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning(
                    "下载的 mod SHA1 不符：{FileName}，期望 {Expected}，实际 {Actual}",
                    selected.FileName,
                    selected.Sha1,
                    actualSha1);
                return DownloadOutcome.Failure("下载的 mod 文件 SHA1 校验失败，已取消安装并删除临时文件。");
            }

            keepTemp = true;
            return DownloadOutcome.Success(tempPath);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return DownloadOutcome.Failure("下载 mod 超时，请检查网络后重试。");
        }
        catch (HttpRequestException exception)
        {
            return DownloadOutcome.Failure(
                "下载 mod 失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }
        catch (IOException exception)
        {
            return DownloadOutcome.Failure(
                "写入 mods 目录或下载失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }
        catch (UnauthorizedAccessException exception)
        {
            return DownloadOutcome.Failure(
                "没有权限写入 mods 目录：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }
        finally
        {
            if (!keepTemp)
                TryDeleteFile(tempPath);
        }
    }

    private static async Task<string> ComputeSha1Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA1.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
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

    /// <summary>从版本列表中选出首个兼容版本：优先 version_type=release，否则取接口顺序中的首个兼容版本。</summary>
    private static ModVersionFile? SelectCandidate(
        string json,
        GameLoaderKind loader,
        string minecraftVersion,
        string fallbackProjectId,
        string title)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new JsonException("Modrinth 版本列表不是数组。");

        ModVersionFile? firstCompatible = null;
        foreach (var version in document.RootElement.EnumerateArray())
        {
            var candidate = SelectVersion(version, loader, minecraftVersion, fallbackProjectId, title);
            if (candidate is null)
                continue;

            firstCompatible ??= candidate;
            if (string.Equals(candidate.VersionType, "release", StringComparison.OrdinalIgnoreCase))
                return candidate;
        }

        return firstCompatible;
    }

    private static ModVersionFile? SelectVersion(
        JsonElement version,
        GameLoaderKind loader,
        string minecraftVersion,
        string fallbackProjectId,
        string title)
    {
        if (version.ValueKind != JsonValueKind.Object)
            return null;
        if (!ArrayContainsString(version, "loaders", MapLoader(loader)))
            return null;
        if (!ArrayContainsString(version, "game_versions", minecraftVersion))
            return null;

        var file = SelectFile(version);
        if (file is null)
            return null;

        var projectId = GetString(version, "project_id");
        if (string.IsNullOrWhiteSpace(projectId) || !ProjectIdRegex.IsMatch(projectId))
            projectId = fallbackProjectId;
        var versionId = GetString(version, "id") ?? string.Empty;
        var displayTitle = string.IsNullOrWhiteSpace(title) ? projectId : title;

        return file with
        {
            VersionNumber = GetString(version, "version_number") ?? string.Empty,
            VersionType = GetString(version, "version_type") ?? string.Empty,
            ProjectId = projectId,
            VersionId = versionId,
            Title = displayTitle,
            Dependencies = ReadDependencies(version)
        };
    }

    private static IReadOnlyList<ModDependency> ReadDependencies(JsonElement version)
    {
        if (!version.TryGetProperty("dependencies", out var dependencies) || dependencies.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<ModDependency>();
        foreach (var dependency in dependencies.EnumerateArray())
        {
            if (dependency.ValueKind != JsonValueKind.Object)
                continue;
            var type = GetString(dependency, "dependency_type");
            var projectId = GetString(dependency, "project_id");
            if (string.IsNullOrWhiteSpace(type) || string.IsNullOrWhiteSpace(projectId))
                continue;

            var versionId = GetString(dependency, "version_id");
            if (versionId is not null && !VersionIdRegex.IsMatch(versionId))
                versionId = null;
            list.Add(new ModDependency(projectId.Trim(), versionId, type.Trim()));
        }

        return list;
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

        return new ModVersionFile(
            uri.AbsoluteUri,
            fileName,
            sha1.ToLowerInvariant(),
            size,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            []);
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

    private sealed record VersionSelection(ModVersionFile? Version, string? ErrorMessage)
    {
        public static VersionSelection Success(ModVersionFile version) => new(version, null);

        public static VersionSelection Failure(string errorMessage) => new(null, errorMessage);
    }

    private sealed record DependencyPlan(IReadOnlyList<ModVersionFile> Dependencies, string? ErrorMessage)
    {
        public static DependencyPlan Success(IReadOnlyList<ModVersionFile> dependencies) => new(dependencies, null);

        public static DependencyPlan Failure(string errorMessage) => new([], errorMessage);
    }

    private sealed record TargetInspection(bool ExistsWithSameContent, bool ExistsWithDifferentContent, string? ErrorMessage)
    {
        public static TargetInspection Missing => new(false, false, null);

        public static TargetInspection Same => new(true, false, null);

        public static TargetInspection Different => new(false, true, null);

        public static TargetInspection Failed(string errorMessage) => new(false, false, errorMessage);
    }

    private sealed record FileInstallOutcome(bool Succeeded, long BytesDownloaded, bool AlreadyInstalled, string? ErrorMessage)
    {
        public static FileInstallOutcome Success(long bytesDownloaded, bool alreadyInstalled) =>
            new(true, bytesDownloaded, alreadyInstalled, null);

        public static FileInstallOutcome Failure(string errorMessage) => new(false, 0, false, errorMessage);
    }

    private sealed record ModDependency(string ProjectId, string? VersionId, string Type);

    private sealed record ModVersionFile(
        string Url,
        string FileName,
        string Sha1,
        long SizeBytes,
        string VersionNumber,
        string VersionType,
        string ProjectId,
        string VersionId,
        string Title,
        IReadOnlyList<ModDependency> Dependencies);

    private sealed record DownloadOutcome(string? TempPath, string? ErrorMessage)
    {
        public static DownloadOutcome Success(string tempPath) => new(tempPath, null);

        public static DownloadOutcome Failure(string errorMessage) => new(null, errorMessage);
    }

    private static List<string> ListEnabledJarFiles(string modsDirectory)
    {
        return Directory.Exists(modsDirectory)
            ? Directory.EnumerateFiles(modsDirectory, "*", SearchOption.TopDirectoryOnly)
                .Where(path => path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList()
            : [];
    }

    private async Task<Dictionary<string, List<string>>> HashJarFilesAsync(
        IReadOnlyList<string> jarFiles,
        CancellationToken cancellationToken)
    {
        // 同一 SHA1 可能对应多个文件名（内容完全相同的 jar），按哈希收集全部文件名，避免漏掉重复/依赖。
        var hashToFiles = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in jarFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var hash = await ComputeSha1Async(path, cancellationToken).ConfigureAwait(false);
                if (!hashToFiles.TryGetValue(hash, out var fileNames))
                {
                    fileNames = [];
                    hashToFiles[hash] = fileNames;
                }

                fileNames.Add(Path.GetFileName(path));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(
                    "计算已安装 mod 的 SHA1 失败：{FileName}：{ExceptionType}",
                    Path.GetFileName(path),
                    exception.GetType().Name);
            }
        }

        return hashToFiles;
    }

    /// <summary>按 SHA1 批量识别 Modrinth 版本（含版本元数据与声明的依赖）；operation 用于错误文案（含所需空格，如“重复 mod ”“依赖”）。</summary>
    private async Task<VersionFilesQueryOutcome> QueryVersionFilesAsync(
        IReadOnlyList<string> hashes,
        string operation,
        CancellationToken cancellationToken)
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
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(VersionsTimeoutSeconds));
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{ApiRoot}/version_files");
            httpRequest.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            httpRequest.Headers.TryAddWithoutValidation("Accept", "application/json");
            httpRequest.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await client
                .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return VersionFilesQueryOutcome.Failure(
                    $"检查 Modrinth {operation}失败（HTTP {(int)response.StatusCode}）。请稍后重试。");
            }

            json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return VersionFilesQueryOutcome.Failure($"检查 Modrinth {operation}超时，请检查网络后重试。");
        }
        catch (HttpRequestException exception)
        {
            return VersionFilesQueryOutcome.Failure(
                $"检查 Modrinth {operation}失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return VersionFilesQueryOutcome.Failure($"Modrinth 返回了无法解析的{operation}数据。");

            var requested = new HashSet<string>(hashes, StringComparer.OrdinalIgnoreCase);
            var identified = new List<string>();
            var versions = new List<IdentifiedVersion>();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!requested.Contains(property.Name) || property.Value.ValueKind != JsonValueKind.Object)
                    continue;

                identified.Add(property.Name);
                var projectId = GetString(property.Value, "project_id");
                if (string.IsNullOrWhiteSpace(projectId) || !ProjectIdRegex.IsMatch(projectId))
                    continue;

                DateTimeOffset? publishedAt = null;
                var publishedRaw = GetString(property.Value, "date_published");
                if (!string.IsNullOrWhiteSpace(publishedRaw) && DateTimeOffset.TryParse(publishedRaw, out var parsed))
                    publishedAt = parsed;

                var dependencies = new List<IdentifiedDependency>();
                if (property.Value.TryGetProperty("dependencies", out var dependencyArray) &&
                    dependencyArray.ValueKind == JsonValueKind.Array)
                {
                    foreach (var dependency in dependencyArray.EnumerateArray())
                    {
                        if (dependency.ValueKind != JsonValueKind.Object)
                            continue;
                        var dependencyProjectId = GetString(dependency, "project_id");
                        if (string.IsNullOrWhiteSpace(dependencyProjectId) || !ProjectIdRegex.IsMatch(dependencyProjectId))
                            continue;
                        var dependencyVersionId = GetString(dependency, "version_id");
                        if (!string.IsNullOrWhiteSpace(dependencyVersionId) && !VersionIdRegex.IsMatch(dependencyVersionId))
                            dependencyVersionId = null;
                        dependencies.Add(new IdentifiedDependency(
                            dependencyProjectId,
                            string.IsNullOrWhiteSpace(dependencyVersionId) ? null : dependencyVersionId,
                            GetString(dependency, "dependency_type") ?? string.Empty));
                    }
                }

                versions.Add(new IdentifiedVersion(
                    property.Name.ToLowerInvariant(),
                    projectId,
                    GetString(property.Value, "id") ?? string.Empty,
                    GetString(property.Value, "version_number") ?? string.Empty,
                    GetString(property.Value, "version_type") ?? string.Empty,
                    publishedAt,
                    dependencies));
            }

            return VersionFilesQueryOutcome.Success(identified, versions);
        }
        catch (JsonException)
        {
            return VersionFilesQueryOutcome.Failure($"Modrinth 返回了无法解析的{operation}数据。");
        }
    }

    private sealed record IdentifiedDependency(string ProjectId, string? VersionId, string Type);

    private sealed record IdentifiedVersion(
        string Hash,
        string ProjectId,
        string VersionId,
        string VersionNumber,
        string VersionType,
        DateTimeOffset? PublishedAt,
        IReadOnlyList<IdentifiedDependency> Dependencies);

    private sealed record DuplicateEntry(IdentifiedVersion Version, IReadOnlyList<string> FileNames);

    private sealed record VersionFilesQueryOutcome(
        IReadOnlyList<string> IdentifiedHashes,
        IReadOnlyList<IdentifiedVersion> Versions,
        string? ErrorMessage)
    {
        public static VersionFilesQueryOutcome Success(IReadOnlyList<string> identifiedHashes, IReadOnlyList<IdentifiedVersion> versions) =>
            new(identifiedHashes, versions, null);

        public static VersionFilesQueryOutcome Failure(string errorMessage) => new([], [], errorMessage);
    }

    private sealed class MissingDependencyBuilder
    {
        public HashSet<string> PinnedVersionIds { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> RequiredByFiles { get; } = [];
    }

    private sealed record UpdateCandidate(string CurrentHash, ModVersionFile Latest);

    private sealed record UpdateQueryOutcome(
        IReadOnlyList<string> IdentifiedHashes,
        IReadOnlyList<UpdateCandidate> Candidates,
        string? ErrorMessage)
    {
        public static UpdateQueryOutcome Success(IReadOnlyList<string> identifiedHashes, IReadOnlyList<UpdateCandidate> candidates) =>
            new(identifiedHashes, candidates, null);

        public static UpdateQueryOutcome Failure(string errorMessage) => new([], [], errorMessage);
    }
}
