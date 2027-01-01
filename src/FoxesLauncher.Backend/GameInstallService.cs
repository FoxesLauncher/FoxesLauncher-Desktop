using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using Microsoft.Extensions.Logging;
using ProjBobcat.Class.Model;
using ProjBobcat.DefaultComponent.Launch;
using ProjBobcat.Interface;
using BobcatFileInfo = ProjBobcat.Class.Model.FileInfo;

namespace FoxesLauncher.Backend;

/// <summary>
/// 版本安装与资源补全：从版本清单安装原版版本，并按 ProjBobcat 解析出的客户端 jar、运行库、本地库与资源列表
/// 下载缺失或校验失败的文件。下载只写入所选游戏目录，不修改其它实例。
/// </summary>
public sealed class GameInstallService : IGameInstallService
{
    internal const string HttpClientName = "foxes-install";

    // 镜像在大文件并发过高时会限流（429/连接被重置），8 路并发仍能跑满带宽且更稳定。
    private const int DownloadConcurrency = 8;
    private const int MaxAttemptsPerUrl = 2;
    private const int MaxReportedFailures = 3;

    // 小文件（资源对象等）卡住时快速失败并回退官方源；大文件（客户端 jar）给更宽裕的时间。
    private const int SmallFileTimeoutSeconds = 30;
    private const int LargeFileTimeoutSeconds = 120;
    private const long SmallFileSizeThreshold = 8_000_000;

    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<GameInstallService> _logger;

    public GameInstallService(IHttpClientFactory httpClientFactory, ILogger<GameInstallService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<RemoteVersion>> GetAvailableVersionsAsync(
        DownloadSource source,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(source))
            throw new ArgumentOutOfRangeException(nameof(source));

        var manifest = await FetchManifestAsync(source, cancellationToken).ConfigureAwait(false);
        var latestRelease = manifest.Latest?.Release;
        var latestSnapshot = manifest.Latest?.Snapshot;

        return manifest.Versions!
            .Where(version => !string.IsNullOrWhiteSpace(version.Id))
            .Select(version => new RemoteVersion
            {
                Id = version.Id!,
                Type = string.IsNullOrWhiteSpace(version.Type) ? "release" : version.Type!,
                ReleaseTime = version.ReleaseTime,
                IsLatestRelease = string.Equals(version.Id, latestRelease, StringComparison.OrdinalIgnoreCase),
                IsLatestSnapshot = string.Equals(version.Id, latestSnapshot, StringComparison.OrdinalIgnoreCase)
            })
            .ToList();
    }

