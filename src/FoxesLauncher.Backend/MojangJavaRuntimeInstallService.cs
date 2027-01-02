using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// 下载 Minecraft 官方 Java 运行时（Mojang runtime manifest）并安装到启动器数据目录的 java 子目录。
/// 主版本映射到官方组件：8→jre-legacy、17→java-runtime-gamma、21→java-runtime-delta、25→java-runtime-epsilon。
/// 逐文件下载并校验 SHA1；只写入 data/java/&lt;component&gt;，不改动系统 Java；最后用本机探测验证安装结果。
/// </summary>
public sealed class MojangJavaRuntimeInstallService
{
    public const string RuntimeIndexUrl = "https://launchermeta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json";

    private const int MetadataTimeoutSeconds = 30;
    private const int FileTimeoutSeconds = 120;
    private const int OverallTimeoutSeconds = 600;
    private const int MaxParallelDownloads = 8;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IJavaRuntimeProvider _javaRuntimeProvider;
    private readonly IAppPaths _appPaths;
    private readonly ILogger<MojangJavaRuntimeInstallService> _logger;

    public MojangJavaRuntimeInstallService(
        IHttpClientFactory httpClientFactory,
        IJavaRuntimeProvider javaRuntimeProvider,
        IAppPaths appPaths,
        ILogger<MojangJavaRuntimeInstallService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _javaRuntimeProvider = javaRuntimeProvider;
        _appPaths = appPaths;
        _logger = logger;
    }

    public async Task<JavaInstallResult> InstallAsync(
        int requiredMajorVersion,
        IProgress<JavaInstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!LauncherRules.IsSupportedJavaDownloadMajor(requiredMajorVersion))
            return JavaInstallResult.Failure("目前只支持下载 Java 8、17、21 或 25 的 Minecraft 官方运行时。");

        var component = ComponentForMajor(requiredMajorVersion);
        var platformKey = ResolvePlatformKey();
        if (component is null || platformKey is null)
            return JavaInstallResult.Failure("当前操作系统或架构不在 Minecraft 官方 Java 运行时清单的支持范围内。");

        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
        var javaRoot = Path.Combine(_appPaths.DataDirectory, LauncherRules.ManagedJavaDirectoryName);
        var stagingRoot = Path.Combine(javaRoot, ".staging-" + Guid.NewGuid().ToString("N"));
        var targetDirectory = Path.Combine(javaRoot, component);
        using var overallCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        overallCts.CancelAfter(TimeSpan.FromSeconds(OverallTimeoutSeconds));
        var ct = overallCts.Token;

