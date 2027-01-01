using System.Net;
using System.Text;
using System.Text.Json;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class ForgeLoaderInstallServiceTests
{
    private const string VersionId = "1.21.8";

    private static (ForgeLoaderInstallService Service, FakeJavaRuntimeProvider Java, FakeForgeInstallerRunner Runner, GameInstallService InstallService, StubHttpMessageHandler Handler) CreateServices()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var java = new FakeJavaRuntimeProvider();
        java.Runtimes.Add(GameFixtures.Java("C:\\fake\\java21\\bin\\java.exe", 21));
        var runner = new FakeForgeInstallerRunner();
        var service = new ForgeLoaderInstallService(
            factory,
            installService,
            java,
            runner,
            NullLogger<ForgeLoaderInstallService>.Instance);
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

    private static LoaderInstallRequest Request(string game, GameLoaderKind loader = GameLoaderKind.Forge, string loaderVersion = ForgeFixture.ForgeVersion, DownloadSource source = DownloadSource.Official) => new()
    {
        GameDirectory = game,
        MinecraftVersion = VersionId,
        Loader = loader,
        LoaderVersion = loaderVersion,
        DownloadSource = source
    };

    [Fact]
    public async Task GetLoaderVersionsAsync_ParsesMetadata_FiltersAndSortsByForgeVersion()
    {
        var (service, _, _, _, handler) = CreateServices();
        handler.AddText(ForgeFixture.MetadataOfficialUrl, ForgeFixture.MetadataXml);
        handler.AddText(ForgeFixture.MetadataMirrorUrl, ForgeFixture.MetadataXml);

        var versions = await service.GetLoaderVersionsAsync(VersionId, GameLoaderKind.Forge);

        Assert.Equal(["58.1.26", "58.1.10", "58.1.9", "58.1.2", "58.0.1"], versions.Select(version => version.Version));
        Assert.All(versions, version =>
        {
            Assert.Equal(GameLoaderKind.Forge, version.Loader);
            Assert.Equal(VersionId, version.MinecraftVersion);
            Assert.False(version.IsStable);
        });
        Assert.Equal([ForgeFixture.MetadataOfficialUrl], handler.Requests);
    }

    [Fact]
    public async Task GetLoaderVersionsAsync_WhenOfficialMetadataFails_FallsBackToMirror()
    {
        var (service, _, _, _, handler) = CreateServices();
        handler.AddText(ForgeFixture.MetadataOfficialUrl, "server error", HttpStatusCode.InternalServerError);
        handler.AddText(ForgeFixture.MetadataMirrorUrl, ForgeFixture.MetadataXml);

        var versions = await service.GetLoaderVersionsAsync(VersionId, GameLoaderKind.Forge);

        Assert.Equal(5, versions.Count);
        Assert.Equal(ForgeFixture.MetadataOfficialUrl, handler.Requests[0]);
        Assert.Contains(ForgeFixture.MetadataMirrorUrl, handler.Requests);
    }

    [Fact]
    public async Task InstallLoaderAsync_RunsOfficialInstaller_CreatesProfile_AndVersionPassesPreflight()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        ForgeFixture.RegisterInstaller(handler);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            string? installerPath = null;
            runner.Handler = (javaPath, installer, gameDirectory, onLine) =>
            {
                installerPath = installer;
                Assert.True(File.Exists(installer));
                Assert.Equal("C:\\fake\\java21\\bin\\java.exe", javaPath);
                return ForgeFixture.InstallSucceeded(gameDirectory, onLine);
            };
            var progress = new RecordingProgress<InstallProgress>();

            var result = await service.InstallLoaderAsync(Request(game), progress);

            Assert.True(result.Succeeded, result.ErrorMessage);
            Assert.Equal(ForgeFixture.TargetId, result.VersionId);
            Assert.Equal(1, runner.Calls);
            Assert.Equal(game, runner.LastGameDirectory);
            Assert.Equal("C:\\fake\\java21\\bin\\java.exe", runner.LastJavaPath);
            Assert.NotNull(installerPath);
            Assert.False(File.Exists(installerPath!));
            Assert.True(ForgeFixture.HasForgeVersionJson(game));
            Assert.True(File.Exists(Path.Combine(game, "launcher_profiles.json")));
            Assert.Contains(progress.Values, entry => entry.Message.Contains("Forge", StringComparison.Ordinal));
            Assert.Equal(InstallStage.Completed, progress.Values.Last().Stage);
            Assert.Empty(Directory.EnumerateFiles(game, "*foxes-tmp*", SearchOption.AllDirectories));
            Assert.Empty(Directory.EnumerateFiles(game, "*.part", SearchOption.AllDirectories));

            // 真实启动后端应识别为 Forge 版本并通过启动前检查。
            using var launcher = new ProjBobcatGameLauncher(new FakeJavaRuntimeProvider(), NullLogger<ProjBobcatGameLauncher>.Instance);
            var installed = await launcher.GetInstalledVersionsAsync(game);
            Assert.Equal(2, installed.Count);
            var forge = installed.Single(version => version.Id == ForgeFixture.TargetId);
            Assert.Equal(GameLoaderKind.Forge, forge.Loader);
            Assert.Equal(VersionId, forge.MinecraftVersion);
            Assert.False(forge.IsBroken);

            var preflight = await launcher.CheckPreflightAsync(new LaunchPreflightRequest
            {
                GameDirectory = game,
                VersionId = ForgeFixture.TargetId,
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
    public async Task InstallLoaderAsync_WhenLauncherProfilesMissing_CreatesMinimalProfileBeforeRunningInstaller()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        ForgeFixture.RegisterInstaller(handler);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var profilesPath = Path.Combine(game, "launcher_profiles.json");
            File.Delete(profilesPath);
            string? profilesDuringRun = null;
            runner.Handler = (_, _, gameDirectory, onLine) =>
            {
                profilesDuringRun = ForgeFixture.ReadProfiles(gameDirectory);
                return ForgeFixture.InstallSucceeded(gameDirectory, onLine);
            };

            var result = await service.InstallLoaderAsync(Request(game));

            Assert.True(result.Succeeded, result.ErrorMessage);
            Assert.NotNull(profilesDuringRun);
            using var document = JsonDocument.Parse(profilesDuringRun!);
            Assert.Equal(JsonValueKind.Object, document.RootElement.GetProperty("profiles").ValueKind);
            Assert.True(document.RootElement.GetProperty("profiles").TryGetProperty(VersionId, out _));
            Assert.Equal(VersionId, document.RootElement.GetProperty("selectedProfile").GetString());
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenLauncherProfilesCorrupt_FailsWithoutRunningInstaller()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        ForgeFixture.RegisterInstaller(handler);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(game, "launcher_profiles.json"), "not-valid-json");
            runner.Handler = (_, _, gameDirectory, onLine) => ForgeFixture.InstallSucceeded(gameDirectory, onLine);

            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("launcher_profiles.json", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(0, runner.Calls);
            Assert.False(ForgeFixture.HasForgeVersionJson(game));
            Assert.DoesNotContain(handler.Requests, url => url.Contains("installer.jar", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenNoSuitableJava_FailsBeforeDownloadingInstaller()
    {
        var (service, java, runner, installService, handler) = CreateServices();
        ForgeFixture.RegisterInstaller(handler);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            java.Runtimes.Clear();
            java.Runtimes.Add(GameFixtures.Java("C:\\fake\\java17\\bin\\java.exe", 17));

            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("Java 21", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(0, runner.Calls);
            Assert.DoesNotContain(handler.Requests, url => url.Contains("installer.jar", StringComparison.OrdinalIgnoreCase));
            Assert.False(ForgeFixture.HasForgeVersionJson(game));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenInstallerExitsNonZero_FailsWithOutputTail()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        ForgeFixture.RegisterInstaller(handler);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            runner.Handler = (_, _, _, _) => new ForgeInstallerRunResult(1, null, ["There was an error during installation"]);

            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("Forge 安装器运行失败", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Contains("There was an error during installation", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(1, runner.Calls);
            Assert.False(ForgeFixture.HasForgeVersionJson(game));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenInstallerSucceedsWithoutJson_Fails()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        ForgeFixture.RegisterInstaller(handler);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            runner.Handler = (_, _, _, _) => new ForgeInstallerRunResult(0, null, ["Successfully installed client into launcher."]);

            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("未生成", result.ErrorMessage, StringComparison.Ordinal);
            Assert.False(ForgeFixture.HasForgeVersionJson(game));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenTargetIsNotAForgeInstance_FailsWithoutTouchingFiles()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        ForgeFixture.RegisterInstaller(handler);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var targetDirectory = Path.Combine(game, "versions", ForgeFixture.TargetId);
            Directory.CreateDirectory(Path.Combine(targetDirectory, "mods"));
            await File.WriteAllTextAsync(Path.Combine(targetDirectory, "mods", "keep.jar"), "keep-me");
            await File.WriteAllTextAsync(
                Path.Combine(targetDirectory, ForgeFixture.TargetId + ".json"),
                """{ "id": "1.21.8-forge-58.1.26", "type": "release", "mainClass": "net.minecraft.client.main.Main", "minecraftArguments": "--username Foxes", "libraries": [] }""");
            runner.Handler = (_, _, gameDirectory, onLine) => ForgeFixture.InstallSucceeded(gameDirectory, onLine);
            handler.ResetRequests();

            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("不是", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(0, runner.Calls);
            Assert.Equal("keep-me", await File.ReadAllTextAsync(Path.Combine(targetDirectory, "mods", "keep.jar")));
            Assert.DoesNotContain(handler.Requests, url => url.Contains("installer.jar", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenInstallerSha1Mismatch_FailsWithoutRunningInstaller()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            handler.Add(ForgeFixture.InstallerOfficialUrl, ForgeFixture.InstallerBytes);
            handler.AddText(ForgeFixture.InstallerOfficialUrl + ".sha1", new string('0', 40));
            runner.Handler = (_, _, gameDirectory, onLine) => ForgeFixture.InstallSucceeded(gameDirectory, onLine);

            var result = await service.InstallLoaderAsync(Request(game));

            Assert.False(result.Succeeded);
            Assert.Contains("SHA1", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(0, runner.Calls);
            Assert.False(ForgeFixture.HasForgeVersionJson(game));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_Twice_SkipsInstallerAndKeepsJson()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        ForgeFixture.RegisterInstaller(handler);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            runner.Handler = (_, _, gameDirectory, onLine) => ForgeFixture.InstallSucceeded(gameDirectory, onLine);
            var request = Request(game);
            var first = await service.InstallLoaderAsync(request);
            Assert.True(first.Succeeded, first.ErrorMessage);
            var jsonPath = Path.Combine(game, "versions", ForgeFixture.TargetId, ForgeFixture.TargetId + ".json");
            var jsonAfterFirst = await File.ReadAllTextAsync(jsonPath);
            handler.ResetRequests();

            var second = await service.InstallLoaderAsync(request);

            Assert.True(second.Succeeded, second.ErrorMessage);
            Assert.Equal(1, runner.Calls);
            Assert.Equal(jsonAfterFirst, await File.ReadAllTextAsync(jsonPath));
            Assert.DoesNotContain(handler.Requests, url => url.Contains("installer.jar", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WithMirrorSource_DownloadsInstallerFromMirror()
    {
        var (service, _, runner, installService, handler) = CreateServices();
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            ForgeFixture.RegisterInstaller(handler, official: false, mirror: true);
            handler.ResetRequests();
            runner.Handler = (_, _, gameDirectory, onLine) => ForgeFixture.InstallSucceeded(gameDirectory, onLine);

            var result = await service.InstallLoaderAsync(Request(game, source: DownloadSource.Bmclapi));

            Assert.True(result.Succeeded, result.ErrorMessage);
            Assert.Contains(ForgeFixture.InstallerMirrorUrl, handler.Requests);
            Assert.DoesNotContain(ForgeFixture.InstallerOfficialUrl, handler.Requests);
            Assert.Equal(1, runner.Calls);
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WithCustomVersionId_FailsValidation()
    {
        var (service, _, runner, _, handler) = CreateServices();
        var request = Request(Path.Combine(Path.GetTempPath(), "foxes-unused")) with { VersionId = "MyForge" };

        var result = await service.InstallLoaderAsync(request);

        Assert.False(result.Succeeded);
        Assert.Contains("固定的版本名", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(0, runner.Calls);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GetLoaderVersionsAsync_WithNonForgeLoader_Throws()
    {
        var (service, _, _, _, _) = CreateServices();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetLoaderVersionsAsync(VersionId, GameLoaderKind.Fabric));
    }
}
