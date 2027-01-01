using System.Net;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class NeoForgeLoaderInstallServiceTests
{
    private const string VersionId = NeoForgeFixture.MinecraftVersion;
    private const string NeoForgeVersion = NeoForgeFixture.NeoForgeVersion;

    private static (NeoForgeLoaderInstallService Service, FakeJavaRuntimeProvider Java, FakeNeoForgeInstallerRunner Runner, GameInstallService InstallService, StubHttpMessageHandler Handler) CreateServices()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var java = new FakeJavaRuntimeProvider();
        java.Runtimes.Add(GameFixtures.Java("C:\\fake\\java21\\bin\\java.exe", 21));
        var runner = new FakeNeoForgeInstallerRunner();
        var service = new NeoForgeLoaderInstallService(
            factory,
            installService,
            java,
            runner,
            NullLogger<NeoForgeLoaderInstallService>.Instance);
        return (service, java, runner, installService, handler);
    }

    private static async Task<string> InstallVanillaAsync(StubHttpMessageHandler handler, GameInstallService installService)
    {
        var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var fixture = new InstallFixture();
        fixture.Register(handler);
        var install = await installService.InstallVersionAsync(new InstallVersionRequest
        {
            GameDirectory = game,
            VersionId = VersionId,
            DownloadSource = DownloadSource.Official
        });
        Assert.True(install.Succeeded, install.ErrorMessage);
        return game;
    }

    private static void DeleteGame(string game)
    {
        var root = Directory.GetParent(game)?.FullName;
        if (root is not null && Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    private static LoaderInstallRequest Request(
        string game,
        GameLoaderKind loader = GameLoaderKind.NeoForge,
        string loaderVersion = NeoForgeVersion,
        DownloadSource source = DownloadSource.Official) => new()
    {
        GameDirectory = game,
        MinecraftVersion = VersionId,
        Loader = loader,
        LoaderVersion = loaderVersion,
        DownloadSource = source
    };

    [Theory]
    [InlineData("1.21.8", "21.8.")]
    [InlineData("1.21", "21.0.")]
    [InlineData("1.21.1", "21.1.")]
    [InlineData("1.20.1", "47.1.")]
    [InlineData("1.20.4", "20.4.")]
    [InlineData("1.20.6", "20.6.")]
    [InlineData("1.19.2", null)]
    [InlineData("26w01a", null)]
    public void ResolveVersionPrefix_MapsMinecraftVersionsToNeoForgePrefixes(string minecraftVersion, string? expected)
    {
        Assert.Equal(expected, NeoForgeLoaderInstallService.ResolveVersionPrefix(minecraftVersion));
    }

    [Fact]
    public async Task GetLoaderVersionsAsync_FiltersByMinecraftVersion_SortsStableFirst()
    {
        var (service, _, _, _, handler) = CreateServices();
        NeoForgeFixture.Register(handler);

        var versions = await service.GetLoaderVersionsAsync(VersionId, GameLoaderKind.NeoForge);

        Assert.Equal(["21.8.57", "21.8.47", "21.8.46", "21.8.0-beta"], versions.Select(version => version.Version));
        Assert.True(versions[0].IsStable);
        Assert.False(versions[^1].IsStable);
        Assert.All(versions, version =>
        {
            Assert.Equal(GameLoaderKind.NeoForge, version.Loader);
            Assert.Equal(VersionId, version.MinecraftVersion);
        });
        Assert.Equal([NeoForgeLoaderInstallService.VersionsApiUrl], handler.Requests);
    }

    [Fact]
    public async Task GetLoaderVersionsAsync_For1201_UsesNeoForgeLegacyPrefix()
    {
        var (service, _, _, _, handler) = CreateServices();
        NeoForgeFixture.Register(handler);

        var versions = await service.GetLoaderVersionsAsync("1.20.1", GameLoaderKind.NeoForge);

        Assert.Equal(["47.1.106"], versions.Select(version => version.Version));
    }

    [Fact]
    public async Task GetLoaderVersionsAsync_ForUnsupportedMinecraftVersion_ReturnsEmptyWithoutRequest()
    {
        var (service, _, _, _, handler) = CreateServices();

        var versions = await service.GetLoaderVersionsAsync("1.19.2", GameLoaderKind.NeoForge);

        Assert.Empty(versions);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GetLoaderVersionsAsync_WhenApiReturns404_ReturnsEmptyList()
    {
        var (service, _, _, _, _) = CreateServices();

        var versions = await service.GetLoaderVersionsAsync(VersionId, GameLoaderKind.NeoForge);

        Assert.Empty(versions);
    }

    [Fact]
    public async Task GetLoaderVersionsAsync_WhenLoaderIsNotNeoForge_Throws()
    {
        var (service, _, _, _, _) = CreateServices();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetLoaderVersionsAsync(VersionId, GameLoaderKind.Forge));
    }

    [Fact]
    public async Task InstallLoaderAsync_RunsInstallerWithMirror_CreatesProfile_AndVersionPassesPreflight()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        NeoForgeFixture.Register(handler);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            string? installerPath = null;
            runner.Handler = (javaPath, installer, gameDirectory, onLine) =>
            {
                installerPath = installer;
                Assert.True(File.Exists(installer));
                Assert.Equal("C:\\fake\\java21\\bin\\java.exe", javaPath);
                return NeoForgeFixture.InstallSucceeded(gameDirectory, onLine);
            };
            var progress = new RecordingProgress<InstallProgress>();

            var result = await service.InstallLoaderAsync(Request(game), progress);

            Assert.True(result.Succeeded, result.ErrorMessage);
            Assert.Equal(NeoForgeFixture.TargetId, result.VersionId);
            Assert.Equal(1, runner.Calls);
            Assert.Equal(game, runner.LastGameDirectory);
            Assert.Equal("C:\\fake\\java21\\bin\\java.exe", runner.LastJavaPath);
            Assert.NotNull(installerPath);
            Assert.False(File.Exists(installerPath!));
            Assert.True(NeoForgeFixture.HasNeoForgeVersionJson(game));
            Assert.True(File.Exists(Path.Combine(game, "launcher_profiles.json")));

            // 安装器内嵌依赖清单中的库应先从 ForgeCDN 镜像预取到 libraries，避免依赖不可达的 maven.neoforged.net。
            Assert.Equal(
                NeoForgeFixture.LibraryBytes,
                await File.ReadAllBytesAsync(Path.Combine(game, "libraries", NeoForgeFixture.LibraryPath.Replace('/', Path.DirectorySeparatorChar))));
            Assert.Equal(
                NeoForgeFixture.ExtraLibraryBytes,
                await File.ReadAllBytesAsync(Path.Combine(game, "libraries", NeoForgeFixture.ExtraLibraryPath.Replace('/', Path.DirectorySeparatorChar))));
            Assert.Contains(NeoForgeFixture.ForgeCdnLibraryUrl(NeoForgeFixture.LibraryPath), handler.Requests);
            Assert.Contains(NeoForgeFixture.ForgeCdnLibraryUrl(NeoForgeFixture.ExtraLibraryPath), handler.Requests);
            Assert.Contains(progress.Values, entry => entry.Message.Contains("NeoForge", StringComparison.Ordinal));
            Assert.Equal(InstallStage.Completed, progress.Values.Last().Stage);
            Assert.Empty(Directory.EnumerateFiles(game, "*foxes-tmp*", SearchOption.AllDirectories));
            Assert.Empty(Directory.EnumerateFiles(game, "*.part", SearchOption.AllDirectories));

            // 真实启动后端应识别为 NeoForge 版本并通过启动前检查。
            using var launcher = new ProjBobcatGameLauncher(new FakeJavaRuntimeProvider(), NullLogger<ProjBobcatGameLauncher>.Instance);
            var installed = await launcher.GetInstalledVersionsAsync(game);
            Assert.Equal(2, installed.Count);
            var neoForge = installed.Single(version => version.Id == NeoForgeFixture.TargetId);
            Assert.Equal(GameLoaderKind.NeoForge, neoForge.Loader);
            Assert.Equal(VersionId, neoForge.MinecraftVersion);
            Assert.False(neoForge.IsBroken);

            var preflight = await launcher.CheckPreflightAsync(new LaunchPreflightRequest
            {
                GameDirectory = game,
                VersionId = NeoForgeFixture.TargetId,
                VersionIsolationMode = VersionIsolationMode.Auto
            });
            Assert.Empty(preflight.Errors);
            Assert.Empty(preflight.Warnings);
            Assert.False(preflight.CanRepair);
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_Twice_IsIdempotentAndSkipsInstaller()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        NeoForgeFixture.Register(handler);
        runner.Handler = (_, _, gameDirectory, onLine) => NeoForgeFixture.InstallSucceeded(gameDirectory, onLine);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var first = await service.InstallLoaderAsync(Request(game));
            Assert.True(first.Succeeded, first.ErrorMessage);

            var second = await service.InstallLoaderAsync(Request(game));

            Assert.True(second.Succeeded, second.ErrorMessage);
            Assert.Equal(NeoForgeFixture.TargetId, second.VersionId);
            Assert.Equal(1, runner.Calls);
            Assert.Equal(0, second.DownloadedFiles);
            Assert.True(second.SkippedFiles > 0);
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenTargetIsNotNeoForge_FailsWithoutTouchingFiles()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        NeoForgeFixture.Register(handler);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var targetDir = Path.Combine(game, "versions", NeoForgeFixture.TargetId);
            Directory.CreateDirectory(targetDir);
            var targetJsonPath = Path.Combine(targetDir, NeoForgeFixture.TargetId + ".json");
            var existingJson = "{\"id\":\"neoforge-21.8.57\",\"inheritsFrom\":\"1.21.8\",\"mainClass\":\"net.minecraft.client.main.Main\",\"libraries\":[]}";
            await File.WriteAllTextAsync(targetJsonPath, existingJson);
            var marker = Path.Combine(targetDir, "mods", "keep.jar");
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            await File.WriteAllTextAsync(marker, "keep");

            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("NeoForge", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(existingJson, await File.ReadAllTextAsync(targetJsonPath));
            Assert.True(File.Exists(marker));
            Assert.Equal(0, runner.Calls);
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenVanillaParentIsMissing_Fails()
    {
        using var temp = new TempDirectory();
        var (service, _, runner, _, handler) = CreateServices();

        var result = await service.InstallLoaderAsync(Request(Path.Combine(temp.Path, ".minecraft")));

        Assert.False(result.Succeeded);
        Assert.Contains("原版", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("NeoForge", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(0, runner.Calls);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenInstallerChecksumMismatches_FailsWithoutRunning()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        NeoForgeFixture.Register(handler, validSha1: false);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("SHA1 校验失败", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(0, runner.Calls);
            Assert.False(Directory.Exists(Path.Combine(game, "versions", NeoForgeFixture.TargetId)));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenInstallerDownloadReturns404_Fails()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        NeoForgeFixture.Register(handler, installer: false);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("下载 NeoForge 安装器失败", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(0, runner.Calls);
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenRunnerFails_ReturnsExitCodeAndOutputTail()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        NeoForgeFixture.Register(handler);
        runner.Handler = (_, _, _, _) => new NeoForgeInstallerRunResult(
            1,
            null,
            ["Downloading library ...", "There was an error during installation"]);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("NeoForge 安装器运行失败（退出码 1）", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Contains("There was an error during installation", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(1, runner.Calls);
            Assert.False(Directory.Exists(Path.Combine(game, "versions", NeoForgeFixture.TargetId)));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenRunnerSucceedsWithoutVersionJson_Fails()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        NeoForgeFixture.Register(handler);
        runner.Handler = (_, _, _, _) => new NeoForgeInstallerRunResult(0, null, []);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("未生成", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Contains("neoforge-21.8.57", result.ErrorMessage, StringComparison.Ordinal);
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenLauncherProfilesCorrupt_FailsBeforeRunningInstaller()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        NeoForgeFixture.Register(handler);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(game, "launcher_profiles.json"), "{ not valid json");

            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("launcher_profiles.json 无法解析", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(0, runner.Calls);
            Assert.Equal("{ not valid json", await File.ReadAllTextAsync(Path.Combine(game, "launcher_profiles.json")));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenNoJavaAvailable_FailsBeforeDownloading()
    {
        var (service, java, runner, installService, handler) = CreateServices();
        java.Runtimes.Clear();
        NeoForgeFixture.Register(handler);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("未检测到可用的 Java", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(0, runner.Calls);
            Assert.DoesNotContain(NeoForgeFixture.InstallerUrl, handler.Requests);
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WithUnsupportedLoaderKind_FailsValidation()
    {
        var (service, _, runner, _, handler) = CreateServices();
        using var temp = new TempDirectory();

        var result = await service.InstallLoaderAsync(Request(Path.Combine(temp.Path, ".minecraft"), loader: GameLoaderKind.Forge));

        Assert.False(result.Succeeded);
        Assert.Contains("NeoForge", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(0, runner.Calls);
        Assert.Empty(handler.Requests);
    }
    [Fact]
    public async Task InstallLoaderAsync_WhenPrefetchedLibraryChecksumMismatches_FailsBeforeRunningInstaller()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        NeoForgeFixture.Register(handler, corruptExtraLibrary: true);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("准备 NeoForge 依赖失败", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Contains("SHA1 不匹配", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(0, runner.Calls);
            Assert.False(Directory.Exists(Path.Combine(game, "versions", NeoForgeFixture.TargetId)));
            Assert.False(File.Exists(Path.Combine(game, "libraries", NeoForgeFixture.ExtraLibraryPath.Replace('/', Path.DirectorySeparatorChar))));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenLibrariesAlreadyValid_SkipsForgeCdnDownloads()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            // 预置有效的依赖文件；ForgeCDN 的库地址故意不注册，若仍尝试下载会失败。
            foreach (var (path, bytes) in new[]
                     {
                         (NeoForgeFixture.LibraryPath, NeoForgeFixture.LibraryBytes),
                         (NeoForgeFixture.ExtraLibraryPath, NeoForgeFixture.ExtraLibraryBytes)
                     })
            {
                var target = Path.Combine(game, "libraries", path.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await File.WriteAllBytesAsync(target, bytes);
            }

            NeoForgeFixture.Register(handler, cdnLibraries: false);
            runner.Handler = (_, _, gameDirectory, onLine) => NeoForgeFixture.InstallSucceeded(gameDirectory, onLine);
            handler.ResetRequests();

            var result = await service.InstallLoaderAsync(Request(game));

            Assert.True(result.Succeeded, result.ErrorMessage);
            Assert.Equal(1, runner.Calls);
            // 已有效存在的库不应再请求 ForgeCDN（安装器及其 .sha1 的请求不算库下载）。
            Assert.DoesNotContain(handler.Requests, url => url.Equals(NeoForgeFixture.ForgeCdnLibraryUrl(NeoForgeFixture.LibraryPath), StringComparison.OrdinalIgnoreCase) ||
                                                           url.Equals(NeoForgeFixture.ForgeCdnLibraryUrl(NeoForgeFixture.ExtraLibraryPath), StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            DeleteGame(game);
        }
    }
}