        try
        {
            Report(progress, 0, $"正在查询 Minecraft 官方 Java {requiredMajorVersion} 运行时信息…");
            var indexBytes = await FetchBytesAsync(client, RuntimeIndexUrl, MetadataTimeoutSeconds, ct).ConfigureAwait(false);
            var entry = ParseRuntimeEntry(indexBytes, platformKey, component);
            if (entry is null)
            {
                return JavaInstallResult.Failure(
                    $"Minecraft 官方运行时清单没有适用于当前平台的 Java {requiredMajorVersion}（{component}）。");
            }

            var manifestBytes = await FetchBytesAsync(client, entry.Value.ManifestUrl, MetadataTimeoutSeconds, ct).ConfigureAwait(false);
            var manifestSha1 = Convert.ToHexString(SHA1.HashData(manifestBytes)).ToLowerInvariant();
            if (!string.Equals(manifestSha1, entry.Value.ManifestSha1, StringComparison.OrdinalIgnoreCase))
                return JavaInstallResult.Failure("Java 运行时清单校验失败（SHA1 不匹配），已取消安装。");

            var files = ParseRuntimeFiles(manifestBytes);
            var fileEntries = files.Where(file => file.Kind == "file").ToList();
            if (fileEntries.Count == 0)
                return JavaInstallResult.Failure("Java 运行时清单中没有可下载的文件，已取消安装。");

            var executableName = OperatingSystem.IsWindows() ? "java.exe" : "java";
            if (!fileEntries.Any(file => string.Equals(file.Path, "bin/" + executableName, StringComparison.Ordinal)))
                return JavaInstallResult.Failure($"Java 运行时清单缺少 bin/{executableName}，已取消安装。");

            var totalBytes = fileEntries.Sum(file => file.Size);
            Directory.CreateDirectory(stagingRoot);

            foreach (var directory in files.Where(file => file.Kind == "directory"))
            {
                var path = ResolveUnderRoot(stagingRoot, directory.Path)
                           ?? throw new InvalidDataException("Java 运行时清单包含非法路径：" + directory.Path);
                Directory.CreateDirectory(path);
            }

            var downloadedBytes = 0L;
            var completedFiles = 0;
            var progressGate = new object();
            var lastReportTicks = 0L;

            void ReportFileCompleted(long size)
            {
                lock (progressGate)
                {
                    downloadedBytes += size;
                    completedFiles++;
                    var now = Environment.TickCount64;
                    if (now - lastReportTicks < 200 && completedFiles < fileEntries.Count)
                        return;
                    lastReportTicks = now;
                    var fraction = totalBytes > 0 ? Math.Clamp((double)downloadedBytes / totalBytes, 0, 1) : 1;
                    Report(
                        progress,
                        fraction * 0.85,
                        $"正在下载 Java {requiredMajorVersion} 运行时（{component}）：{fraction * 100:F0}%，文件 {completedFiles}/{fileEntries.Count}…");
                }
            }

            using var gate = new SemaphoreSlim(MaxParallelDownloads, MaxParallelDownloads);
            var downloadTasks = fileEntries.Select(async file =>
            {
                await gate.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    var destination = ResolveUnderRoot(stagingRoot, file.Path)
                                      ?? throw new InvalidDataException("Java 运行时清单包含非法路径：" + file.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    await DownloadFileAsync(client, file.Url!, destination, file.Sha1!, file.Size, FileTimeoutSeconds, ct).ConfigureAwait(false);
                    ReportFileCompleted(Math.Max(0, file.Size));
                }
                finally
                {
                    gate.Release();
                }
            }).ToList();
            await Task.WhenAll(downloadTasks).ConfigureAwait(false);

            if (!OperatingSystem.IsWindows())
            {
                foreach (var link in files.Where(file => file.Kind == "link"))
                {
                    var linkPath = ResolveUnderRoot(stagingRoot, link.Path)
                                   ?? throw new InvalidDataException("Java 运行时清单包含非法路径：" + link.Path);
                    if (string.IsNullOrEmpty(link.Target))
                        continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(linkPath)!);
                    File.CreateSymbolicLink(linkPath, link.Target);
                }

                foreach (var executable in files.Where(file => file.Kind == "file" && file.Executable))
                {
                    var executablePath = ResolveUnderRoot(stagingRoot, executable.Path)!;
                    if (!File.Exists(executablePath))
                        continue;
                    var mode = File.GetUnixFileMode(executablePath);
                    File.SetUnixFileMode(
                        executablePath,
                        mode | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
                }
            }

            Report(progress, 0.9, $"正在整理 Java {requiredMajorVersion} 运行时文件…");
            var backupDirectory = Path.Combine(javaRoot, ".backup-" + Guid.NewGuid().ToString("N"));
            var movedOldToBackup = false;
            var newInstalled = false;

            // 备份式替换：先把旧运行时移到隐藏备份目录（被占用时立即失败且不破坏旧目录），再移入新运行时；
            // 移动、探测失败或被用户取消时删除新目录并把旧目录移回，成功后删除备份。
            void RestorePreviousRuntime()
            {
                if (newInstalled && !TryDeleteDirectory(targetDirectory))
                {
                    var failedDirectory = Path.Combine(javaRoot, ".failed-" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        if (Directory.Exists(targetDirectory))
                            Directory.Move(targetDirectory, failedDirectory);
                        TryDeleteDirectory(failedDirectory);
                    }
                    catch (Exception moveException) when (moveException is IOException or UnauthorizedAccessException)
                    {
                        _logger.LogWarning(
                            "回滚 Minecraft 官方 Java 运行时新目录失败：{ErrorType}: {ErrorMessage}",
                            moveException.GetType().Name,
                            SensitiveDataRedactor.RedactAndTruncate(moveException.Message, 200));
                    }
                }

                if (movedOldToBackup && !Directory.Exists(targetDirectory) && Directory.Exists(backupDirectory))
                {
                    try
                    {
                        Directory.Move(backupDirectory, targetDirectory);
                    }
                    catch (Exception restoreException) when (restoreException is IOException or UnauthorizedAccessException)
                    {
                        _logger.LogWarning(
                            "还原 Minecraft 官方 Java 运行时旧目录失败：{ErrorType}: {ErrorMessage}",
                            restoreException.GetType().Name,
                            SensitiveDataRedactor.RedactAndTruncate(restoreException.Message, 200));
                    }
                }
                else if (movedOldToBackup && Directory.Exists(backupDirectory))
                {
                    _logger.LogWarning(
                        "还原 Minecraft 官方 Java 运行时旧目录失败：目标目录仍存在或被占用，旧运行时保留在备份目录 {BackupDirectory}",
                        backupDirectory);
                }
            }

            Directory.CreateDirectory(javaRoot);
            try
            {
                if (Directory.Exists(targetDirectory))
                {
                    Directory.Move(targetDirectory, backupDirectory);
                    movedOldToBackup = true;
                }
                Directory.Move(stagingRoot, targetDirectory);
                newInstalled = true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                RestorePreviousRuntime();
                return JavaInstallResult.Failure(
                    "无法写入 Java 安装目录（可能正被运行中的游戏占用，或没有权限）：" +
                    SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            }

            var installedExecutable = Path.Combine(targetDirectory, "bin", executableName);
            Report(progress, 0.95, "正在验证已安装的 Java 运行时…");
            JavaRuntime? probe;
            try
            {
                probe = await _javaRuntimeProvider.ProbeAsync(installedExecutable, ct).ConfigureAwait(false);
            }
            catch
            {
                RestorePreviousRuntime();
                throw;
            }

            if (probe is null)
            {
                RestorePreviousRuntime();
                return JavaInstallResult.Failure("Java 运行时文件已下载，但无法启动验证其可执行文件：" + installedExecutable);
            }

            TryDeleteDirectory(backupDirectory);

            Report(progress, 1, $"Java {probe.MajorVersion} 运行时已安装：{installedExecutable}");
            _logger.LogInformation(
                "已安装 Minecraft 官方 Java 运行时：{Component}，{FileCount} 个文件，{Bytes} 字节，探测到版本 {Major}",
                component,
                fileEntries.Count,
                totalBytes,
                probe.MajorVersion);
            return JavaInstallResult.Success(installedExecutable, probe.MajorVersion, probe.DisplayName, totalBytes, fileEntries.Count);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return JavaInstallResult.Failure("下载 Java 运行时超时或连接中断，请检查网络后重试。");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            _logger.LogWarning(
                "下载 Java {Major} 运行时失败：{ErrorType}: {ErrorMessage}",
                requiredMajorVersion,
                exception.GetType().Name,
                SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300));
            return JavaInstallResult.Failure("下载 Java 运行时失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300));
        }
        finally
        {
            TryDeleteDirectory(stagingRoot);
        }
    }