    public async Task<InstallResult> InstallVersionAsync(
        InstallVersionRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var validationErrors = InstallRequestValidator.Validate(request);
        if (validationErrors.Count > 0)
            return InstallResult.Failure(string.Join(" ", validationErrors), request.VersionId);

        cancellationToken.ThrowIfCancellationRequested();
        var reporter = new ProgressReporter(progress);

        string root;
        try
        {
            root = ProjBobcatGameLauncher.NormalizeDirectory(request.GameDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return InstallResult.Failure("游戏目录路径无效：" + exception.Message, request.VersionId);
        }

        reporter.Report(InstallStage.Preparing, "正在获取版本清单…", 0, 0, 0, 0, force: true);

        ManifestDto manifest;
        try
        {
            manifest = await FetchManifestAsync(request.DownloadSource, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return InstallResult.Failure(exception.Message, request.VersionId);
        }

        var entry = manifest.Versions!.FirstOrDefault(version =>
            string.Equals(version.Id, request.VersionId, StringComparison.OrdinalIgnoreCase));
        if (entry?.Id is null || string.IsNullOrWhiteSpace(entry.Url))
            return InstallResult.Failure($"版本清单中未找到“{request.VersionId}”。", request.VersionId);

        if (!InstallRequestValidator.IsSafeVersionId(entry.Id))
            return InstallResult.Failure("版本清单中的版本 ID 包含无效字符，无法安装。", request.VersionId);

        reporter.Report(InstallStage.Preparing, $"正在获取 {entry.Id} 的版本信息…", 0, 0, 0, 0, force: true);

        var client = _httpClientFactory.CreateClient(HttpClientName);
        string versionJson;
        try
        {
            versionJson = await FetchFirstAvailableAsync(
                client,
                BuildVersionJsonCandidates(request.DownloadSource, entry),
                "版本信息",
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return InstallResult.Failure(
                "下载版本信息失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300),
                entry.Id);
        }

        var jsonError = ValidateRemoteVersionJson(versionJson, entry.Id);
        if (jsonError is not null)
            return InstallResult.Failure(jsonError, entry.Id);

        var versionDirectory = Path.Combine(root, "versions", entry.Id);
        var versionJsonPath = Path.Combine(versionDirectory, entry.Id + ".json");

        // 已存在有效版本 JSON 时不覆盖（保留用户可能手工调整过的版本信息），只补全缺失文件。
        var existingIsValid = false;
        if (File.Exists(versionJsonPath))
            existingIsValid = ValidateExistingVersionJson(versionJsonPath) is null;

        if (!existingIsValid)
        {
            try
            {
                await WriteTextAtomicAsync(versionJsonPath, versionJson, cancellationToken).ConfigureAwait(false);
                _logger.LogInformation("已写入版本 JSON：{VersionJsonPath}", versionJsonPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return InstallResult.Failure("写入版本信息失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300), entry.Id);
            }
        }
        else
        {
            _logger.LogInformation("版本 {VersionId} 的版本 JSON 已存在，跳过写入并补全缺失资源", entry.Id);
        }

        var result = await CompleteResourcesCoreAsync(root, entry.Id, request.DownloadSource, progress, cancellationToken)
            .ConfigureAwait(false);
        return result with { VersionId = entry.Id };
    }

    public async Task<InstallResult> CompleteResourcesAsync(
        CompleteResourcesRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var validationErrors = InstallRequestValidator.Validate(request);
        if (validationErrors.Count > 0)
            return InstallResult.Failure(string.Join(" ", validationErrors), request.VersionId);

        cancellationToken.ThrowIfCancellationRequested();

        string root;
        try
        {
            root = ProjBobcatGameLauncher.NormalizeDirectory(request.GameDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return InstallResult.Failure("游戏目录路径无效：" + exception.Message, request.VersionId);
        }

        var versionDirectory = Path.Combine(root, "versions", request.VersionId);
        if (!Directory.Exists(versionDirectory))
            return InstallResult.Failure($"未找到版本“{request.VersionId}”。请确认游戏目录正确，并在「游戏版本」页刷新。", request.VersionId);

        return await CompleteResourcesCoreAsync(root, request.VersionId, request.DownloadSource, progress, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<InstallResult> CompleteResourcesCoreAsync(
        string root,
        string versionId,
        DownloadSource source,
        IProgress<InstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        var reporter = new ProgressReporter(progress);
        reporter.Report(InstallStage.Preparing, "正在解析版本文件…", 0, 1, 0, 0, force: true);

        ResolvedVersion resolved;
        try
        {
            resolved = await Task.Run(() => ResolveVersion(root, versionId), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "解析版本失败：{VersionId}", versionId);
            return InstallResult.Failure(
                "解析版本失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300),
                versionId);
        }

        if (resolved.Error is not null)
            return InstallResult.Failure(resolved.Error, versionId);

        var versionInfo = resolved.Version!;
        var game = resolved.Game!;
        var rootVersionId = string.IsNullOrWhiteSpace(game.RootVersion) ? game.DirName : game.RootVersion;
        if (!InstallRequestValidator.IsSafeVersionId(rootVersionId))
            return InstallResult.Failure("版本继承来源包含无效字符，无法补全资源。", versionId);

        var rawVersions = new List<RawVersionModel>();
        if (versionInfo.RawVersion is not null)
            rawVersions.Add(versionInfo.RawVersion);
        if (versionInfo.InheritsVersions is not null)
            rawVersions.AddRange(versionInfo.InheritsVersions);

        var clientDownload = rawVersions.LastOrDefault(version => version.Downloads?.Client is not null)?.Downloads?.Client;
        var assetInfo = rawVersions.LastOrDefault(version => version.AssetIndex is not null)?.AssetIndex ?? game.AssetInfo;

        var client = _httpClientFactory.CreateClient(HttpClientName);
        var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var items = new List<DownloadItem>();
        var planErrors = new List<string>();

        // 客户端 jar 始终位于根版本目录（继承链的最底层）；自包含版本就是它自己。
        var clientJarPath = Path.Combine(root, "versions", rootVersionId, rootVersionId + ".jar");
        if (clientDownload is not null)
        {
            var urls = DownloadUrlResolver.ForClient(source, clientDownload.Url, rootVersionId);
            if (urls.Count == 0)
                planErrors.Add("版本缺少客户端 jar 的下载地址。");
            else
                AddItem(items, seen, new DownloadItem(
                    clientJarPath,
                    urls,
                    clientDownload.Sha1,
                    clientDownload.Size,
                    InstallStage.VersionFiles,
                    $"versions/{rootVersionId}/{rootVersionId}.jar"));
        }
        else if (!File.Exists(clientJarPath))
        {
            planErrors.Add($"版本 JSON 缺少客户端 jar 的下载信息，无法补全 versions/{rootVersionId}/{rootVersionId}.jar。");
        }

        var librariesRoot = Path.Combine(root, "libraries");
        var versionFiles = new List<BobcatFileInfo>(game.Libraries);
        versionFiles.AddRange(game.Natives.Select(native => native.FileInfo));

        foreach (var file in versionFiles)
        {
            if (string.IsNullOrWhiteSpace(file.Path))
            {
                planErrors.Add($"运行库路径未解析：{file.Name ?? "未知运行库"}");
                continue;
            }

            var target = SafePath.ResolveUnder(librariesRoot, file.Path);
            if (target is null)
            {
                planErrors.Add($"运行库路径无效：{file.Path}");
                continue;
            }

            var urls = DownloadUrlResolver.ForLibrary(source, file.Url, file.Name ?? file.Path);
            if (urls.Count == 0)
            {
                planErrors.Add($"运行库缺少下载地址：{file.Name ?? file.Path}");
                continue;
            }

            AddItem(items, seen, new DownloadItem(
                target,
                urls,
                file.Sha1,
                file.Size,
                InstallStage.VersionFiles,
                "libraries/" + file.Path.Replace('\\', '/')));
        }

        if (planErrors.Count > 0)
        {
            var summary = string.Join(" ", planErrors.Take(MaxReportedFailures));
            if (planErrors.Count > MaxReportedFailures)
                summary += $"（另有 {planErrors.Count - MaxReportedFailures} 项）";
            return InstallResult.Failure("无法补全资源：" + SensitiveDataRedactor.RedactAndTruncate(summary, 500), versionId);
        }

        // 资源索引：缺失或校验失败时先下载，再据此解析资源对象。
        var assetIndexId = assetInfo?.Id ?? versionInfo.Assets ?? game.Assets;
        if (!string.IsNullOrWhiteSpace(assetIndexId) && !InstallRequestValidator.IsSafeVersionId(assetIndexId))
            return InstallResult.Failure("资源索引 ID 包含无效字符，无法补全资源。", versionId);

        DownloadItem? indexItem = null;
        if (!string.IsNullOrWhiteSpace(assetIndexId))
        {
            var indexRelativePath = Path.Combine("assets", "indexes", assetIndexId + ".json");
            var indexPath = Path.Combine(root, indexRelativePath);
            var indexSha1 = assetInfo?.Sha1;
            var indexValid = File.Exists(indexPath) &&
                             (string.IsNullOrEmpty(indexSha1) || await Sha1MatchesAsync(indexPath, indexSha1, cancellationToken).ConfigureAwait(false));

            if (!indexValid)
            {
                var urls = DownloadUrlResolver.ForAssetIndex(source, assetInfo?.Url, indexSha1, assetIndexId);
                if (urls.Count == 0)
                {
                    if (!File.Exists(indexPath))
                        return InstallResult.Failure($"缺少资源索引 {indexRelativePath} 的下载地址，无法补全资源。", versionId);
                }
                else
                {
                    indexItem = new DownloadItem(
                        indexPath,
                        urls,
                        indexSha1,
                        assetInfo?.Size ?? 0,
                        InstallStage.Assets,
                        "assets/indexes/" + assetIndexId + ".json");
                }
            }
        }

        var initialDownloaded = 0;
        var initialSkipped = 0;
        var initialFailed = 0;
        long initialDownloadedBytes = 0;
        var indexProcessed = false;
        long indexProcessedBytes = 0;

        if (indexItem is not null)
        {
            reporter.Report(InstallStage.Assets, "正在获取资源索引…", 0, 1, 0, 0, force: true);
            var outcome = await DownloadItemAsync(client, indexItem, cancellationToken).ConfigureAwait(false);
            if (outcome.Status == DownloadStatus.Failed)
            {
                return InstallResult.Failure(
                    $"资源索引下载失败：{indexItem.DisplayName}。请检查网络后重试。",
                    versionId,
                    failedFiles: 1);
            }

            indexProcessed = true;
            indexProcessedBytes = outcome.Bytes;
            if (outcome.Status == DownloadStatus.Downloaded)
            {
                initialDownloaded = 1;
                initialDownloadedBytes = outcome.Bytes;
            }
            else
            {
                initialSkipped = 1;
            }
        }

        var assetItems = new List<DownloadItem>();
        if (!string.IsNullOrWhiteSpace(assetIndexId))
        {
            var indexPath = Path.Combine(root, "assets", "indexes", assetIndexId + ".json");
            if (File.Exists(indexPath))
            {
                IReadOnlyList<AssetObject> objects;
                try
                {
                    objects = await ReadAssetObjectsAsync(indexPath, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
                {
                    _logger.LogWarning("读取资源索引失败：{IndexPath}：{ErrorType}", indexPath, exception.GetType().Name);
                    return InstallResult.Failure(
                        $"读取资源索引 {assetIndexId}.json 失败，无法补全资源。",
                        versionId,
                        initialDownloaded,
                        initialSkipped,
                        initialFailed,
                        initialDownloadedBytes);
                }

                foreach (var asset in objects)
                {
                    var target = Path.Combine(root, "assets", "objects", asset.Hash[..2], asset.Hash);
                    AddItem(assetItems, seen, new DownloadItem(
                        target,
                        DownloadUrlResolver.ForAsset(source, asset.Hash),
                        asset.Hash,
                        asset.Size,
                        InstallStage.Assets,
                        "assets/objects/" + asset.Hash[..2] + "/" + asset.Hash));
                }
            }
            else if (indexProcessed)
            {
                return InstallResult.Failure(
                    $"资源索引 {assetIndexId}.json 下载后仍不可用，无法补全资源。",
                    versionId,
                    initialDownloaded,
                    initialSkipped,
                    initialFailed,
                    initialDownloadedBytes);
            }
        }

        var totalFiles = items.Count + assetItems.Count + (indexProcessed ? 1 : 0);
        var totalBytes = items.Sum(item => item.Size) + assetItems.Sum(item => item.Size) + indexProcessedBytes;
        var state = new DownloadState(
            totalFiles,
            totalBytes,
            indexProcessed ? 1 : 0,
            indexProcessedBytes,
            initialDownloaded,
            initialSkipped,
            initialFailed,
            initialDownloadedBytes);
        var failures = new ConcurrentBag<string>();

        await DownloadPhaseAsync(client, items, InstallStage.VersionFiles, state, failures, reporter, cancellationToken)
            .ConfigureAwait(false);
        await DownloadPhaseAsync(client, assetItems, InstallStage.Assets, state, failures, reporter, cancellationToken)
            .ConfigureAwait(false);

        var snapshot = state.Snapshot();
        if (snapshot.FailedFiles > 0)
        {
            var details = string.Join("、", failures.Take(MaxReportedFailures));
            if (failures.Count > MaxReportedFailures)
                details += $" 等 {failures.Count} 个文件";
            var message = $"有 {snapshot.FailedFiles} 个文件下载失败：{details}。请检查网络后重试。";
            reporter.Report(
                InstallStage.Preparing,
                "资源补全未完成",
                snapshot.CompletedFiles,
                snapshot.TotalFiles,
                snapshot.CompletedBytes,
                snapshot.TotalBytes,
                force: true);
            return InstallResult.Failure(
                SensitiveDataRedactor.RedactAndTruncate(message, 500),
                versionId,
                snapshot.DownloadedFiles,
                snapshot.SkippedFiles,
                snapshot.FailedFiles,
                snapshot.DownloadedBytes);
        }

        reporter.Report(
            InstallStage.Completed,
            "资源补全完成",
            snapshot.TotalFiles,
            snapshot.TotalFiles,
            snapshot.TotalBytes,
            snapshot.TotalBytes,
            force: true);

        _logger.LogInformation(
            "资源补全完成：{VersionId}，下载 {DownloadedFiles} 个文件（{DownloadedBytes} 字节），跳过 {SkippedFiles} 个文件",
            versionId,
            snapshot.DownloadedFiles,
            snapshot.DownloadedBytes,
            snapshot.SkippedFiles);

        return InstallResult.Success(
            versionId,
            snapshot.DownloadedFiles,
            snapshot.SkippedFiles,
            snapshot.DownloadedBytes);
    }

    private async Task DownloadPhaseAsync(
        HttpClient client,
        IReadOnlyList<DownloadItem> items,
        InstallStage stage,
        DownloadState state,
        ConcurrentBag<string> failures,
        ProgressReporter reporter,
        CancellationToken cancellationToken)
    {
        if (items.Count == 0)
            return;

        var phaseTotal = items.Count;
        var phaseDone = 0;
        var initial = state.Snapshot();
        reporter.Report(
            stage,
            BuildPhaseMessage(stage, 0, phaseTotal),
            initial.CompletedFiles,
            initial.TotalFiles,
            initial.CompletedBytes,
            initial.TotalBytes,
            force: true);

        await Parallel.ForEachAsync(
            items,
            new ParallelOptions { MaxDegreeOfParallelism = DownloadConcurrency, CancellationToken = cancellationToken },
            async (item, token) =>
            {
                var outcome = await DownloadItemAsync(client, item, token).ConfigureAwait(false);
                state.Record(outcome.Status, outcome.Bytes);
                if (outcome.Status == DownloadStatus.Failed)
                    failures.Add(item.DisplayName);

                var done = Interlocked.Increment(ref phaseDone);
                var snapshot = state.Snapshot();
                reporter.Report(
                    stage,
                    BuildPhaseMessage(stage, done, phaseTotal),
                    snapshot.CompletedFiles,
                    snapshot.TotalFiles,
                    snapshot.CompletedBytes,
                    snapshot.TotalBytes);
            }).ConfigureAwait(false);
    }

    private async Task<(DownloadStatus Status, long Bytes, Exception? Error)> DownloadItemAsync(
        HttpClient client,
        DownloadItem item,
        CancellationToken cancellationToken)
    {
        try
        {
            if (File.Exists(item.TargetPath) &&
                (string.IsNullOrEmpty(item.Sha1) ||
                 await Sha1MatchesAsync(item.TargetPath, item.Sha1, cancellationToken).ConfigureAwait(false)))
            {
                return (DownloadStatus.Skipped, GetLength(item.TargetPath, item.Size), null);
            }

            Exception? lastError = null;
            foreach (var url in item.Urls)
            {
                for (var attempt = 1; attempt <= MaxAttemptsPerUrl; attempt++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var tempPath = item.TargetPath + ".foxes-tmp-" + Guid.NewGuid().ToString("N");
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(item.TargetPath)!);

                        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        timeoutCts.CancelAfter(GetAttemptTimeout(item.Size));

                        using var response = await client
                            .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                            .ConfigureAwait(false);
                        response.EnsureSuccessStatusCode();

                        await using (var sourceStream = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false))
                        await using (var targetStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                        {
                            await sourceStream.CopyToAsync(targetStream, timeoutCts.Token).ConfigureAwait(false);
                        }

                        if (!string.IsNullOrEmpty(item.Sha1))
                        {
                            var actualSha1 = await ComputeSha1Async(tempPath, timeoutCts.Token).ConfigureAwait(false);
                            if (!string.Equals(actualSha1, item.Sha1, StringComparison.OrdinalIgnoreCase))
                            {
                                throw new InvalidDataException(
                                    $"SHA1 校验失败（期望 {ShortenSha1(item.Sha1)}，实际 {ShortenSha1(actualSha1)}）");
                            }
                        }

                        File.Move(tempPath, item.TargetPath, overwrite: true);
                        return (DownloadStatus.Downloaded, GetLength(item.TargetPath, item.Size), null);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (OperationCanceledException exception)
                    {
                        lastError = new TimeoutException("下载超时", exception);
                        // 镜像连接卡住时不要在同一 URL 上再等一轮，直接换下一个来源。
                        break;
                    }
                    catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException)
                    {
                        lastError = exception;
                    }
                    finally
                    {
                        TryDelete(tempPath);
                    }

                    if (attempt < MaxAttemptsPerUrl)
                        await Task.Delay(200 * attempt, cancellationToken).ConfigureAwait(false);
                }
            }

            _logger.LogWarning(
                "下载失败：{File}（尝试了 {UrlCount} 个来源）：{ErrorType}: {ErrorMessage}",
                item.DisplayName,
                item.Urls.Count,
                lastError?.GetType().Name ?? "未知错误",
                lastError is null ? "未知错误" : SensitiveDataRedactor.RedactAndTruncate(lastError.Message, 200));
            return (DownloadStatus.Failed, 0, lastError);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            _logger.LogWarning("写入文件失败：{File}：{ErrorType}", item.DisplayName, exception.GetType().Name);
            return (DownloadStatus.Failed, 0, exception);
        }
    }

    private static ResolvedVersion ResolveVersion(string root, string versionId)
    {
        var versionDirectory = Path.Combine(root, "versions", versionId);
        if (!Directory.Exists(versionDirectory))
            return new ResolvedVersion(null, null, $"未找到版本“{versionId}”。请确认游戏目录正确，并在「游戏版本」页刷新。");

        try
        {
            var locator = ProjBobcatGameLauncher.CreateVersionLocator(root);
            var version = locator.GetGame(versionId);

            if (version is BrokenVersionInfo broken)
            {
                return new ResolvedVersion(
                    null,
                    null,
                    $"版本“{versionId}”无法解析：{ProjBobcatGameVersionMapper.FormatBrokenReason(broken.BrokenReason)}。");
            }

            if (version is not VersionInfo versionInfo)
                return new ResolvedVersion(null, null, "ProjBobcat 返回了未知的版本信息类型。");

            var game = locator.ResolveGame(
                versionInfo,
                NativeReplacementPolicy.Disabled,
                ProjBobcatGameLauncher.CreatePlatformJavaRuntimeInfo());
            if (game is null)
                return new ResolvedVersion(null, null, $"无法解析版本“{versionId}”的运行库信息。");

            return new ResolvedVersion(versionInfo, game, null);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return new ResolvedVersion(
                null,
                null,
                "解析版本失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300));
        }
    }

    private async Task<ManifestDto> FetchManifestAsync(DownloadSource source, CancellationToken cancellationToken)
    {
        var candidates = new List<string> { DownloadUrlResolver.ManifestUrl(source) };
        if (source == DownloadSource.Bmclapi)
            candidates.Add(DownloadUrlResolver.OfficialManifestUrl);

        var client = _httpClientFactory.CreateClient(HttpClientName);
        Exception? lastError = null;

        foreach (var url in candidates)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                using var response = await client
                    .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                    .ConfigureAwait(false);
                response.EnsureSuccessStatusCode();

                await using var stream = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
                var manifest = await JsonSerializer
                    .DeserializeAsync<ManifestDto>(stream, ManifestJsonOptions, timeoutCts.Token)
                    .ConfigureAwait(false);

                if (manifest?.Versions is { Count: > 0 })
                    return manifest;

                lastError = new InvalidOperationException("版本清单为空。");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException or IOException)
            {
                lastError = exception;
            }
        }

        var sourceLabel = source == DownloadSource.Bmclapi ? "BMCLAPI 镜像" : "Mojang 官方源";
        _logger.LogWarning(
            "获取版本清单失败（{Source}）：{ErrorType}: {ErrorMessage}",
            sourceLabel,
            lastError?.GetType().Name ?? "未知错误",
            lastError is null ? "未知错误" : SensitiveDataRedactor.RedactAndTruncate(lastError.Message, 200));

        throw new InvalidOperationException(
            $"从{sourceLabel}获取版本列表失败：{SensitiveDataRedactor.RedactAndTruncate(lastError?.Message ?? "未知错误", 200)}",
            lastError);
    }

    private static IReadOnlyList<string> BuildVersionJsonCandidates(DownloadSource source, ManifestVersionDto entry)
    {
        var officialUrl = entry.Url!;
        var urls = new List<string>();
        if (source == DownloadSource.Bmclapi && entry.Id is not null)
            urls.Add(DownloadUrlResolver.VersionJsonUrl(source, officialUrl, entry.Id));

        if (!urls.Contains(officialUrl, StringComparer.OrdinalIgnoreCase))
            urls.Add(officialUrl);

        return urls;
    }

    private static async Task<string> FetchFirstAvailableAsync(
        HttpClient client,
        IReadOnlyList<string> urls,
        string description,
        CancellationToken cancellationToken)
    {
        Exception? lastError = null;

        foreach (var url in urls)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(60));
            try
            {
                using var response = await client
                    .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                    .ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or IOException)
            {
                lastError = exception;
            }
        }

        throw new InvalidOperationException(
            $"下载{description}失败：{SensitiveDataRedactor.RedactAndTruncate(lastError?.Message ?? "未知错误", 200)}",
            lastError);
    }

    private static string? ValidateRemoteVersionJson(string json, string expectedId)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return "版本 JSON 格式不正确。";

            if (!TryGetString(root, "mainClass", out var mainClass) || string.IsNullOrWhiteSpace(mainClass))
                return "版本 JSON 缺少 mainClass，无法安装。";

            if (TryGetString(root, "id", out var id) &&
                !string.IsNullOrWhiteSpace(id) &&
                !string.Equals(id, expectedId, StringComparison.OrdinalIgnoreCase))
            {
                return "版本 JSON 的 id 与版本清单不一致。";
            }

            if (!root.TryGetProperty("downloads", out var downloads) ||
                downloads.ValueKind != JsonValueKind.Object ||
                !downloads.TryGetProperty("client", out var client) ||
                client.ValueKind != JsonValueKind.Object)
            {
                return "版本 JSON 缺少客户端下载信息，无法自动安装该版本。";
            }

            return null;
        }
        catch (JsonException)
        {
            return "版本 JSON 无法解析。";
        }
    }

    private static string? ValidateExistingVersionJson(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return "版本 JSON 格式不正确。";

            if (!TryGetString(root, "mainClass", out var mainClass) || string.IsNullOrWhiteSpace(mainClass))
                return "版本 JSON 缺少 mainClass。";

            return null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return "版本 JSON 无法解析。";
        }
    }

    private static async Task<IReadOnlyList<AssetObject>> ReadAssetObjectsAsync(string indexPath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(indexPath);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

        var result = new List<AssetObject>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!document.RootElement.TryGetProperty("objects", out var objects) || objects.ValueKind != JsonValueKind.Object)
            return result;

        foreach (var property in objects.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Object)
                continue;

            if (!property.Value.TryGetProperty("hash", out var hashElement) || hashElement.ValueKind != JsonValueKind.String)
                continue;

            var hash = hashElement.GetString();
            if (!IsSha1(hash))
                continue;

            long size = 0;
            if (property.Value.TryGetProperty("size", out var sizeElement) && sizeElement.ValueKind == JsonValueKind.Number)
                sizeElement.TryGetInt64(out size);

            var normalized = hash!.ToLowerInvariant();
            if (seen.Add(normalized))
                result.Add(new AssetObject(normalized, size));
        }

        return result;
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
            TryDelete(tempPath);
        }
    }

    private static async Task<bool> Sha1MatchesAsync(string path, string expectedSha1, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(expectedSha1))
            return false;

        try
        {
            var actual = await ComputeSha1Async(path, cancellationToken).ConfigureAwait(false);
            return string.Equals(actual, expectedSha1, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static async Task<string> ComputeSha1Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var hash = await SHA1.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash);
    }

    private static TimeSpan GetAttemptTimeout(long size) => TimeSpan.FromSeconds(
        size is > 0 and < SmallFileSizeThreshold ? SmallFileTimeoutSeconds : LargeFileTimeoutSeconds);

    private static bool IsSha1(string? value) =>
        value is { Length: 40 } && value.All(Uri.IsHexDigit);

    private static string ShortenSha1(string value) => value.Length <= 8 ? value : value[..8];

    private static long GetLength(string path, long fallback)
    {
        try
        {
            return new System.IO.FileInfo(path).Length;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return fallback;
        }
    }

    private static void TryDelete(string path)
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

    private static void AddItem(List<DownloadItem> items, HashSet<string> seen, DownloadItem item)
    {
        if (seen.Add(item.TargetPath))
            items.Add(item);
    }

    private static string BuildPhaseMessage(InstallStage stage, int done, int total) => stage == InstallStage.VersionFiles
        ? $"正在补全版本文件（{done}/{total}）"
        : $"正在补全资源文件（{done}/{total}）";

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

    private enum DownloadStatus
    {
        Downloaded,
        Skipped,
        Failed
    }

    private sealed record DownloadItem(
        string TargetPath,
        IReadOnlyList<string> Urls,
        string? Sha1,
        long Size,
        InstallStage Stage,
        string DisplayName);

    private sealed record AssetObject(string Hash, long Size);

    private sealed record ResolvedVersion(VersionInfo? Version, ResolvedGameVersion? Game, string? Error);

    private sealed record DownloadSnapshot(
        int CompletedFiles,
        int TotalFiles,
        long CompletedBytes,
        long TotalBytes,
        double Fraction,
        int DownloadedFiles,
        int SkippedFiles,
        int FailedFiles,
        long DownloadedBytes);

    private sealed class DownloadState
    {
        private readonly object _gate = new();
        private int _completedFiles;
        private long _completedBytes;
        private int _downloadedFiles;
        private int _skippedFiles;
        private int _failedFiles;
        private long _downloadedBytes;

        public DownloadState(
            int totalFiles,
            long totalBytes,
            int initialCompletedFiles,
            long initialCompletedBytes,
            int initialDownloadedFiles,
            int initialSkippedFiles,
            int initialFailedFiles,
            long initialDownloadedBytes)
        {
            TotalFiles = totalFiles;
            TotalBytes = totalBytes;
            _completedFiles = initialCompletedFiles;
            _completedBytes = initialCompletedBytes;
            _downloadedFiles = initialDownloadedFiles;
            _skippedFiles = initialSkippedFiles;
            _failedFiles = initialFailedFiles;
            _downloadedBytes = initialDownloadedBytes;
        }

        public int TotalFiles { get; }

        public long TotalBytes { get; }

        public void Record(DownloadStatus status, long bytes)
        {
            lock (_gate)
            {
                _completedFiles++;
                _completedBytes += bytes;

                switch (status)
                {
                    case DownloadStatus.Downloaded:
                        _downloadedFiles++;
                        _downloadedBytes += bytes;
                        break;
                    case DownloadStatus.Skipped:
                        _skippedFiles++;
                        break;
                    default:
                        _failedFiles++;
                        break;
                }
            }
        }

        public DownloadSnapshot Snapshot()
        {
            lock (_gate)
            {
                var fraction = TotalBytes > 0
                    ? Math.Clamp((double)_completedBytes / TotalBytes, 0, 1)
                    : TotalFiles > 0
                        ? Math.Clamp((double)_completedFiles / TotalFiles, 0, 1)
                        : 1;

                return new DownloadSnapshot(
                    _completedFiles,
                    TotalFiles,
                    _completedBytes,
                    TotalBytes,
                    fraction,
                    _downloadedFiles,
                    _skippedFiles,
                    _failedFiles,
                    _downloadedBytes);
            }
        }
    }

    private sealed class ProgressReporter
    {
        private readonly IProgress<InstallProgress>? _progress;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private long _lastReportMs = -10_000;

        public ProgressReporter(IProgress<InstallProgress>? progress)
        {
            _progress = progress;
        }

        public void Report(
            InstallStage stage,
            string message,
            int completedFiles,
            int totalFiles,
            long completedBytes,
            long totalBytes,
            bool force = false)
        {
            if (_progress is null)
                return;

            var now = _clock.ElapsedMilliseconds;
            if (!force && now - Interlocked.Read(ref _lastReportMs) < 150)
                return;

            Interlocked.Exchange(ref _lastReportMs, now);

            var fraction = totalBytes > 0
                ? Math.Clamp((double)completedBytes / totalBytes, 0, 1)
                : totalFiles > 0
                    ? Math.Clamp((double)completedFiles / totalFiles, 0, 1)
                    : 0;

            try
            {
                _progress.Report(new InstallProgress
                {
                    Stage = stage,
                    Message = message,
                    Fraction = fraction,
                    CompletedFiles = completedFiles,
                    TotalFiles = totalFiles,
                    DownloadedBytes = completedBytes,
                    TotalBytes = totalBytes
                });
            }
            catch (Exception)
            {
                // 进度回调属于 UI 层；其异常不应中断下载。
            }
        }
    }

    private sealed class ManifestDto
    {
        public LatestDto? Latest { get; set; }

        public List<ManifestVersionDto>? Versions { get; set; }
    }

    private sealed class LatestDto
    {
        public string? Release { get; set; }

        public string? Snapshot { get; set; }
    }

    private sealed class ManifestVersionDto
    {
        public string? Id { get; set; }

        public string? Type { get; set; }

        public string? Url { get; set; }

        public DateTimeOffset ReleaseTime { get; set; }
    }
}
