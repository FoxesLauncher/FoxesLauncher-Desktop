using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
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
/// 从 Adoptium API 下载 Eclipse Temurin JRE（单归档 zip / tar.gz）并安装到启动器数据目录的 java 子目录。
/// 校验归档大小与 SHA-256；解压时限制条目数/总大小、要求单一顶级目录并拒绝越界路径；
/// 安装到 &lt;data&gt;/java/adoptium-&lt;主版本&gt;，最后用本机探测验证可执行文件。
/// </summary>
public sealed class AdoptiumJavaRuntimeInstallService
{
    public const string ApiBaseUrl = "https://api.adoptium.net/v3/assets/latest";

    internal const int MetadataTimeoutSeconds = 30;
    internal const int DownloadTimeoutSeconds = 300;
    internal const int OverallTimeoutSeconds = 900;
    internal const long MaxArchiveBytes = 300L * 1024 * 1024;
    internal const long MaxExtractedBytes = 1024L * 1024 * 1024;
    internal const int MaxArchiveEntries = 20000;
    internal const int MaxMetadataBytes = 5 * 1024 * 1024;

    private const UnixFileMode DefaultFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode DefaultDirectoryMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IJavaRuntimeProvider _javaRuntimeProvider;
    private readonly IAppPaths _appPaths;
    private readonly ILogger<AdoptiumJavaRuntimeInstallService> _logger;

    public AdoptiumJavaRuntimeInstallService(
        IHttpClientFactory httpClientFactory,
        IJavaRuntimeProvider javaRuntimeProvider,
        IAppPaths appPaths,
        ILogger<AdoptiumJavaRuntimeInstallService> logger)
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
            return JavaInstallResult.Failure("目前只支持下载 Java 8、17、21 或 25 的 Adoptium Temurin 运行时。");

        if (!TryResolvePlatform(out var os, out var architecture))
            return JavaInstallResult.Failure("当前操作系统或架构不在 Adoptium Temurin 运行时的支持范围内。");

        var apiUrl = BuildApiUrl(requiredMajorVersion, os, architecture);
        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
        var javaRoot = Path.Combine(_appPaths.DataDirectory, LauncherRules.ManagedJavaDirectoryName);
        var targetDirectory = Path.Combine(javaRoot, "adoptium-" + requiredMajorVersion);
        var stagingRoot = Path.Combine(javaRoot, ".staging-" + Guid.NewGuid().ToString("N"));
        var archiveBasePath = Path.Combine(javaRoot, ".adoptium-" + Guid.NewGuid().ToString("N"));
        var archivePath = archiveBasePath;
        using var overallCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        overallCts.CancelAfter(TimeSpan.FromSeconds(OverallTimeoutSeconds));
        var ct = overallCts.Token;