    /// <summary>主版本到 Minecraft 官方运行时组件的映射。</summary>
    internal static string? ComponentForMajor(int majorVersion) => majorVersion switch
    {
        8 => "jre-legacy",
        17 => "java-runtime-gamma",
        21 => "java-runtime-delta",
        25 => "java-runtime-epsilon",
        _ => null
    };

    /// <summary>当前操作系统与架构在官方运行时清单中的平台键；不支持时返回 null。</summary>
    internal static string? ResolvePlatformKey()
    {
        var architecture = RuntimeInformation.ProcessArchitecture;
        if (OperatingSystem.IsWindows())
        {
            return architecture switch
            {
                Architecture.X64 => "windows-x64",
                Architecture.X86 => "windows-x86",
                Architecture.Arm64 => "windows-arm64",
                _ => null
            };
        }

        if (OperatingSystem.IsMacOS())
        {
            return architecture switch
            {
                Architecture.X64 => "mac-os",
                Architecture.Arm64 => "mac-os-arm64",
                _ => null
            };
        }

        if (OperatingSystem.IsLinux())
        {
            return architecture switch
            {
                Architecture.X64 => "linux",
                Architecture.X86 => "linux-i386",
                _ => null
            };
        }

        return null;
    }

    internal static (string ManifestUrl, string ManifestSha1)? ParseRuntimeEntry(
        byte[] indexBytes,
        string platformKey,
        string component)
    {
        using var document = JsonDocument.Parse(indexBytes);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty(platformKey, out var platform) || platform.ValueKind != JsonValueKind.Object ||
            !platform.TryGetProperty(component, out var components) || components.ValueKind != JsonValueKind.Array ||
            components.GetArrayLength() == 0)
        {
            return null;
        }

        var first = components[0];
        if (first.ValueKind != JsonValueKind.Object)
            return null;

        if (first.TryGetProperty("version", out var version) &&
            version.ValueKind == JsonValueKind.Object &&
            version.TryGetProperty("name", out var name) &&
            name.ValueKind == JsonValueKind.String &&
            string.IsNullOrWhiteSpace(name.GetString()))
        {
            return null;
        }

        if (!first.TryGetProperty("manifest", out var manifest) || manifest.ValueKind != JsonValueKind.Object)
            return null;

