using System.Text;
using System.Text.Json;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class FabricLoaderInstallServiceTests
{
    private const string VersionId = "1.21.8";
    private const string LoaderVersion = "0.20.1";
    private const string TargetId = "1.21.8-fabric-0.20.1";
    private const string ListUrl = "https://meta.fabricmc.net/v2/versions/loader/1.21.8";
    private const string ProfileUrl = "https://meta.fabricmc.net/v2/versions/loader/1.21.8/0.20.1/profile/json";

    private static readonly string[] LibraryPaths =
    [
        "org/ow2/asm/asm/9.10.1/asm-9.10.1.jar",
        "net/fabricmc/intermediary/1.21.8/intermediary-1.21.8.jar",
        "net/fabricmc/fabric-loader/0.20.1/fabric-loader-0.20.1.jar"
    ];

    private const string ListJson = """
        [
          { "loader": { "version": "0.20.1", "stable": true }, "intermediary": { "version": "1.21.8" } },
          { "loader": { "version": "0.20.0", "stable": false }, "intermediary": { "version": "1.21.8" } },
          { "loader": { "version": "0.19.5-beta.1", "stable": false }, "intermediary": { "version": "1.21.8" } }
        ]
        """;

    private const string ProfileJson = """
        {
          "id": "fabric-loader-0.20.1-1.21.8",
          "inheritsFrom": "1.21.8",
          "releaseTime": "2027-01-02T00:00:00+00:00",
          "time": "2027-01-02T00:00:00+00:00",
          "type": "release",
          "mainClass": "net.fabricmc.loader.impl.launch.knot.KnotClient",
          "arguments": {
            "game": [],
            "jvm": ["-XX:+UnlockDiagnosticVMOptions", "-XX:-UseBASE64Intrinsics", "-DFabricMcEmu= net.minecraft.client.main.Main "]
          },
          "libraries": [
            { "name": "org.ow2.asm:asm:9.10.1", "url": "https://maven.fabricmc.net/", "sha1": "ada2141c0cc52ee8f5c48cd5fa4ce0e794f22236", "size": 126151 },
            { "name": "net.fabricmc:intermediary:1.21.8", "url": "https://maven.fabricmc.net/" },
            { "name": "net.fabricmc:fabric-loader:0.20.1", "url": "https://maven.fabricmc.net/" }
          ]
        }
        """;

    private static string LibraryUrl(string path) => "https://maven.fabricmc.net/" + path;
    private static string MirrorLibraryUrl(string path) => "https://bmclapi2.bangbang93.com/maven/" + path;
    private static byte[] LibraryBytes(string path) => Encoding.UTF8.GetBytes("fabric-lib:" + path);

    private static void RegisterFabric(
        StubHttpMessageHandler handler,
        string profileJson = ProfileJson,
        bool official = true,
        bool mirror = true)
    {
        handler.AddText(ListUrl, ListJson);
        handler.AddText(ProfileUrl, profileJson);

        foreach (var path in LibraryPaths)
        {
            if (official)
                handler.Add(LibraryUrl(path), LibraryBytes(path));
            if (mirror)
                handler.Add(MirrorLibraryUrl(path), LibraryBytes(path));
        }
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
        // 把 temp 的生命周期挂到返回目录上：测试结束时由调用方删除父目录。
        return game;
    }

    private static void DeleteGame(string game)
    {
        var root = Directory.GetParent(game)?.FullName;
        if (root is not null && Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    [Fact]
    public async Task GetLoaderVersionsAsync_MapsStableFlagsInMetaOrder()
    {
        var handler = new StubHttpMessageHandler();
        RegisterFabric(handler);
        var service = new FabricLoaderInstallService(
            new StubHttpClientFactory(handler),
            new GameInstallService(new StubHttpClientFactory(handler), NullLogger<GameInstallService>.Instance),
            NullLogger<FabricLoaderInstallService>.Instance);

        var versions = await service.GetLoaderVersionsAsync(VersionId, GameLoaderKind.Fabric);

        Assert.Equal(3, versions.Count);
        Assert.Equal("0.20.1", versions[0].Version);
        Assert.True(versions[0].IsStable);
        Assert.Equal("1.21.8", versions[0].MinecraftVersion);
        Assert.Equal(GameLoaderKind.Fabric, versions[0].Loader);
        Assert.False(versions[1].IsStable);
        Assert.Equal("0.19.5-beta.1", versions[2].Version);
        Assert.Equal([ListUrl], handler.Requests);
    }

    [Fact]
    public async Task GetLoaderVersionsAsync_WhenMetaReturns404_ReturnsEmptyList()
    {
        var handler = new StubHttpMessageHandler();
        var service = new FabricLoaderInstallService(
            new StubHttpClientFactory(handler),
            new GameInstallService(new StubHttpClientFactory(handler), NullLogger<GameInstallService>.Instance),
            NullLogger<FabricLoaderInstallService>.Instance);

        var versions = await service.GetLoaderVersionsAsync("1.0.0", GameLoaderKind.Fabric);

        Assert.Empty(versions);
    }

    [Fact]
    public async Task GetLoaderVersionsAsync_WhenLoaderIsNotFabric_Throws()
    {
        var handler = new StubHttpMessageHandler();
        var service = new FabricLoaderInstallService(
            new StubHttpClientFactory(handler),
            new GameInstallService(new StubHttpClientFactory(handler), NullLogger<GameInstallService>.Instance),
            NullLogger<FabricLoaderInstallService>.Instance);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetLoaderVersionsAsync(VersionId, GameLoaderKind.Forge));
    }

    [Fact]
    public async Task InstallLoaderAsync_WritesProfilePreservingJvmArguments_InstallsFabricLibraries_AndPassesPreflight()
    {
        var handler = new StubHttpMessageHandler();
        RegisterFabric(handler);
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = new FabricLoaderInstallService(factory, installService, NullLogger<FabricLoaderInstallService>.Instance);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var parentJsonPath = Path.Combine(game, "versions", VersionId, VersionId + ".json");
            var parentJsonBefore = await File.ReadAllTextAsync(parentJsonPath);
            var progress = new RecordingProgress<InstallProgress>();

            var result = await service.InstallLoaderAsync(new LoaderInstallRequest
            {
                GameDirectory = game,
                MinecraftVersion = VersionId,
                Loader = GameLoaderKind.Fabric,
                LoaderVersion = LoaderVersion,
                DownloadSource = DownloadSource.Official
            }, progress);

            Assert.True(result.Succeeded, result.ErrorMessage);
            Assert.Equal(TargetId, result.VersionId);

            var targetDir = Path.Combine(game, "versions", TargetId);
            var targetJsonPath = Path.Combine(targetDir, TargetId + ".json");
            Assert.True(File.Exists(targetJsonPath));
            Assert.False(File.Exists(Path.Combine(targetDir, TargetId + ".jar")));

            using (var document = JsonDocument.Parse(await File.ReadAllTextAsync(targetJsonPath)))
            {
                var root = document.RootElement;
                Assert.Equal(TargetId, root.GetProperty("id").GetString());
                Assert.Equal(VersionId, root.GetProperty("inheritsFrom").GetString());
                Assert.Equal("net.fabricmc.loader.impl.launch.knot.KnotClient", root.GetProperty("mainClass").GetString());
                var jvm = root.GetProperty("arguments").GetProperty("jvm").EnumerateArray().Select(item => item.GetString()).ToList();
                Assert.Contains("-XX:+UnlockDiagnosticVMOptions", jvm);
                Assert.Contains("-XX:-UseBASE64Intrinsics", jvm);
                Assert.Contains("-DFabricMcEmu= net.minecraft.client.main.Main ", jvm);
                Assert.Equal(3, root.GetProperty("libraries").GetArrayLength());
            }

            foreach (var path in LibraryPaths)
            {
                var localPath = Path.Combine(game, "libraries", path.Replace('/', Path.DirectorySeparatorChar));
                Assert.True(File.Exists(localPath), "missing " + path);
                Assert.Equal(LibraryBytes(path), await File.ReadAllBytesAsync(localPath));
            }

            // 原版目录未被修改，原版客户端 jar 仍保留。
            Assert.Equal(parentJsonBefore, await File.ReadAllTextAsync(parentJsonPath));
            Assert.True(File.Exists(Path.Combine(game, "versions", VersionId, VersionId + ".jar")));
            Assert.Empty(Directory.EnumerateFiles(game, "*foxes-tmp*", SearchOption.AllDirectories));

            Assert.Contains(progress.Values, entry => entry.Message.Contains("Fabric", StringComparison.Ordinal));
            Assert.Contains(progress.Values, entry => entry.Stage == InstallStage.VersionFiles);
            Assert.Equal(InstallStage.Completed, progress.Values.Last().Stage);

            // 真实启动后端应能识别为新 Fabric 版本，并通过启动前检查。
            using var launcher = new ProjBobcatGameLauncher(new FakeJavaRuntimeProvider(), NullLogger<ProjBobcatGameLauncher>.Instance);
            var installed = await launcher.GetInstalledVersionsAsync(game);
            Assert.Equal(2, installed.Count);
            var fabric = installed.Single(version => version.Id == TargetId);
            Assert.Equal(GameLoaderKind.Fabric, fabric.Loader);
            Assert.Equal(VersionId, fabric.MinecraftVersion);
            Assert.False(fabric.IsBroken);

            var preflight = await launcher.CheckPreflightAsync(new LaunchPreflightRequest
            {
                GameDirectory = game,
                VersionId = TargetId,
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
    public async Task InstallLoaderAsync_Twice_IsIdempotentAndSkipsExistingFiles()
    {
        var handler = new StubHttpMessageHandler();
        RegisterFabric(handler);
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = new FabricLoaderInstallService(factory, installService, NullLogger<FabricLoaderInstallService>.Instance);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var request = new LoaderInstallRequest
            {
                GameDirectory = game,
                MinecraftVersion = VersionId,
                Loader = GameLoaderKind.Fabric,
                LoaderVersion = LoaderVersion,
                DownloadSource = DownloadSource.Official
            };
            var first = await service.InstallLoaderAsync(request);
            Assert.True(first.Succeeded, first.ErrorMessage);
            var targetJsonPath = Path.Combine(game, "versions", TargetId, TargetId + ".json");
            var jsonAfterFirst = await File.ReadAllTextAsync(targetJsonPath);
            handler.ResetRequests();

            var second = await service.InstallLoaderAsync(request);

            Assert.True(second.Succeeded, second.ErrorMessage);
            Assert.Equal(0, second.DownloadedFiles);
            Assert.True(second.SkippedFiles > 0);
            Assert.Equal(jsonAfterFirst, await File.ReadAllTextAsync(targetJsonPath));
            Assert.DoesNotContain(handler.Requests, url => url.StartsWith("https://maven.fabricmc.net/", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenTargetIsNotAFabricInstance_FailsWithoutTouchingExistingFiles()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = new FabricLoaderInstallService(factory, installService, NullLogger<FabricLoaderInstallService>.Instance);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var targetDir = Path.Combine(game, "versions", TargetId);
            Directory.CreateDirectory(Path.Combine(targetDir, "mods"));
            await File.WriteAllTextAsync(Path.Combine(targetDir, "mods", "keep.jar"), "keep-me");
            var otherJson = """
                { "id": "1.21.8-fabric-0.20.1", "type": "release", "mainClass": "net.minecraft.client.main.Main", "minecraftArguments": "--username Foxes", "libraries": [] }
                """;
            await File.WriteAllTextAsync(Path.Combine(targetDir, TargetId + ".json"), otherJson);
            handler.ResetRequests();

            var result = await service.InstallLoaderAsync(new LoaderInstallRequest
            {
                GameDirectory = game,
                MinecraftVersion = VersionId,
                Loader = GameLoaderKind.Fabric,
                LoaderVersion = LoaderVersion,
                DownloadSource = DownloadSource.Official
            });

            Assert.False(result.Succeeded);
            Assert.Contains("不是", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Contains("Fabric", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal("keep-me", await File.ReadAllTextAsync(Path.Combine(targetDir, "mods", "keep.jar")));
            Assert.Equal(otherJson, await File.ReadAllTextAsync(Path.Combine(targetDir, TargetId + ".json")));
            Assert.DoesNotContain(handler.Requests, url => url.Contains("meta.fabricmc.net", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenTargetDirectoryHasNoJson_FailsWithoutDeletingFiles()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = new FabricLoaderInstallService(factory, installService, NullLogger<FabricLoaderInstallService>.Instance);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var targetDir = Path.Combine(game, "versions", TargetId);
            Directory.CreateDirectory(Path.Combine(targetDir, "saves"));
            await File.WriteAllTextAsync(Path.Combine(targetDir, "saves", "world.txt"), "precious");

            var result = await service.InstallLoaderAsync(new LoaderInstallRequest
            {
                GameDirectory = game,
                MinecraftVersion = VersionId,
                Loader = GameLoaderKind.Fabric,
                LoaderVersion = LoaderVersion,
                DownloadSource = DownloadSource.Official
            });

            Assert.False(result.Succeeded);
            Assert.Contains("没有同名版本 JSON", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal("precious", await File.ReadAllTextAsync(Path.Combine(targetDir, "saves", "world.txt")));
            Assert.False(File.Exists(Path.Combine(targetDir, TargetId + ".json")));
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
        var handler = new StubHttpMessageHandler();
        RegisterFabric(handler);
        var factory = new StubHttpClientFactory(handler);
        var service = new FabricLoaderInstallService(
            factory,
            new GameInstallService(factory, NullLogger<GameInstallService>.Instance),
            NullLogger<FabricLoaderInstallService>.Instance);

        var result = await service.InstallLoaderAsync(new LoaderInstallRequest
        {
            GameDirectory = Path.Combine(temp.Path, ".minecraft"),
            MinecraftVersion = VersionId,
            Loader = GameLoaderKind.Fabric,
            LoaderVersion = LoaderVersion,
            DownloadSource = DownloadSource.Official
        });

        Assert.False(result.Succeeded);
        Assert.Contains("请先安装", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenLoaderVersionIsUnsupported_Fails()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = new FabricLoaderInstallService(factory, installService, NullLogger<FabricLoaderInstallService>.Instance);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var result = await service.InstallLoaderAsync(new LoaderInstallRequest
            {
                GameDirectory = game,
                MinecraftVersion = VersionId,
                Loader = GameLoaderKind.Fabric,
                LoaderVersion = "9.9.9",
                DownloadSource = DownloadSource.Official
            });

            Assert.False(result.Succeeded);
            Assert.Contains("不支持", result.ErrorMessage, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(game, "versions", "1.21.8-fabric-9.9.9")));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenProfileInheritsOtherVersion_Fails()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = new FabricLoaderInstallService(factory, installService, NullLogger<FabricLoaderInstallService>.Instance);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            RegisterFabric(handler, ProfileJson.Replace("\"inheritsFrom\": \"1.21.8\"", "\"inheritsFrom\": \"1.20.1\"", StringComparison.Ordinal));

            var result = await service.InstallLoaderAsync(new LoaderInstallRequest
            {
                GameDirectory = game,
                MinecraftVersion = VersionId,
                Loader = GameLoaderKind.Fabric,
                LoaderVersion = LoaderVersion,
                DownloadSource = DownloadSource.Official
            });

            Assert.False(result.Succeeded);
            Assert.Contains("不匹配", result.ErrorMessage, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(game, "versions", TargetId)));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WithMirrorSource_DownloadsFabricLibrariesFromMirror()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = new FabricLoaderInstallService(factory, installService, NullLogger<FabricLoaderInstallService>.Instance);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            // 原版已安装；只注册镜像的 Fabric 库，确保加载器库走 BMCLAPI。
            RegisterFabric(handler, official: false, mirror: true);
            handler.ResetRequests();

            var result = await service.InstallLoaderAsync(new LoaderInstallRequest
            {
                GameDirectory = game,
                MinecraftVersion = VersionId,
                Loader = GameLoaderKind.Fabric,
                LoaderVersion = LoaderVersion,
                DownloadSource = DownloadSource.Bmclapi
            });

            Assert.True(result.Succeeded, result.ErrorMessage);
            Assert.Contains(handler.Requests, url => url == MirrorLibraryUrl(LibraryPaths[0]));
            Assert.DoesNotContain(handler.Requests, url => url.StartsWith("https://maven.fabricmc.net/", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(LibraryBytes(LibraryPaths[0]), await File.ReadAllBytesAsync(Path.Combine(game, "libraries", LibraryPaths[0].Replace('/', Path.DirectorySeparatorChar))));
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WithUnsupportedLoaderKind_FailsValidation()
    {
        using var temp = new TempDirectory();
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var service = new FabricLoaderInstallService(
            factory,
            new GameInstallService(factory, NullLogger<GameInstallService>.Instance),
            NullLogger<FabricLoaderInstallService>.Instance);

        var result = await service.InstallLoaderAsync(new LoaderInstallRequest
        {
            GameDirectory = Path.Combine(temp.Path, ".minecraft"),
            MinecraftVersion = VersionId,
            Loader = GameLoaderKind.Forge,
            LoaderVersion = LoaderVersion
        });

        Assert.False(result.Succeeded);
        Assert.Contains("Fabric", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }
}