        try
        {
            Report(progress, 0, $"正在查询 Adoptium Temurin Java {requiredMajorVersion} 运行时信息…");
            var metadataBytes = await FetchMetadataBytesAsync(client, apiUrl, MetadataTimeoutSeconds, MaxMetadataBytes, ct).ConfigureAwait(false);
            var package = ParsePackage(metadataBytes, requiredMajorVersion);
            if (package is null)
                return JavaInstallResult.Failure("Adoptium 没有返回适用于当前平台的 Java " + requiredMajorVersion + " 运行时（" + os + "/" + architecture + "）。");

            var archiveSuffix = ResolveArchiveSuffix(package.FileName);
            if (archiveSuffix is null)
                return JavaInstallResult.Failure("Adoptium Temurin 运行时归档格式不受支持：" + package.FileName);
            archivePath = archiveBasePath + archiveSuffix;
            Directory.CreateDirectory(javaRoot);

            Report(progress, 0.01, $"正在下载 Adoptium Temurin Java {requiredMajorVersion} 运行时（{package.VersionLabel}）：0%（0.0/{Megabytes(package.Size)} MB）…");
            var downloaded = await DownloadArchiveAsync(client, package, archivePath, requiredMajorVersion, progress, ct).ConfigureAwait(false);
            if (downloaded.Bytes != package.Size)
                return JavaInstallResult.Failure($"Adoptium Temurin 运行时归档大小不匹配（预期 {package.Size} 字节，实际 {downloaded.Bytes} 字节），已取消安装。");
            if (!string.Equals(downloaded.Sha256, package.ChecksumSha256, StringComparison.OrdinalIgnoreCase))
                return JavaInstallResult.Failure("Adoptium Temurin 运行时归档 SHA-256 不匹配，已取消安装。");

            Report(progress, 0.86, $"正在解压 Adoptium Temurin Java {requiredMajorVersion} 运行时…");
            var fileCount = archiveSuffix == ".zip"
                ? ExtractZip(archivePath, stagingRoot, ct)
                : ExtractTarGz(archivePath, stagingRoot, ct);

            var stagingExecutable = FindExecutablePath(stagingRoot);
            if (stagingExecutable is null)
            {
                return JavaInstallResult.Failure(
                    "Adoptium Temurin 运行时归档缺少可执行文件 bin/" + (OperatingSystem.IsWindows() ? "java.exe" : "java") + "（macOS 为 Contents/Home/bin/java）。");
            }

            var executableRelative = Path.GetRelativePath(stagingRoot, stagingExecutable);
            var backupDirectory = Path.Combine(javaRoot, ".backup-" + Guid.NewGuid().ToString("N"));
            var movedOldToBackup = false;
            var newInstalled = false;

            // 备份式替换：先把旧运行时移到隐藏备份目录（被占用时立即失败且不破坏旧目录），
            // 再移入新运行时；移动或探测失败时删除新目录并把旧目录移回。成功后删除备份。
            void RestorePreviousRuntime()
            {
                // 删除新目录失败（例如被取消的探测进程仍占用文件）时先尝试改名隔离，再还原旧目录；
                // 还原失败时保留隐藏备份并记录警告，避免把旧运行时留在无人知晓的状态。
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
                            "回滚 Adoptium Temurin 运行时新目录失败：{ErrorType}: {ErrorMessage}",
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
                            "还原 Adoptium Temurin 运行时旧目录失败：{ErrorType}: {ErrorMessage}",
                            restoreException.GetType().Name,
                            SensitiveDataRedactor.RedactAndTruncate(restoreException.Message, 200));
                    }
                }
                else if (movedOldToBackup && Directory.Exists(backupDirectory))
                {
                    _logger.LogWarning(
                        "还原 Adoptium Temurin 运行时旧目录失败：目标目录仍存在或被占用，旧运行时保留在备份目录 {BackupDirectory}",
                        backupDirectory);
                }
            }

            Report(progress, 0.93, $"正在整理 Java {requiredMajorVersion} 运行时文件…");
            try
            {
                Directory.CreateDirectory(javaRoot);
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

            var installedExecutable = Path.Combine(targetDirectory, executableRelative);
            Report(progress, 0.96, "正在验证已安装的 Java 运行时…");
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
                "已安装 Adoptium Temurin Java 运行时：adoptium-{Major}（{Version}），{FileCount} 个文件，归档 {Bytes} 字节，探测到版本 {ProbeMajor}",
                requiredMajorVersion,
                package.VersionLabel,
                fileCount,
                package.Size,
                probe.MajorVersion);
            return JavaInstallResult.Success(installedExecutable, probe.MajorVersion, probe.DisplayName, package.Size, fileCount);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return JavaInstallResult.Failure("下载 Adoptium Java 运行时超时或连接中断，请检查网络后重试。");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            _logger.LogWarning(
                "下载 Adoptium Java {Major} 运行时失败：{ErrorType}: {ErrorMessage}",
                requiredMajorVersion,
                exception.GetType().Name,
                SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300));
            return JavaInstallResult.Failure("下载 Adoptium Java 运行时失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300));
        }
        finally
        {
            TryDeleteDirectory(stagingRoot);
            TryDeleteFile(archivePath);
        }
    }

    internal sealed record AdoptiumPackage(string Link, string ChecksumSha256, long Size, string FileName, string VersionLabel);

    /// <summary>当前操作系统与 CPU 架构在 Adoptium API 中的 os / architecture 取值；不支持时返回 false。</summary>
    internal static bool TryResolvePlatform(out string os, out string architecture)
    {
        os = OperatingSystem.IsWindows() ? "windows"
            : OperatingSystem.IsMacOS() ? "mac"
            : OperatingSystem.IsLinux() ? "linux"
            : string.Empty;
        architecture = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "aarch64",
            Architecture.X86 => "x86",
            _ => string.Empty
        };
        return os.Length > 0 && architecture.Length > 0;
    }

    internal static string BuildApiUrl(int majorVersion, string os, string architecture) =>
        $"{ApiBaseUrl}/{majorVersion}/hotspot?architecture={Uri.EscapeDataString(architecture)}&image_type=jre&os={Uri.EscapeDataString(os)}&vendor=eclipse";

    /// <summary>解析 Adoptium 最新资产响应：取第一个 JRE 包，要求 HTTPS GitHub adoptium 发布链接、64 位十六进制 SHA-256 与有效大小。</summary>
    internal static AdoptiumPackage? ParsePackage(byte[] metadataBytes, int expectedMajor)
    {
        using var document = JsonDocument.Parse(metadataBytes);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var item in root.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
                continue;
            if (item.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.Object &&
                version.TryGetProperty("major", out var majorElement) && majorElement.ValueKind == JsonValueKind.Number &&
                majorElement.TryGetInt32(out var major) && major != expectedMajor)
            {
                continue;
            }

            if (!item.TryGetProperty("binary", out var binary) || binary.ValueKind != JsonValueKind.Object)
                continue;
            if (binary.TryGetProperty("image_type", out var imageType) && imageType.ValueKind == JsonValueKind.String &&
                !string.Equals(imageType.GetString(), "jre", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!binary.TryGetProperty("package", out var package) || package.ValueKind != JsonValueKind.Object)
                continue;
            var link = package.TryGetProperty("link", out var linkElement) && linkElement.ValueKind == JsonValueKind.String ? linkElement.GetString() : null;
            var checksum = package.TryGetProperty("checksum", out var checksumElement) && checksumElement.ValueKind == JsonValueKind.String ? checksumElement.GetString() : null;
            var fileName = package.TryGetProperty("name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String ? nameElement.GetString() : null;
            var size = package.TryGetProperty("size", out var sizeElement) && sizeElement.ValueKind == JsonValueKind.Number && sizeElement.TryGetInt64(out var parsedSize) ? parsedSize : 0;
            if (string.IsNullOrWhiteSpace(link) || string.IsNullOrWhiteSpace(checksum) || string.IsNullOrWhiteSpace(fileName))
                continue;
            if (size <= 0 || size > MaxArchiveBytes)
                continue;
            if (checksum!.Length != 64 || !checksum.All(Uri.IsHexDigit))
                continue;
            if (!IsAllowedPackageLink(link!))
                continue;

            var versionLabel = item.TryGetProperty("release_name", out var releaseName) && releaseName.ValueKind == JsonValueKind.String &&
                               !string.IsNullOrWhiteSpace(releaseName.GetString())
                ? releaseName.GetString()!
                : expectedMajor.ToString(CultureInfo.InvariantCulture);
            return new AdoptiumPackage(link!, checksum.ToLowerInvariant(), size, fileName!, versionLabel);
        }

        return null;
    }

    private static bool IsAllowedPackageLink(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri))
            return false;
        return uri.Scheme == Uri.UriSchemeHttps &&
               string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) &&
               uri.AbsolutePath.StartsWith("/adoptium/", StringComparison.OrdinalIgnoreCase);
    }

    internal static string? ResolveArchiveSuffix(string fileName)
    {
        if (fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return ".zip";
        if (fileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
            return ".tar.gz";
        if (fileName.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase))
            return ".tgz";
        return null;
    }

    private static async Task<byte[]> FetchMetadataBytesAsync(HttpClient client, string url, int timeoutSeconds, int maxBytes, CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new HttpRequestException("资源不存在（HTTP 404）。", null, HttpStatusCode.NotFound);
        response.EnsureSuccessStatusCode();
        await using var input = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await input.ReadAsync(chunk, timeoutCts.Token).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maxBytes)
                throw new InvalidDataException("Adoptium 元数据过大。");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private static async Task<(long Bytes, string Sha256)> DownloadArchiveAsync(
        HttpClient client,
        AdoptiumPackage package,
        string destination,
        int majorVersion,
        IProgress<JavaInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(DownloadTimeoutSeconds));
        var token = timeoutCts.Token;
        using var response = await client.GetAsync(package.Link, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new HttpRequestException("资源不存在（HTTP 404）。", null, HttpStatusCode.NotFound);
        response.EnsureSuccessStatusCode();

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total = 0;
        var lastReportTicks = 0L;
        await using (var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
        await using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                hash.AppendData(buffer, 0, read);
                total += read;
                if (total > MaxArchiveBytes)
                    throw new InvalidDataException("Adoptium 运行时归档超过大小上限。");
                var now = Environment.TickCount64;
                if (now - lastReportTicks >= 250)
                {
                    lastReportTicks = now;
                    var fraction = package.Size > 0 ? Math.Clamp((double)total / package.Size, 0, 1) : 0;
                    Report(
                        progress,
                        0.02 + fraction * 0.83,
                        $"正在下载 Adoptium Temurin Java {majorVersion} 运行时（{package.VersionLabel}）：{fraction * 100:F0}%（{Megabytes(total)}/{Megabytes(package.Size)} MB）…");
                }
            }
        }

        Report(progress, 0.85, $"已下载 Adoptium Temurin Java {majorVersion} 运行时归档（{Megabytes(total)} MB），正在校验…");
        return (total, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
    }

    private static int ExtractZip(string archivePath, string destination, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destination);
        using var archive = ZipFile.OpenRead(archivePath);
        if (archive.Entries.Count > MaxArchiveEntries)
            throw new InvalidDataException("Adoptium 运行时归档条目过多。");
        string? topLevel = null;
        var fileCount = 0;
        long totalBytes = 0;
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var isDirectory = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');
            var relative = NormalizeArchivePath(entry.FullName, ref topLevel, isDirectory);
            if (relative.Length == 0)
                continue;
            if (IsZipSymbolicLink(entry))
                throw new InvalidDataException("Adoptium 运行时归档包含不支持的符号链接：" + entry.FullName);
            var fullPath = ResolveUnderRoot(destination, relative) ?? throw new InvalidDataException("Adoptium 运行时归档包含非法路径：" + entry.FullName);
            if (isDirectory)
            {
                Directory.CreateDirectory(fullPath);
                TrySetUnixMode(fullPath, DefaultDirectoryMode, isDirectory: true);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            using (var input = entry.Open())
            using (var output = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: false))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    totalBytes += read;
                    if (totalBytes > MaxExtractedBytes)
                        throw new InvalidDataException("Adoptium 运行时解压后大小超过上限。");
                    output.Write(buffer, 0, read);
                }
            }
            TrySetUnixMode(fullPath, DefaultFileMode, isDirectory: false);
            fileCount++;
        }
        return fileCount;
    }

    private static bool IsZipSymbolicLink(ZipArchiveEntry entry) =>
        ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000;

    private static int ExtractTarGz(string archivePath, string destination, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destination);
        string? topLevel = null;
        var fileCount = 0;
        var entryCount = 0;
        long totalBytes = 0;
        using var file = File.OpenRead(archivePath);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new TarReader(gzip);
        TarEntry? entry;
        while ((entry = reader.GetNextEntry()) is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            entryCount++;
            if (entryCount > MaxArchiveEntries)
                throw new InvalidDataException("Adoptium 运行时归档条目过多。");
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.ContiguousFile or TarEntryType.Directory or TarEntryType.SymbolicLink))
                continue;
            var isDirectory = entry.EntryType == TarEntryType.Directory;
            var relative = NormalizeArchivePath(entry.Name, ref topLevel, isDirectory);
            if (relative.Length == 0)
                continue;
            var fullPath = ResolveUnderRoot(destination, relative) ?? throw new InvalidDataException("Adoptium 运行时归档包含非法路径：" + entry.Name);
            if (isDirectory)
            {
                Directory.CreateDirectory(fullPath);
                TrySetUnixMode(fullPath, entry.Mode, isDirectory: true);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            if (entry.EntryType == TarEntryType.SymbolicLink)
            {
                var linkTarget = (entry.LinkName ?? string.Empty).Replace('\\', '/');
                if (string.IsNullOrWhiteSpace(linkTarget) || linkTarget.StartsWith('/') || Path.IsPathRooted(linkTarget))
                    throw new InvalidDataException("Adoptium 运行时归档包含非法符号链接：" + entry.Name);
                var linkDirectory = Path.GetDirectoryName(fullPath)!;
                var rootPrefix = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                var resolvedTarget = Path.GetFullPath(Path.Combine(linkDirectory, linkTarget));
                if (!resolvedTarget.StartsWith(rootPrefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    throw new InvalidDataException("Adoptium 运行时归档的符号链接越界：" + entry.Name);
                if (OperatingSystem.IsWindows())
                    continue;
                File.CreateSymbolicLink(fullPath, linkTarget);
                fileCount++;
                continue;
            }
            if (entry.Length > 0 && totalBytes + entry.Length > MaxExtractedBytes)
                throw new InvalidDataException("Adoptium 运行时解压后大小超过上限。");
            entry.ExtractToFile(fullPath, overwrite: true);
            totalBytes += new FileInfo(fullPath).Length;
            if (totalBytes > MaxExtractedBytes)
                throw new InvalidDataException("Adoptium 运行时解压后大小超过上限。");
            TrySetUnixMode(fullPath, entry.Mode, isDirectory: false);
            fileCount++;
        }
        return fileCount;
    }

    private static string NormalizeArchivePath(string entryName, ref string? topLevel, bool isDirectory)
    {
        if (string.IsNullOrWhiteSpace(entryName))
            throw new InvalidDataException("Adoptium 运行时归档包含空路径。");
        var name = entryName.Replace('\\', '/');
        if (name.StartsWith('/') || name.Contains(':'))
            throw new InvalidDataException("Adoptium 运行时归档包含非法路径：" + entryName);
        var trimmed = name.TrimEnd('/');
        if (trimmed.Length == 0)
            throw new InvalidDataException("Adoptium 运行时归档包含非法路径：" + entryName);
        var slash = trimmed.IndexOf('/');
        if (slash < 0)
        {
            if (!isDirectory)
                throw new InvalidDataException("Adoptium 运行时归档条目缺少顶级目录：" + entryName);
            if (topLevel is null)
                topLevel = trimmed;
            else if (!string.Equals(topLevel, trimmed, StringComparison.Ordinal))
                throw new InvalidDataException("Adoptium 运行时归档包含多个顶级目录：" + trimmed);
            return string.Empty;
        }
        if (slash == 0)
            throw new InvalidDataException("Adoptium 运行时归档包含非法路径：" + entryName);
        var top = trimmed[..slash];
        if (top is "." or "..")
            throw new InvalidDataException("Adoptium 运行时归档包含非法路径：" + entryName);
        if (topLevel is null)
            topLevel = top;
        else if (!string.Equals(topLevel, top, StringComparison.Ordinal))
            throw new InvalidDataException("Adoptium 运行时归档包含多个顶级目录：" + top);
        var relative = trimmed[(slash + 1)..];
        if (relative.Length == 0)
        {
            if (isDirectory)
                return string.Empty;
            throw new InvalidDataException("Adoptium 运行时归档包含非法路径：" + entryName);
        }
        return relative;
    }

    private static void TrySetUnixMode(string path, UnixFileMode mode, bool isDirectory)
    {
        if (OperatingSystem.IsWindows())
            return;
        var permissions = mode & (UnixFileMode)0x1FF;
        var isJavaExecutable = !isDirectory && Path.GetFileName(path) == "java" && Path.GetFileName(Path.GetDirectoryName(path)) == "bin";
        if (isJavaExecutable)
        {
            if (permissions == 0)
                permissions = DefaultFileMode;
            permissions |= UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        }
        if (permissions == 0)
            return;
        try
        {
            File.SetUnixFileMode(path, permissions);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 权限设置失败不阻断安装；后续探测会验证可执行文件是否真的可运行。
        }
    }

    /// <summary>安装目录内可执行文件路径：Windows/Linux 为 bin/java(.exe)，macOS 归档为 Contents/Home/bin/java。</summary>
    internal static string? FindExecutablePath(string root)
    {
        var executableName = OperatingSystem.IsWindows() ? "java.exe" : "java";
        var candidates = new[]
        {
            Path.Combine(root, "bin", executableName),
            Path.Combine(root, "Contents", "Home", "bin", executableName)
        };
        return candidates.FirstOrDefault(File.Exists);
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

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 清理失败不覆盖主结果。
        }
    }

    private static string Megabytes(long bytes) => (bytes / 1048576d).ToString("F1", CultureInfo.InvariantCulture);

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