        var url = manifest.TryGetProperty("url", out var urlElement) && urlElement.ValueKind == JsonValueKind.String
            ? urlElement.GetString()
            : null;
        var sha1 = manifest.TryGetProperty("sha1", out var shaElement) && shaElement.ValueKind == JsonValueKind.String
            ? shaElement.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(sha1))
            return null;

        return (url!, sha1!.ToLowerInvariant());
    }

    private sealed record RuntimeFile(
        string Path,
        string? Url,
        string? Sha1,
        long Size,
        bool Executable,
        string Kind,
        string? Target);

    private static List<RuntimeFile> ParseRuntimeFiles(byte[] manifestBytes)
    {
        using var document = JsonDocument.Parse(manifestBytes);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("files", out var filesElement) || filesElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Java 运行时清单缺少 files。");
        }

        var result = new List<RuntimeFile>();
        foreach (var property in filesElement.EnumerateObject())
        {
            var entry = property.Value;
            if (entry.ValueKind != JsonValueKind.Object)
                continue;

            var kind = entry.TryGetProperty("type", out var typeElement) && typeElement.ValueKind == JsonValueKind.String
                ? typeElement.GetString()
                : null;
            switch (kind)
            {
                case "directory":
                    result.Add(new RuntimeFile(property.Name, null, null, 0, false, "directory", null));
                    break;
                case "link":
                    var target = entry.TryGetProperty("target", out var targetElement) && targetElement.ValueKind == JsonValueKind.String
                        ? targetElement.GetString()
                        : null;
                    result.Add(new RuntimeFile(property.Name, null, null, 0, false, "link", target));
                    break;
                case "file":
                    if (!entry.TryGetProperty("downloads", out var downloads) || downloads.ValueKind != JsonValueKind.Object ||
                        !downloads.TryGetProperty("raw", out var raw) || raw.ValueKind != JsonValueKind.Object)
                    {
                        throw new InvalidDataException("Java 运行时清单缺少文件下载信息：" + property.Name);
                    }

                    var url = raw.TryGetProperty("url", out var urlElement) && urlElement.ValueKind == JsonValueKind.String
                        ? urlElement.GetString()
                        : null;
                    var sha1 = raw.TryGetProperty("sha1", out var shaElement) && shaElement.ValueKind == JsonValueKind.String
                        ? shaElement.GetString()
                        : null;
                    var size = raw.TryGetProperty("size", out var sizeElement) &&
                               sizeElement.ValueKind == JsonValueKind.Number &&
                               sizeElement.TryGetInt64(out var parsedSize)
                        ? parsedSize
                        : 0;
                    var executable = entry.TryGetProperty("executable", out var executableElement) &&
                                     executableElement.ValueKind == JsonValueKind.True;
                    if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(sha1))
                        throw new InvalidDataException("Java 运行时清单的文件下载信息不完整：" + property.Name);

                    result.Add(new RuntimeFile(property.Name, url!, sha1!.ToLowerInvariant(), size, executable, "file", null));
                    break;
            }
        }

        return result;
    }

    private static async Task<byte[]> FetchBytesAsync(
        HttpClient client,
        string url,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        using var response = await client
            .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new HttpRequestException("资源不存在（HTTP 404）。", null, HttpStatusCode.NotFound);

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(timeoutCts.Token).ConfigureAwait(false);
    }

    private static async Task DownloadFileAsync(
        HttpClient client,
        string url,
        string destination,
        string expectedSha1,
        long expectedSize,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        using var response = await client
            .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
            .ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new HttpRequestException("资源不存在（HTTP 404）。", null, HttpStatusCode.NotFound);

        response.EnsureSuccessStatusCode();

        var tempPath = destination + ".foxes-tmp";
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        long total = 0;
        try
        {
            await using (var input = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false))
            {
                await using var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                var buffer = new byte[81920];
                int read;
                while ((read = await input.ReadAsync(buffer, timeoutCts.Token).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), timeoutCts.Token).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, read);
                    total += read;
                }
            }

            var actualSha1 = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            if (!string.Equals(actualSha1, expectedSha1, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("运行时文件 SHA1 不匹配：" + Path.GetFileName(destination));
            if (expectedSize > 0 && total != expectedSize)
                throw new InvalidDataException("运行时文件大小不匹配：" + Path.GetFileName(destination));

            File.Move(tempPath, destination, overwrite: true);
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

    private static bool TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 清理失败不覆盖主结果。
            return false;
        }
    }

    private static void Report(IProgress<JavaInstallProgress>? progress, double fraction, string message)
    {
        try
        {
            progress?.Report(new JavaInstallProgress(Math.Clamp(fraction, 0, 1), message));
        }
        catch (Exception)
        {
            // 进度回调属于 UI 层；其异常不应中断安装。
        }
    }
}
