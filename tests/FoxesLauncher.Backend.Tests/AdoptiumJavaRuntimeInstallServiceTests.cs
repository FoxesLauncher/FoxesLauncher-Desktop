using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class AdoptiumJavaRuntimeInstallServiceTests
{
    private const int Major = 21;
    private static readonly string Os = ResolveOs();
    private static readonly string Architecture = ResolveArchitecture();
    private static readonly string ExecutableName = OperatingSystem.IsWindows() ? "java.exe" : "java";

    private static string ResolveOs()
    {
        if (!AdoptiumJavaRuntimeInstallService.TryResolvePlatform(out var os, out _))
            throw new InvalidOperationException("测试平台不受支持");
        return os;
    }

    private static string ResolveArchitecture()
    {
        if (!AdoptiumJavaRuntimeInstallService.TryResolvePlatform(out _, out var architecture))
            throw new InvalidOperationException("测试平台不受支持");
        return architecture;
    }

    private static string ApiUrl(int major = Major) => AdoptiumJavaRuntimeInstallService.BuildApiUrl(major, Os, Architecture);

    [Fact]
    public void BuildApiUrl_UsesExpectedEndpointAndQuery()
    {
        Assert.Equal(
            "https://api.adoptium.net/v3/assets/latest/21/hotspot?architecture=x64&image_type=jre&os=windows&vendor=eclipse",
            AdoptiumJavaRuntimeInstallService.BuildApiUrl(21, "windows", "x64"));
    }

    [Fact]
    public void ResolveArchiveSuffix_RecognizesZipAndTarGzOnly()
    {
        Assert.Equal(".zip", AdoptiumJavaRuntimeInstallService.ResolveArchiveSuffix("OpenJDK21U-jre_x64_windows_hotspot_21.0.13.1_2.zip"));
        Assert.Equal(".zip", AdoptiumJavaRuntimeInstallService.ResolveArchiveSuffix("A.ZIP"));
        Assert.Equal(".tar.gz", AdoptiumJavaRuntimeInstallService.ResolveArchiveSuffix("OpenJDK21U-jre_x64_linux_hotspot_21.0.13.1_2.tar.gz"));
        Assert.Equal(".tgz", AdoptiumJavaRuntimeInstallService.ResolveArchiveSuffix("a.tgz"));
        Assert.Null(AdoptiumJavaRuntimeInstallService.ResolveArchiveSuffix("OpenJDK21U-jre_x64_windows_hotspot_21.0.13.1_2.msi"));
        Assert.Null(AdoptiumJavaRuntimeInstallService.ResolveArchiveSuffix("OpenJDK21U-jre_x64_windows_hotspot_21.0.13.1_2.exe"));
    }

    [Fact]
    public void ParsePackage_PicksJreEntryAndRejectsUntrustedOrIncompleteMetadata()
    {
        var link = "https://github.com/adoptium/temurin21-binaries/releases/download/jdk-21.0.13.1%2B2/OpenJDK21U-jre_x64_windows_hotspot_21.0.13.1_2.zip";
        var good = PackageJson(link, new string('a', 64), 1024, "jdk.zip", imageType: "jre");
        var jdk = PackageJson("https://github.com/adoptium/temurin21-binaries/releases/download/x/OpenJDK21U-jdk.zip", new string('b', 64), 2048, "jdk.zip", imageType: "jdk");
        var otherMajor = PackageJson(link, new string('c', 64), 1024, "jdk.zip", imageType: "jre", major: 17);
        var metadata = "[" + jdk.Trim('[', ']') + "," + otherMajor.Trim('[', ']') + "," + good.Trim('[', ']') + "]";

        var parsed = AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes(metadata), Major);

        Assert.NotNull(parsed);
        Assert.Equal(link, parsed!.Link);
        Assert.Equal(new string('a', 64), parsed.ChecksumSha256);
        Assert.Equal(1024, parsed.Size);
        Assert.Equal("jdk.zip", parsed.FileName);
        Assert.Equal("jdk-21.0.13.1+2", parsed.VersionLabel);

        // 非 GitHub adoptium 发布链接（不可信主机 / 非 HTTPS / 非 adoptium 路径）一律拒绝。
        Assert.Null(AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes(PackageJson("https://evil.example/adoptium/x.zip", new string('d', 64), 1024, "x.zip")), Major));
        Assert.Null(AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes(PackageJson("http://github.com/adoptium/x.zip", new string('d', 64), 1024, "x.zip")), Major));
        Assert.Null(AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes(PackageJson("https://github.com/other/x.zip", new string('d', 64), 1024, "x.zip")), Major));
        // 校验和格式、大小与数组结构不合法时拒绝。
        Assert.Null(AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes(PackageJson(link, "not-hex", 1024, "x.zip")), Major));
        Assert.Null(AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes(PackageJson(link, new string('d', 64), 0, "x.zip")), Major));
        Assert.Null(AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes(PackageJson(link, new string('d', 64), 1024, "x.zip", imageType: "jdk")), Major));
        Assert.Null(AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes(PackageJson("https://github.com@evil.example/adoptium/x.zip", new string('d', 64), 1024, "x.zip")), Major));
        Assert.Null(AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes(PackageJson("https://github.com.evil.example/adoptium/x.zip", new string('d', 64), 1024, "x.zip")), Major));
        Assert.Null(AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes(PackageJson("https://github.com/adoptium-evil/x.zip", new string('d', 64), 1024, "x.zip")), Major));
        Assert.Null(AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes(PackageJson(link, new string('d', 64), AdoptiumJavaRuntimeInstallService.MaxArchiveBytes + 1, "x.zip")), Major));
        var upper = AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes(PackageJson(link, new string('A', 64), 1024, "x.zip")), Major);
        Assert.NotNull(upper);
        Assert.Equal(new string('a', 64), upper!.ChecksumSha256);
        Assert.Null(AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes("{}"), Major));
        Assert.Null(AdoptiumJavaRuntimeInstallService.ParsePackage(Encoding.UTF8.GetBytes("[]"), Major));
    }

    [Fact]
    public void FindExecutablePath_FindsMacBundleLayout()
    {
        using var temp = new TempDirectory();
        var macRoot = Path.Combine(temp.Path, "mac-jre");
        var macExecutable = Path.Combine(macRoot, "Contents", "Home", "bin", ExecutableName);
        Directory.CreateDirectory(Path.GetDirectoryName(macExecutable)!);
        File.WriteAllText(macExecutable, "stub");

        Assert.Equal(macExecutable, AdoptiumJavaRuntimeInstallService.FindExecutablePath(macRoot));
    }

    [Fact]
    public async Task InstallAsync_Zip_DownloadsVerifiesExtractsReplacesAndProbes()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip);
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");
        var targetDirectory = Path.Combine(javaRoot, "adoptium-21");
        Directory.CreateDirectory(targetDirectory);
        await File.WriteAllTextAsync(Path.Combine(targetDirectory, "old.txt"), "stale");

        var progress = new RecordingProgress<JavaInstallProgress>();
        var result = await context.Service.InstallAsync(Major, progress);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(Major, result.MajorVersion);
        Assert.Equal(fixture.ArchiveBytes.Length, result.DownloadedBytes);
        Assert.Equal(fixture.Files.Count, result.FileCount);
        var expectedExecutable = Path.Combine(targetDirectory, "bin", ExecutableName);
        Assert.Equal(expectedExecutable, result.ExecutablePath);
        if (!OperatingSystem.IsWindows())
            Assert.True((File.GetUnixFileMode(expectedExecutable) & UnixFileMode.UserExecute) != 0, "zip 解压后 bin/java 应可执行");
        Assert.Equal([expectedExecutable], context.Java.ProbeRequests);
        Assert.NotNull(result.DisplayName);

        foreach (var pair in fixture.Files)
        {
            var localPath = Path.Combine(targetDirectory, pair.Key.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(localPath), "missing " + pair.Key);
            Assert.Equal(pair.Value, await File.ReadAllBytesAsync(localPath));
        }

        Assert.False(File.Exists(Path.Combine(targetDirectory, "old.txt")));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
        Assert.Empty(Directory.EnumerateFiles(javaRoot, ".adoptium-*"));
        Assert.Contains(ApiUrl(), context.Handler.Requests);
        Assert.Contains(fixture.Link, context.Handler.Requests);
        Assert.Contains(progress.Values, entry => entry.Message.Contains("正在下载", StringComparison.Ordinal));
        Assert.Contains(progress.Values, entry => entry.Message.Contains("Adoptium", StringComparison.Ordinal));
        Assert.Equal(1, progress.Values[^1].Fraction);
    }

    [Fact]
    public async Task InstallAsync_TarGz_ExtractsFilesAndPreservesExecutableMode()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.TarGz);
        using var context = new InstallContext(fixture);

        var result = await context.Service.InstallAsync(Major);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(fixture.Files.Count, result.FileCount);
        var targetDirectory = Path.Combine(context.Paths.DataDirectory, "java", "adoptium-21");
        var executable = Path.Combine(targetDirectory, "bin", ExecutableName);
        Assert.Equal(executable, result.ExecutablePath);
        Assert.Equal(File.ReadAllBytes(executable), fixture.Files["bin/" + ExecutableName]);
        Assert.Equal(File.ReadAllBytes(Path.Combine(targetDirectory, "lib", "runtime.txt")), fixture.Files["lib/runtime.txt"]);
        if (!OperatingSystem.IsWindows())
        {
            var mode = File.GetUnixFileMode(executable);
            Assert.True((mode & UnixFileMode.UserExecute) != 0, "bin/java 应保留可执行位：" + mode);
        }
        Assert.Empty(Directory.EnumerateDirectories(Path.Combine(context.Paths.DataDirectory, "java"), ".staging-*"));
    }

    [Fact]
    public async Task InstallAsync_WhenChecksumMismatches_FailsAndCleansUp()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip, checksumOverride: new string('0', 64));
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("SHA-256", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(javaRoot, "adoptium-21")));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
        Assert.Empty(Directory.EnumerateFiles(javaRoot, ".adoptium-*"));
        Assert.Empty(context.Java.ProbeRequests);
    }

    [Fact]
    public async Task InstallAsync_WhenArchiveSizeMismatches_FailsAndCleansUp()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip, sizeOverride: 123456789);
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("大小不匹配", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(javaRoot, "adoptium-21")));
        Assert.Empty(context.Java.ProbeRequests);
    }

    [Fact]
    public async Task InstallAsync_WhenMetadataEmpty_FailsWithoutDownloadingArchive()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip);
        using var context = new InstallContext(fixture, metadataOverride: "[]");

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("Adoptium 没有返回", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([ApiUrl()], context.Handler.Requests);
    }

    [Fact]
    public async Task InstallAsync_WhenMetadataRequestFails_ReportsFailure()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip);
        using var context = new InstallContext(fixture, omitMetadata: true);

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("下载 Adoptium Java 运行时失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([ApiUrl()], context.Handler.Requests);
    }

    [Fact]
    public async Task InstallAsync_WithUnsupportedMajor_FailsWithoutRequests()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip);
        using var context = new InstallContext(fixture);

        var result = await context.Service.InstallAsync(11);

        Assert.False(result.Succeeded);
        Assert.Contains("只支持下载", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(context.Handler.Requests);
    }

    [Fact]
    public async Task InstallAsync_WithUnsupportedArchiveFormat_FailsWithoutDownloading()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip, fileNameOverride: "OpenJDK21U-jre_x64_windows_hotspot_21.0.13.1_2.msi");
        using var context = new InstallContext(fixture);

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("归档格式不受支持", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([ApiUrl()], context.Handler.Requests);
    }

    [Fact]
    public async Task InstallAsync_WhenZipContainsEscapingPath_FailsAndCleansUp()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip);
        fixture.AddRawEntry("jdk-21.0.13.1+2-jre/../../evil.txt", "evil");
        using var context = new InstallContext(fixture);
        var tempRoot = context.Temp.Path;

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("非法路径", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(context.Paths.DataDirectory, "java", "adoptium-21")));
        Assert.False(File.Exists(Path.Combine(tempRoot, "evil.txt")));
        Assert.False(File.Exists(Path.Combine(context.Paths.DataDirectory, "evil.txt")));
        Assert.Empty(context.Java.ProbeRequests);
    }

    [Fact]
    public async Task InstallAsync_WhenArchiveHasMultipleTopLevelDirectories_Fails()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip);
        fixture.AddRawEntry("another-root/extra.txt", "extra");
        using var context = new InstallContext(fixture);

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("多个顶级目录", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(context.Paths.DataDirectory, "java", "adoptium-21")));
    }

    [Fact]
    public async Task InstallAsync_WhenExecutableMissing_FailsAndCleansUp()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip, includeExecutable: false);
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("缺少可执行文件", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(javaRoot, "adoptium-21")));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
        Assert.Empty(context.Java.ProbeRequests);
    }

    [Fact]
    public async Task InstallAsync_WhenProbeFails_RestoresPreviousRuntime()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip);
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");
        var targetDirectory = Path.Combine(javaRoot, "adoptium-21");
        Directory.CreateDirectory(targetDirectory);
        await File.WriteAllTextAsync(Path.Combine(targetDirectory, "old.txt"), "previous");
        context.Java.ProbeResult = null;

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("无法启动验证", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(targetDirectory, "old.txt")));
        Assert.False(File.Exists(Path.Combine(targetDirectory, "bin", ExecutableName)));
        Assert.Equal([Path.Combine(targetDirectory, "bin", ExecutableName)], context.Java.ProbeRequests);
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".backup-*"));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".failed-*"));
        Assert.Empty(Directory.EnumerateFiles(javaRoot, ".adoptium-*"));
    }

    [Fact]
    public async Task InstallAsync_WhenCancelledDuringProbe_RestoresPreviousRuntime()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip);
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");
        var targetDirectory = Path.Combine(javaRoot, "adoptium-21");
        Directory.CreateDirectory(targetDirectory);
        await File.WriteAllTextAsync(Path.Combine(targetDirectory, "old.txt"), "previous");
        using var cts = new CancellationTokenSource();
        context.Java.ProbeHandler = (_, token) =>
        {
            cts.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.FromResult<JavaRuntime?>(GameFixtures.Java("downloaded", Major));
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.Service.InstallAsync(Major, cancellationToken: cts.Token));

        Assert.True(File.Exists(Path.Combine(targetDirectory, "old.txt")));
        Assert.False(File.Exists(Path.Combine(targetDirectory, "bin", ExecutableName)));
        Assert.Equal([Path.Combine(targetDirectory, "bin", ExecutableName)], context.Java.ProbeRequests);
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".backup-*"));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".failed-*"));
        Assert.Empty(Directory.EnumerateFiles(javaRoot, ".adoptium-*"));
    }

    [Fact]
    public async Task InstallAsync_WhenProbeFailsWithoutPreviousRuntime_RemovesNewTarget()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip);
        using var context = new InstallContext(fixture);
        context.Java.ProbeResult = null;
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("无法启动验证", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(javaRoot, "adoptium-21")));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".backup-*"));
    }

    [Fact]
    public async Task InstallAsync_WhenChecksumMismatches_KeepsExistingRuntime()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip, checksumOverride: new string('0', 64));
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");
        var targetDirectory = Path.Combine(javaRoot, "adoptium-21");
        Directory.CreateDirectory(targetDirectory);
        await File.WriteAllTextAsync(Path.Combine(targetDirectory, "old.txt"), "previous");

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("SHA-256", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(targetDirectory, "old.txt")));
        Assert.False(File.Exists(Path.Combine(targetDirectory, "bin", ExecutableName)));
        Assert.Empty(context.Java.ProbeRequests);
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".backup-*"));
    }

    [Fact]
    public async Task InstallAsync_WhenCancelled_ThrowsAndCleansUp()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip);
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.Service.InstallAsync(Major, cancellationToken: cts.Token));

        Assert.False(Directory.Exists(Path.Combine(javaRoot, "adoptium-21")));
        if (Directory.Exists(javaRoot))
        {
            Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
            Assert.Empty(Directory.EnumerateFiles(javaRoot, ".adoptium-*"));
        }
        Assert.Empty(context.Java.ProbeRequests);
    }

    [Fact]
    public async Task InstallAsync_TarGzContainsEscapingPath_FailsAndCleansUp()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.TarGz);
        fixture.AddRawEntry("jdk-21.0.13.1+2-jre/../../evil.txt", "evil");
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("非法路径", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(javaRoot, "adoptium-21")));
        Assert.False(File.Exists(Path.Combine(context.Temp.Path, "evil.txt")));
        Assert.Empty(context.Java.ProbeRequests);
    }

    [Fact]
    public async Task InstallAsync_TarGzContainsDriveQualifiedPath_FailsAndCleansUp()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.TarGz);
        fixture.AddRawEntry("C:/evil.txt", "evil");
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("非法路径", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(javaRoot, "adoptium-21")));
    }

    [Fact]
    public async Task InstallAsync_TarGzContainsMultipleTopLevelDirectories_Fails()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.TarGz);
        fixture.AddRawEntry("another-root/extra.txt", "extra");
        using var context = new InstallContext(fixture);

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("多个顶级目录", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(context.Paths.DataDirectory, "java", "adoptium-21")));
    }

    [Fact]
    public async Task InstallAsync_TarGzSymlinkEscapingRoot_FailsAndCleansUp()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.TarGz);
        fixture.AddSymlink("escape", "../../outside");
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("符号链接", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(javaRoot, "adoptium-21")));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
        Assert.Empty(context.Java.ProbeRequests);
    }

    [Fact]
    public async Task InstallAsync_TarGzSafeRelativeSymlink_IsPreservedOnUnix()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.TarGz);
        fixture.AddSymlink("lib/link.txt", "../release");
        using var context = new InstallContext(fixture);
        var targetDirectory = Path.Combine(context.Paths.DataDirectory, "java", "adoptium-21");

        var result = await context.Service.InstallAsync(Major);

        Assert.True(result.Succeeded, result.ErrorMessage);
        var linkPath = Path.Combine(targetDirectory, "lib", "link.txt");
        if (OperatingSystem.IsWindows())
        {
            Assert.False(File.Exists(linkPath));
            Assert.Equal(fixture.Files.Count, result.FileCount);
        }
        else
        {
            Assert.Equal("../release", new FileInfo(linkPath).LinkTarget);
            Assert.Equal(fixture.Files.Count + 1, result.FileCount);
        }
    }

    [Fact]
    public async Task InstallAsync_WhenZipContainsSymbolicLink_FailsAndCleansUp()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip);
        fixture.AddZipSymlink("bin/link", "target");
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("符号链接", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(javaRoot, "adoptium-21")));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
    }

    [Fact]
    public async Task InstallAsync_WhenMetadataTooLarge_FailsWithoutDownloading()
    {
        var fixture = new ArchiveFixture(archiveKind: ArchiveKind.Zip);
        using var context = new InstallContext(fixture, metadataOverride: new string(' ', AdoptiumJavaRuntimeInstallService.MaxMetadataBytes + 16));

        var result = await context.Service.InstallAsync(Major);

        Assert.False(result.Succeeded);
        Assert.Contains("Adoptium 元数据过大", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([ApiUrl()], context.Handler.Requests);
    }

    private static string PackageJson(
        string link,
        string checksum,
        long size,
        string name,
        string imageType = "jre",
        int major = Major) => JsonSerializer.Serialize(new[]
    {
        new Dictionary<string, object>
        {
            ["binary"] = new Dictionary<string, object>
            {
                ["image_type"] = imageType,
                ["package"] = new Dictionary<string, object>
                {
                    ["link"] = link,
                    ["checksum"] = checksum,
                    ["size"] = size,
                    ["name"] = name
                }
            },
            ["release_name"] = "jdk-21.0.13.1+2",
            ["version"] = new Dictionary<string, object> { ["major"] = major, ["openjdk_version"] = "21.0.13.1+2-LTS" }
        }
    });

    private enum ArchiveKind
    {
        Zip,
        TarGz
    }

    private sealed class ArchiveFixture
    {
        private const string Root = "jdk-21.0.13.1+2-jre";
        private const string DownloadBase = "https://github.com/adoptium/temurin21-binaries/releases/download/jdk-21.0.13.1%2B2/";
        private readonly ArchiveKind _kind;
        private readonly List<(string Path, string Content)> _extraEntries = [];
        private readonly List<(string Path, string Target)> _symlinks = [];
        private readonly List<(string Path, string Target)> _zipSymlinks = [];
        private readonly string? _checksumOverride;
        private readonly long? _sizeOverride;

        public ArchiveFixture(
            ArchiveKind archiveKind,
            string? fileNameOverride = null,
            string? checksumOverride = null,
            long? sizeOverride = null,
            bool includeExecutable = true)
        {
            _kind = archiveKind;
            _checksumOverride = checksumOverride;
            _sizeOverride = sizeOverride;
            FileName = fileNameOverride ?? (archiveKind == ArchiveKind.Zip ? "OpenJDK21U-jre_fixture.zip" : "OpenJDK21U-jre_fixture.tar.gz");
            Link = DownloadBase + FileName;
            var executableName = OperatingSystem.IsWindows() ? "java.exe" : "java";
            Files["lib/runtime.txt"] = Encoding.UTF8.GetBytes("fixture-runtime");
            Files["release"] = Encoding.UTF8.GetBytes("JAVA_VERSION=\"21.0.13.1\"");
            if (includeExecutable)
                Files["bin/" + executableName] = Encoding.UTF8.GetBytes("fixture-java");
            ArchiveBytes = [];
            Sha256 = string.Empty;
            MetadataJson = string.Empty;
            Rebuild();
        }

        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

        public string FileName { get; }

        public string Link { get; }

        public byte[] ArchiveBytes { get; private set; }

        public string Sha256 { get; private set; }

        public string MetadataJson { get; private set; }

        public void AddRawEntry(string path, string content)
        {
            _extraEntries.Add((path, content));
            Rebuild();
        }

        public void AddSymlink(string path, string target)
        {
            if (_kind != ArchiveKind.TarGz)
                throw new InvalidOperationException("仅 tar.gz 夹具支持符号链接");
            _symlinks.Add((path, target));
            Rebuild();
        }

        public void AddZipSymlink(string path, string target)
        {
            if (_kind != ArchiveKind.Zip)
                throw new InvalidOperationException("仅 zip 夹具支持 zip 符号链接");
            _zipSymlinks.Add((path, target));
            Rebuild();
        }

        private void Rebuild()
        {
            ArchiveBytes = BuildArchive();
            Sha256 = Convert.ToHexString(SHA256.HashData(ArchiveBytes)).ToLowerInvariant();
            MetadataJson = PackageJson(Link, _checksumOverride ?? Sha256, _sizeOverride ?? ArchiveBytes.Length, FileName);
        }

        public byte[] BuildArchive()
        {
            if (_kind == ArchiveKind.Zip)
            {
                using var memory = new MemoryStream();
                using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
                {
                    archive.CreateEntry(Root + "/");
                    foreach (var pair in Files)
                    {
                        var entry = archive.CreateEntry(Root + "/" + pair.Key);
                        using var stream = entry.Open();
                        stream.Write(pair.Value, 0, pair.Value.Length);
                    }
                    foreach (var extra in _extraEntries)
                    {
                        var entry = archive.CreateEntry(extra.Path);
                        using var stream = entry.Open();
                        var bytes = Encoding.UTF8.GetBytes(extra.Content);
                        stream.Write(bytes, 0, bytes.Length);
                    }
                    foreach (var link in _zipSymlinks)
                    {
                        var entry = archive.CreateEntry(Root + "/" + link.Path);
                        entry.ExternalAttributes = unchecked((int)0xA1FF << 16);
                        using var stream = entry.Open();
                        var bytes = Encoding.UTF8.GetBytes(link.Target);
                        stream.Write(bytes, 0, bytes.Length);
                    }
                }
                return memory.ToArray();
            }

            using var tarMemory = new MemoryStream();
            using (var gzip = new GZipStream(tarMemory, CompressionLevel.Fastest, leaveOpen: true))
            using (var writer = new TarWriter(gzip, TarEntryFormat.Pax, leaveOpen: false))
            {
                writer.WriteEntry(new PaxTarEntry(TarEntryType.Directory, Root));
                foreach (var pair in Files)
                {
                    var entry = new PaxTarEntry(TarEntryType.RegularFile, Root + "/" + pair.Key)
                    {
                        DataStream = new MemoryStream(pair.Value),
                        Mode = pair.Key.StartsWith("bin/", StringComparison.Ordinal)
                            ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute
                            : UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead
                    };
                    writer.WriteEntry(entry);
                }
                foreach (var extra in _extraEntries)
                {
                    var bytes = Encoding.UTF8.GetBytes(extra.Content);
                    writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, extra.Path)
                    {
                        DataStream = new MemoryStream(bytes),
                        Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead
                    });
                }
                foreach (var link in _symlinks)
                {
                    writer.WriteEntry(new PaxTarEntry(TarEntryType.SymbolicLink, Root + "/" + link.Path)
                    {
                        LinkName = link.Target
                    });
                }
            }
            return tarMemory.ToArray();
        }
    }

    private sealed class InstallContext : IDisposable
    {
        public InstallContext(ArchiveFixture fixture, string? metadataOverride = null, bool omitArchive = false, bool omitMetadata = false)
        {
            Temp = new TempDirectory();
            Paths = new TestPaths(Temp.Path);
            Handler = new StubHttpMessageHandler();
            if (!omitMetadata)
                Handler.AddText(ApiUrl(), metadataOverride ?? fixture.MetadataJson);
            if (!omitArchive)
                Handler.Add(fixture.Link, fixture.ArchiveBytes);
            Java = new FakeJavaRuntimeProvider { ProbeResult = GameFixtures.Java("downloaded", Major) };
            Service = new AdoptiumJavaRuntimeInstallService(
                new StubHttpClientFactory(Handler),
                Java,
                Paths,
                NullLogger<AdoptiumJavaRuntimeInstallService>.Instance);
        }

        public TempDirectory Temp { get; }

        public TestPaths Paths { get; }

        public StubHttpMessageHandler Handler { get; }

        public FakeJavaRuntimeProvider Java { get; }

        public AdoptiumJavaRuntimeInstallService Service { get; }

        public void Dispose() => Temp.Dispose();
    }

    private sealed class TestPaths : IAppPaths
    {
        public TestPaths(string root)
        {
            Root = root;
        }

        public string Root { get; }

        public string ConfigDirectory => Path.Combine(Root, "config");

        public string DataDirectory => Path.Combine(Root, "data");

        public string CacheDirectory => Path.Combine(Root, "cache");

        public string LogsDirectory => Path.Combine(Root, "logs");

        public string DefaultGameDirectory => Path.Combine(Root, ".minecraft");

        public string SettingsFilePath => Path.Combine(ConfigDirectory, "settings.json");
    }
}
