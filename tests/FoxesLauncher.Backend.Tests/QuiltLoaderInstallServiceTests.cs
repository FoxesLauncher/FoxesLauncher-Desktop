using System.Text;
using System.Text.Json;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class QuiltLoaderInstallServiceTests
{
    private const string VersionId = "1.21.8";
    private const string LoaderVersion = "0.30.2";
    private const string TargetId = "1.21.8-quilt-0.30.2";
    private const string ListUrl = "https://meta.quiltmc.org/v3/versions/loader/1.21.8";
    private const string ProfileUrl = "https://meta.quiltmc.org/v3/versions/loader/1.21.8/0.30.2/profile/json";

    private static readonly string[] LibraryPaths =
    [
        "org/quiltmc/quilt-json5/1.0.4+final/quilt-json5-1.0.4+final.jar",
        "net/fabricmc/sponge-mixin/0.17.4+mixin.0.8.7/sponge-mixin-0.17.4+mixin.0.8.7.jar",
        "org/ow2/asm/asm/9.10.1/asm-9.10.1.jar"
    ];

    private const string ListJson = """
        [
          { "loader": { "version": "0.29.1" } },
          { "loader": { "version": "0.31.0-beta.1" } },
          { "loader": { "version": "0.30.2" } },
          { "loader": { "version": "0.30.1" } },
          { "loader": { "version": "0.28.0" } }
        ]
        """;

    private const string ProfileJson = """
        {
          "id": "quilt-loader-0.30.2-1.21.8",
          "inheritsFrom": "1.21.8",
          "time": "2027-01-02T00:00:00+00:00",
          "releaseTime": "2027-01-02T00:00:00+00:00",
          "type": "release",
          "mainClass": "org.quiltmc.loader.impl.launch.knot.KnotClient",
          "arguments": {
            "game": [],
            "jvm": ["-XX:+UnlockDiagnosticVMOptions", "-XX:-UseBASE64Intrinsics"]
          },
          "libraries": [
            { "name": "net.fabricmc:sponge-mixin:0.17.4+mixin.0.8.7", "url": "https://maven.fabricmc.net/" },
            { "name": "org.quiltmc:quilt-json5:1.0.4+final", "url": "https://maven.quiltmc.org/repository/release/" },
            { "name": "org.ow2.asm:asm:9.10.1", "url": "https://maven.fabricmc.net/" }
          ]
        }
        """;

    private static string OfficialLibraryUrl(string path) => path.Contains("quiltmc", StringComparison.Ordinal)
        ? "https://maven.quiltmc.org/repository/release/" + path
        : "https://maven.fabricmc.net/" + path;

    private static string MirrorLibraryUrl(string path) => "https://bmclapi2.bangbang93.com/maven/" + path;

    private static byte[] LibraryBytes(string path) => Encoding.UTF8.GetBytes("quilt-lib:" + path);

    private static void RegisterQuilt(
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
                handler.Add(OfficialLibraryUrl(path), LibraryBytes(path));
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
        return game;
    }

    private static void DeleteGame(string game)
    {
        var root = Directory.GetParent(game)?.FullName;
        if (root is not null && Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    private static QuiltLoaderInstallService CreateService(StubHttpClientFactory factory, GameInstallService installService) =>
        new(factory, installService, NullLogger<QuiltLoaderInstallService>.Instance);

    [Fact]
    public async Task GetLoaderVersionsAsync_SortsStableFirstAndMarksPrerelease()
    {
        var handler = new StubHttpMessageHandler();
        RegisterQuilt(handler);
        var factory = new StubHttpClientFactory(handler);
        var service = CreateService(factory, new GameInstallService(factory, NullLogger<GameInstallService>.Instance));

        var versions = await service.GetLoaderVersionsAsync(VersionId, GameLoaderKind.Quilt);

        // Quilt Meta v3 没有 stable 字段且顺序不固定：稳定版优先、版本号倒序，预发布版排在后面。
        Assert.Equal(["0.30.2", "0.30.1", "0.29.1", "0.28.0", "0.31.0-beta.1"], versions.Select(version => version.Version));
        Assert.True(versions[0].IsStable);
        Assert.False(versions[^1].IsStable);
        Assert.All(versions, version =>
        {
            Assert.Equal(VersionId, version.MinecraftVersion);
            Assert.Equal(GameLoaderKind.Quilt, version.Loader);
        });
        Assert.Equal([ListUrl], handler.Requests);
    }

    [Fact]
    public async Task GetLoaderVersionsAsync_WhenMetaReturns404_ReturnsEmptyList()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var service = CreateService(factory, new GameInstallService(factory, NullLogger<GameInstallService>.Instance));

        var versions = await service.GetLoaderVersionsAsync("1.0.0", GameLoaderKind.Quilt);

        Assert.Empty(versions);
    }

    [Fact]
    public async Task GetLoaderVersionsAsync_WhenLoaderIsNotQuilt_Throws()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var service = CreateService(factory, new GameInstallService(factory, NullLogger<GameInstallService>.Instance));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.GetLoaderVersionsAsync(VersionId, GameLoaderKind.Fabric));
    }

    [Fact]
    public async Task InstallLoaderAsync_WritesQuiltProfile_PreservesJvmArguments_InstallsLibraries_AndPassesPreflight()
    {
        var handler = new StubHttpMessageHandler();
        RegisterQuilt(handler);
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = CreateService(factory, installService);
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
                Loader = GameLoaderKind.Quilt,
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
                Assert.Equal("org.quiltmc.loader.impl.launch.knot.KnotClient", root.GetProperty("mainClass").GetString());
                var jvm = root.GetProperty("arguments").GetProperty("jvm").EnumerateArray().Select(item => item.GetString()).ToList();
                Assert.Contains("-XX:+UnlockDiagnosticVMOptions", jvm);
                Assert.Contains("-XX:-UseBASE64Intrinsics", jvm);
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

            Assert.Contains(progress.Values, entry => entry.Message.Contains("Quilt", StringComparison.Ordinal));
            Assert.Contains(progress.Values, entry => entry.Stage == InstallStage.VersionFiles);
            Assert.Equal(InstallStage.Completed, progress.Values.Last().Stage);

            // 真实启动后端应能识别为新 Quilt 版本，并通过启动前检查。
            using var launcher = new ProjBobcatGameLauncher(new FakeJavaRuntimeProvider(), NullLogger<ProjBobcatGameLauncher>.Instance);
            var installed = await launcher.GetInstalledVersionsAsync(game);
            Assert.Equal(2, installed.Count);
            var quilt = installed.Single(version => version.Id == TargetId);
            Assert.Equal(GameLoaderKind.Quilt, quilt.Loader);
            Assert.Equal(VersionId, quilt.MinecraftVersion);
            Assert.False(quilt.IsBroken);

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
        RegisterQuilt(handler);
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = CreateService(factory, installService);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var request = new LoaderInstallRequest
            {
                GameDirectory = game,
                MinecraftVersion = VersionId,
                Loader = GameLoaderKind.Quilt,
                LoaderVersion = LoaderVersion,
                DownloadSource = DownloadSource.Official
            };
            var first = await service.InstallLoaderAsync(request);
            Assert.True(first.Succeeded, first.ErrorMessage);

            var second = await service.InstallLoaderAsync(request);
            Assert.True(second.Succeeded, second.ErrorMessage);
            Assert.Equal(TargetId, second.VersionId);
            Assert.Equal(0, second.DownloadedFiles);
            Assert.True(second.SkippedFiles > 0);
        }
        finally
        {
            DeleteGame(game);
        }
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenTargetIsNotAQuiltInstance_FailsWithoutTouchingExistingFiles()
    {
        var handler = new StubHttpMessageHandler();
        RegisterQuilt(handler);
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = CreateService(factory, installService);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var targetDir = Path.Combine(game, "versions", TargetId);
            Directory.CreateDirectory(targetDir);
            var targetJsonPath = Path.Combine(targetDir, TargetId + ".json");
            var existingJson = "{\"id\":\"" + TargetId + "\",\"inheritsFrom\":\"" + VersionId + "\",\"mainClass\":\"net.minecraft.client.main.Main\"}";
            await File.WriteAllTextAsync(targetJsonPath, existingJson);
            var marker = Path.Combine(targetDir, "mods", "keep.jar");
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            await File.WriteAllTextAsync(marker, "keep");

            var result = await service.InstallLoaderAsync(new LoaderInstallRequest
            {
                GameDirectory = game,
                MinecraftVersion = VersionId,
                Loader = GameLoaderKind.Quilt,
                LoaderVersion = LoaderVersion
            });

            Assert.False(result.Succeeded);
            Assert.Contains("Quilt", result.ErrorMessage, StringComparison.Ordinal);
            Assert.Equal(existingJson, await File.ReadAllTextAsync(targetJsonPath));
            Assert.True(File.Exists(marker));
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
        var factory = new StubHttpClientFactory(handler);
        var service = CreateService(factory, new GameInstallService(factory, NullLogger<GameInstallService>.Instance));

        var result = await service.InstallLoaderAsync(new LoaderInstallRequest
        {
            GameDirectory = Path.Combine(temp.Path, ".minecraft"),
            MinecraftVersion = VersionId,
            Loader = GameLoaderKind.Quilt,
            LoaderVersion = LoaderVersion
        });

        Assert.False(result.Succeeded);
        Assert.Contains("原版", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("Quilt", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InstallLoaderAsync_WhenLoaderVersionIsUnsupported_Fails()
    {
        var handler = new StubHttpMessageHandler();
        RegisterQuilt(handler);
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = CreateService(factory, installService);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            var result = await service.InstallLoaderAsync(new LoaderInstallRequest
            {
                GameDirectory = game,
                MinecraftVersion = VersionId,
                Loader = GameLoaderKind.Quilt,
                LoaderVersion = "9.9.9"
            });

            Assert.False(result.Succeeded);
            Assert.Contains("不支持", result.ErrorMessage, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(game, "versions", "1.21.8-quilt-9.9.9")));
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
        RegisterQuilt(handler);
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = CreateService(factory, installService);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            RegisterQuilt(handler, ProfileJson.Replace("\"inheritsFrom\": \"1.21.8\"", "\"inheritsFrom\": \"1.20.1\"", StringComparison.Ordinal));

            var result = await service.InstallLoaderAsync(new LoaderInstallRequest
            {
                GameDirectory = game,
                MinecraftVersion = VersionId,
                Loader = GameLoaderKind.Quilt,
                LoaderVersion = LoaderVersion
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
    public async Task InstallLoaderAsync_WithMirrorSource_DownloadsQuiltLibrariesFromMirror()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var installService = new GameInstallService(factory, NullLogger<GameInstallService>.Instance);
        var service = CreateService(factory, installService);
        var game = await InstallVanillaAsync(handler, installService);
        try
        {
            // 原版已安装；只注册镜像的 Quilt 库，确保加载器库走 BMCLAPI。
            RegisterQuilt(handler, official: false, mirror: true);
            handler.ResetRequests();

            var result = await service.InstallLoaderAsync(new LoaderInstallRequest
            {
                GameDirectory = game,
                MinecraftVersion = VersionId,
                Loader = GameLoaderKind.Quilt,
                LoaderVersion = LoaderVersion,
                DownloadSource = DownloadSource.Bmclapi
            });

            Assert.True(result.Succeeded, result.ErrorMessage);
            foreach (var path in LibraryPaths)
                Assert.Contains(handler.Requests, url => url == MirrorLibraryUrl(path));
            Assert.DoesNotContain(handler.Requests, url => url.Contains("maven.fabricmc.net", StringComparison.OrdinalIgnoreCase) || url.Contains("maven.quiltmc.org", StringComparison.OrdinalIgnoreCase));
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
        var service = CreateService(factory, new GameInstallService(factory, NullLogger<GameInstallService>.Instance));

        var result = await service.InstallLoaderAsync(new LoaderInstallRequest
        {
            GameDirectory = Path.Combine(temp.Path, ".minecraft"),
            MinecraftVersion = VersionId,
            Loader = GameLoaderKind.Forge,
            LoaderVersion = LoaderVersion
        });

        Assert.False(result.Succeeded);
        Assert.Contains("Quilt", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }
}
