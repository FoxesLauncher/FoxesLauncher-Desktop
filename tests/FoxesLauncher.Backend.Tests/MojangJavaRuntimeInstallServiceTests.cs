using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class MojangJavaRuntimeInstallServiceTests
{
    private const string ManifestUrl = "https://piston-meta.mojang.com/v1/packages/test/manifest.json";
    private static readonly string PlatformKey =
        MojangJavaRuntimeInstallService.ResolvePlatformKey() ?? throw new InvalidOperationException("测试平台不受支持");

    private static readonly string ExecutableName = OperatingSystem.IsWindows() ? "java.exe" : "java";

    [Theory]
    [InlineData(8, "jre-legacy")]
    [InlineData(17, "java-runtime-gamma")]
    [InlineData(21, "java-runtime-delta")]
    [InlineData(25, "java-runtime-epsilon")]
    public void ComponentForMajor_MapsKnownMajors(int major, string expected)
    {
        Assert.Equal(expected, MojangJavaRuntimeInstallService.ComponentForMajor(major));
    }

    [Fact]
    public void ResolvePlatformKey_OnSupportedDesktopPlatforms_IsNotNull()
    {
        Assert.NotNull(MojangJavaRuntimeInstallService.ResolvePlatformKey());
    }

    [Fact]
    public async Task InstallAsync_DownloadsRuntimeWithChecksums_ExtractsAndReplacesExistingDirectory()
    {
        var fixture = new Fixture();
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");
        var targetDirectory = Path.Combine(javaRoot, "java-runtime-delta");
        Directory.CreateDirectory(targetDirectory);
        await File.WriteAllTextAsync(Path.Combine(targetDirectory, "old.txt"), "stale");

        var progress = new RecordingProgress<JavaInstallProgress>();
        var result = await context.Service.InstallAsync(21, progress);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(21, result.MajorVersion);
        Assert.Equal(3, result.FileCount);
        Assert.Equal(fixture.TotalBytes, result.DownloadedBytes);
        var expectedExecutable = Path.Combine(targetDirectory, "bin", ExecutableName);
        Assert.Equal(expectedExecutable, result.ExecutablePath);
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
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".backup-*"));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".failed-*"));
        Assert.Empty(Directory.EnumerateFiles(javaRoot, "*foxes-tmp*", SearchOption.AllDirectories));

        Assert.Contains(MojangJavaRuntimeInstallService.RuntimeIndexUrl, context.Handler.Requests);
        Assert.Contains(ManifestUrl, context.Handler.Requests);
        foreach (var key in fixture.Files.Keys)
            Assert.Contains(fixture.RawUrl(key), context.Handler.Requests);

        Assert.Contains(progress.Values, entry => entry.Message.Contains("正在下载", StringComparison.Ordinal));
        Assert.Equal(1, progress.Values[^1].Fraction);
    }

    [Fact]
    public async Task InstallAsync_WhenFileChecksumMismatches_FailsAndCleansUp()
    {
        var fixture = new Fixture();
        using var context = new InstallContext(fixture, corruptPath: "lib/modules");
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");

        var result = await context.Service.InstallAsync(21);

        Assert.False(result.Succeeded);
        Assert.Contains("SHA1", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(javaRoot, "java-runtime-delta")));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
        Assert.Empty(context.Java.ProbeRequests);
    }

    [Fact]
    public async Task InstallAsync_WhenManifestChecksumMismatches_Fails()
    {
        var fixture = new Fixture();
        using var context = new InstallContext(fixture);
        context.Handler.ResetRequests();
        context.Handler.AddText(
            MojangJavaRuntimeInstallService.RuntimeIndexUrl,
            fixture.BuildIndex(manifestSha1Override: new string('0', 40)));

        var result = await context.Service.InstallAsync(21);

        Assert.False(result.Succeeded);
        Assert.Contains("清单校验失败", result.ErrorMessage, StringComparison.Ordinal);
        // 清单本身会下载后再校验 SHA1；校验失败后不应再请求任何运行时文件。
        Assert.Equal([MojangJavaRuntimeInstallService.RuntimeIndexUrl, ManifestUrl], context.Handler.Requests);
        Assert.DoesNotContain(context.Handler.Requests, url => url.StartsWith("https://piston-data.mojang.com/", StringComparison.OrdinalIgnoreCase));
        Assert.False(Directory.Exists(Path.Combine(context.Paths.DataDirectory, "java", "java-runtime-delta")));
    }

    [Fact]
    public async Task InstallAsync_WhenPlatformComponentMissing_Fails()
    {
        var fixture = new Fixture();
        using var context = new InstallContext(fixture);
        context.Handler.ResetRequests();
        context.Handler.AddText(
            MojangJavaRuntimeInstallService.RuntimeIndexUrl,
            fixture.BuildIndex(includeComponent: false));

        var result = await context.Service.InstallAsync(21);

        Assert.False(result.Succeeded);
        Assert.Contains("没有适用于当前平台", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([MojangJavaRuntimeInstallService.RuntimeIndexUrl], context.Handler.Requests);
        Assert.DoesNotContain(ManifestUrl, context.Handler.Requests);
    }

    [Fact]
    public async Task InstallAsync_WithUnsupportedMajor_FailsWithoutRequests()
    {
        var fixture = new Fixture();
        using var context = new InstallContext(fixture);

        var result = await context.Service.InstallAsync(11);

        Assert.False(result.Succeeded);
        Assert.Contains("只支持下载", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(context.Handler.Requests);
    }

    [Fact]
    public async Task InstallAsync_WhenFileDownloadReturns404_FailsAndCleansUp()
    {
        var fixture = new Fixture();
        using var context = new InstallContext(fixture, skipPath: "bin/java.exe");
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");

        var result = await context.Service.InstallAsync(21);

        Assert.False(result.Succeeded);
        Assert.Contains("404", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(javaRoot, "java-runtime-delta")));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
    }

    [Fact]
    public async Task InstallAsync_WhenManifestContainsUnsafePath_FailsWithoutWritingOutsideStaging()
    {
        var fixture = new Fixture();
        var unsafeManifest = fixture.BuildUnsafeManifest();
        using var context = new InstallContext(fixture);
        context.Handler.ResetRequests();
        context.Handler.AddText(MojangJavaRuntimeInstallService.RuntimeIndexUrl, IndexForManifest(unsafeManifest));
        context.Handler.AddText(ManifestUrl, unsafeManifest);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");

        var result = await context.Service.InstallAsync(21);

        Assert.False(result.Succeeded);
        Assert.Contains("非法路径", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(context.Paths.DataDirectory, "evil.txt")));
        Assert.False(File.Exists(Path.Combine(javaRoot, "evil.txt")));
        Assert.False(Directory.Exists(Path.Combine(javaRoot, "java-runtime-delta")));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
    }

    [Fact]
    public async Task InstallAsync_WhenProbeFails_CleansTargetAndFails()
    {
        var fixture = new Fixture();
        using var context = new InstallContext(fixture);
        context.Java.ProbeResult = null;
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");

        var result = await context.Service.InstallAsync(21);

        Assert.False(result.Succeeded);
        Assert.Contains("无法启动验证", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(javaRoot, "java-runtime-delta")));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
        Assert.Single(context.Java.ProbeRequests);
    }

    [Fact]
    public async Task InstallAsync_WhenProbeFailsWithPreviousRuntime_RestoresPreviousRuntime()
    {
        var fixture = new Fixture();
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");
        var targetDirectory = Path.Combine(javaRoot, "java-runtime-delta");
        Directory.CreateDirectory(targetDirectory);
        await File.WriteAllTextAsync(Path.Combine(targetDirectory, "old.txt"), "stale");
        context.Java.ProbeResult = null;

        var result = await context.Service.InstallAsync(21);

        Assert.False(result.Succeeded);
        Assert.Contains("无法启动验证", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(targetDirectory, "old.txt")));
        Assert.False(File.Exists(Path.Combine(targetDirectory, "bin", ExecutableName)));
        Assert.Single(context.Java.ProbeRequests);
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".backup-*"));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".failed-*"));
    }

    [Fact]
    public async Task InstallAsync_WhenCancelledDuringProbe_RestoresPreviousRuntime()
    {
        var fixture = new Fixture();
        using var context = new InstallContext(fixture);
        var javaRoot = Path.Combine(context.Paths.DataDirectory, "java");
        var targetDirectory = Path.Combine(javaRoot, "java-runtime-delta");
        Directory.CreateDirectory(targetDirectory);
        await File.WriteAllTextAsync(Path.Combine(targetDirectory, "old.txt"), "stale");
        using var cts = new CancellationTokenSource();
        context.Java.ProbeHandler = (_, token) =>
        {
            cts.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.FromResult<JavaRuntime?>(GameFixtures.Java("downloaded", 21));
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.Service.InstallAsync(21, cancellationToken: cts.Token));

        Assert.True(File.Exists(Path.Combine(targetDirectory, "old.txt")));
        Assert.False(File.Exists(Path.Combine(targetDirectory, "bin", ExecutableName)));
        Assert.Equal([Path.Combine(targetDirectory, "bin", ExecutableName)], context.Java.ProbeRequests);
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".staging-*"));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".backup-*"));
        Assert.Empty(Directory.EnumerateDirectories(javaRoot, ".failed-*"));
    }

    private static string IndexForManifest(string manifestJson)
    {
        var bytes = Encoding.UTF8.GetBytes(manifestJson);
        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            [PlatformKey] = new Dictionary<string, object>
            {
                ["java-runtime-delta"] = new[]
                {
                    new Dictionary<string, object>
                    {
                        ["manifest"] = new Dictionary<string, object>
                        {
                            ["url"] = ManifestUrl,
                            ["sha1"] = Sha1(bytes),
                            ["size"] = bytes.Length
                        },
                        ["version"] = new Dictionary<string, object> { ["name"] = "test" }
                    }
                }
            }
        });
    }

    private static string Sha1(byte[] bytes) => Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant();

    private sealed class Fixture
    {
        public Fixture()
        {
            Files["bin/java.exe"] = Encoding.UTF8.GetBytes("fake-java-exe");
            Files["bin/java"] = Encoding.UTF8.GetBytes("fake-java");
            Files["lib/modules"] = Encoding.UTF8.GetBytes("fake-modules");
            foreach (var pair in Files)
                _sha1[pair.Key] = Sha1(pair.Value);

            ManifestJson = JsonSerializer.Serialize(new Dictionary<string, object> { ["files"] = BuildFileNodes() });
            var manifestBytes = Encoding.UTF8.GetBytes(ManifestJson);
            ManifestSha1 = Sha1(manifestBytes);
            ManifestSize = manifestBytes.Length;
            TotalBytes = Files.Values.Sum(bytes => (long)bytes.Length);
        }

        private readonly Dictionary<string, string> _sha1 = new();

        public Dictionary<string, byte[]> Files { get; } = new();

        public string ManifestJson { get; }

        public string ManifestSha1 { get; }

        public int ManifestSize { get; }

        public long TotalBytes { get; }

        public string RawUrl(string path) =>
            $"https://piston-data.mojang.com/v1/objects/{_sha1[path]}/{Path.GetFileName(path)}";

        public string BuildIndex(string? manifestSha1Override = null, bool includeComponent = true)
        {
            var component = new Dictionary<string, object>
            {
                ["manifest"] = new Dictionary<string, object>
                {
                    ["url"] = ManifestUrl,
                    ["sha1"] = manifestSha1Override ?? ManifestSha1,
                    ["size"] = ManifestSize
                },
                ["version"] = new Dictionary<string, object> { ["name"] = "21.0.13.1-1" }
            };
            var index = new Dictionary<string, object>
            {
                [PlatformKey] = new Dictionary<string, object>
                {
                    ["java-runtime-delta"] = includeComponent ? new[] { component } : Array.Empty<Dictionary<string, object>>()
                }
            };
            return JsonSerializer.Serialize(index);
        }

        public string BuildUnsafeManifest()
        {
            var filesNode = BuildFileNodes();
            filesNode["../evil.txt"] = new Dictionary<string, object>
            {
                ["type"] = "file",
                ["downloads"] = new Dictionary<string, object>
                {
                    ["raw"] = new Dictionary<string, object>
                    {
                        ["url"] = "https://piston-data.mojang.com/v1/objects/evil/evil.txt",
                        ["sha1"] = new string('0', 40),
                        ["size"] = 4
                    }
                }
            };
            return JsonSerializer.Serialize(new Dictionary<string, object> { ["files"] = filesNode });
        }

        private Dictionary<string, object> BuildFileNodes()
        {
            var filesNode = new Dictionary<string, object>
            {
                ["bin"] = new Dictionary<string, object> { ["type"] = "directory" }
            };
            foreach (var pair in Files)
            {
                filesNode[pair.Key] = new Dictionary<string, object>
                {
                    ["type"] = "file",
                    ["executable"] = pair.Key.StartsWith("bin/", StringComparison.Ordinal),
                    ["downloads"] = new Dictionary<string, object>
                    {
                        ["raw"] = new Dictionary<string, object>
                        {
                            ["url"] = RawUrl(pair.Key),
                            ["sha1"] = _sha1[pair.Key],
                            ["size"] = pair.Value.Length
                        }
                    }
                };
            }

            return filesNode;
        }
    }

    private sealed class InstallContext : IDisposable
    {
        public InstallContext(Fixture fixture, string? corruptPath = null, string? skipPath = null)
        {
            Temp = new TempDirectory();
            Paths = new TestPaths(Temp.Path);
            Handler = new StubHttpMessageHandler();
            Handler.AddText(MojangJavaRuntimeInstallService.RuntimeIndexUrl, fixture.BuildIndex());
            Handler.AddText(ManifestUrl, fixture.ManifestJson);
            foreach (var pair in fixture.Files)
            {
                if (pair.Key == skipPath)
                    continue;
                var bytes = pair.Key == corruptPath ? Encoding.UTF8.GetBytes("corrupted:" + pair.Key) : pair.Value;
                Handler.Add(fixture.RawUrl(pair.Key), bytes);
            }

            Java = new FakeJavaRuntimeProvider { ProbeResult = GameFixtures.Java("downloaded", 21) };
            var factory = new StubHttpClientFactory(Handler);
            Service = new MojangJavaRuntimeInstallService(
                factory,
                Java,
                Paths,
                NullLogger<MojangJavaRuntimeInstallService>.Instance);
        }

        public TempDirectory Temp { get; }

        public TestPaths Paths { get; }

        public StubHttpMessageHandler Handler { get; }

        public FakeJavaRuntimeProvider Java { get; }

        public MojangJavaRuntimeInstallService Service { get; }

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
