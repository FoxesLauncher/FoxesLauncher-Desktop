using System.Net;
using System.Text;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class GameInstallServiceTests
{
    private static GameInstallService CreateService(StubHttpMessageHandler handler) =>
        new(new StubHttpClientFactory(handler), NullLogger<GameInstallService>.Instance);

    [Fact]
    public async Task GetAvailableVersionsAsync_MapsLatestFlagsAndUsesMirrorManifest()
    {
        var handler = new StubHttpMessageHandler();
        var manifest = """
            {
              "latest": { "release": "1.21.8", "snapshot": "26w01a" },
              "versions": [
                { "id": "1.21.8", "type": "release", "url": "https://piston-meta.mojang.com/v1/packages/a/1.21.8.json", "releaseTime": "2025-07-17T12:00:00+00:00" },
                { "id": "26w01a", "type": "snapshot", "url": "https://piston-meta.mojang.com/v1/packages/b/26w01a.json", "releaseTime": "2027-01-01T12:00:00+00:00" }
              ]
            }
            """;
        handler.AddText(InstallFixture.ManifestUrlMirror, manifest);
        var service = CreateService(handler);

        var versions = await service.GetAvailableVersionsAsync(DownloadSource.Bmclapi);

        Assert.Equal(2, versions.Count);
        Assert.Equal("1.21.8", versions[0].Id);
        Assert.True(versions[0].IsLatestRelease);
        Assert.False(versions[0].IsLatestSnapshot);
        Assert.Equal("release", versions[0].Type);
        Assert.Equal("26w01a", versions[1].Id);
        Assert.True(versions[1].IsLatestSnapshot);
        Assert.Equal(["https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json"], handler.Requests);
    }

    [Fact]
    public async Task InstallVersionAsync_DownloadsVersionJarLibrariesAssets_AndPassesPreflight()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var fixture = new InstallFixture();
        var handler = new StubHttpMessageHandler();
        fixture.Register(handler);
        var service = CreateService(handler);
        var progress = new RecordingProgress<InstallProgress>();

        var result = await service.InstallVersionAsync(
            new InstallVersionRequest { GameDirectory = game, VersionId = InstallFixture.VersionId, DownloadSource = DownloadSource.Official },
            progress);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(InstallFixture.VersionId, result.VersionId);
        Assert.Equal(5, result.DownloadedFiles);
        Assert.Equal(0, result.SkippedFiles);
        Assert.Equal(0, result.FailedFiles);

        var versionDir = Path.Combine(game, "versions", InstallFixture.VersionId);
        Assert.Equal(fixture.ClientJar, await File.ReadAllBytesAsync(Path.Combine(versionDir, InstallFixture.VersionId + ".jar")));
        Assert.Equal(fixture.LibraryJar, await File.ReadAllBytesAsync(Path.Combine(game, "libraries", InstallFixture.LibraryPath)));
        Assert.Equal(fixture.AssetA, await File.ReadAllBytesAsync(Path.Combine(game, "assets", "objects", fixture.AssetASha1[..2], fixture.AssetASha1)));
        Assert.Equal(fixture.AssetB, await File.ReadAllBytesAsync(Path.Combine(game, "assets", "objects", fixture.AssetBSha1[..2], fixture.AssetBSha1)));
        Assert.True(File.Exists(Path.Combine(game, "assets", "indexes", "26.json")));
        Assert.True(File.Exists(Path.Combine(versionDir, "1.21.8.json")));
        Assert.Empty(Directory.EnumerateFiles(game, "*foxes-tmp*", SearchOption.AllDirectories));

        Assert.Contains(progress.Values, entry => entry.Stage == InstallStage.VersionFiles);
        Assert.Contains(progress.Values, entry => entry.Stage == InstallStage.Assets);
        var completed = progress.Values.Last();
        Assert.Equal(InstallStage.Completed, completed.Stage);
        Assert.Equal(1d, completed.Fraction);
        Assert.Equal(5, completed.CompletedFiles);
        Assert.Equal(5, completed.TotalFiles);

        // 安装结果应能被真实的启动后端识别，并通过启动前检查。
        using var launcher = new ProjBobcatGameLauncher(new FakeJavaRuntimeProvider(), NullLogger<ProjBobcatGameLauncher>.Instance);
        var installed = await launcher.GetInstalledVersionsAsync(game);
        var version = Assert.Single(installed);
        Assert.Equal(InstallFixture.VersionId, version.Id);
        Assert.Equal(GameLoaderKind.Vanilla, version.Loader);
        Assert.False(version.IsBroken);

        var preflight = await launcher.CheckPreflightAsync(new LaunchPreflightRequest
        {
            GameDirectory = game,
            VersionId = InstallFixture.VersionId,
            VersionIsolationMode = VersionIsolationMode.Auto
        });
        Assert.Empty(preflight.Errors);
        Assert.Empty(preflight.Warnings);
        Assert.False(preflight.CanRepair);
    }

    [Fact]
    public async Task InstallVersionAsync_WithMirrorSource_UsesMirrorForEveryRequest()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var fixture = new InstallFixture();
        var handler = new StubHttpMessageHandler();
        fixture.Register(handler, official: false, mirror: true);
        var service = CreateService(handler);

        var result = await service.InstallVersionAsync(
            new InstallVersionRequest { GameDirectory = game, VersionId = InstallFixture.VersionId, DownloadSource = DownloadSource.Bmclapi });

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(5, result.DownloadedFiles);
        Assert.NotEmpty(handler.Requests);
        Assert.All(handler.Requests, url => Assert.StartsWith("https://bmclapi2.bangbang93.com/", url, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(fixture.ClientJar, await File.ReadAllBytesAsync(Path.Combine(game, "versions", InstallFixture.VersionId, InstallFixture.VersionId + ".jar")));
    }

    [Fact]
    public async Task InstallVersionAsync_WithMirrorSource_FallsBackToOfficialWhenMirrorFails()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var fixture = new InstallFixture();
        var handler = new StubHttpMessageHandler();
        fixture.Register(handler, official: true, mirror: false);
        var service = CreateService(handler);

        var result = await service.InstallVersionAsync(
            new InstallVersionRequest { GameDirectory = game, VersionId = InstallFixture.VersionId, DownloadSource = DownloadSource.Bmclapi });

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Contains(handler.Requests, url => url.StartsWith("https://bmclapi2.bangbang93.com/", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(handler.Requests, url => url.Contains("libraries.minecraft.net", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task CompleteResourcesAsync_RepairsMissingAndCorruptedFiles_AndSkipsValidOnes()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var fixture = new InstallFixture();
        var handler = new StubHttpMessageHandler();
        fixture.Register(handler);
        var service = CreateService(handler);
        var install = await service.InstallVersionAsync(new InstallVersionRequest
        {
            GameDirectory = game,
            VersionId = InstallFixture.VersionId,
            DownloadSource = DownloadSource.Official
        });
        Assert.True(install.Succeeded, install.ErrorMessage);

        var versionDir = Path.Combine(game, "versions", InstallFixture.VersionId);
        var clientPath = Path.Combine(versionDir, InstallFixture.VersionId + ".jar");
        var libraryPath = Path.Combine(game, "libraries", InstallFixture.LibraryPath);
        var assetAPath = Path.Combine(game, "assets", "objects", fixture.AssetASha1[..2], fixture.AssetASha1);
        var assetBPath = Path.Combine(game, "assets", "objects", fixture.AssetBSha1[..2], fixture.AssetBSha1);
        await File.WriteAllTextAsync(clientPath, "corrupted client jar");
        File.Delete(libraryPath);
        File.Delete(assetAPath);
        handler.ResetRequests();

        var progress = new RecordingProgress<InstallProgress>();
        var repair = await service.CompleteResourcesAsync(new CompleteResourcesRequest
        {
            GameDirectory = game,
            VersionId = InstallFixture.VersionId,
            DownloadSource = DownloadSource.Official
        }, progress);

        Assert.True(repair.Succeeded, repair.ErrorMessage);
        Assert.Equal(3, repair.DownloadedFiles);
        Assert.Equal(1, repair.SkippedFiles);
        Assert.Equal(0, repair.FailedFiles);
        Assert.Equal(fixture.ClientJar, await File.ReadAllBytesAsync(clientPath));
        Assert.Equal(fixture.LibraryJar, await File.ReadAllBytesAsync(libraryPath));
        Assert.Equal(fixture.AssetA, await File.ReadAllBytesAsync(assetAPath));

        // 已存在且校验通过的文件不应再次请求。
        Assert.DoesNotContain(handler.Requests, url => url.Contains(fixture.AssetBSha1, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(handler.Requests, url => url.EndsWith("/26.json", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(handler.Requests, url => url.Contains("version_manifest", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(InstallStage.Completed, progress.Values.Last().Stage);
    }

    [Fact]
    public async Task CompleteResourcesAsync_WhenSha1Mismatch_FailsWithoutLeavingCorruptFile()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var fixture = new InstallFixture();
        var handler = new StubHttpMessageHandler();
        fixture.Register(handler, official: true, mirror: false);
        handler.Add(InstallFixture.LibraryUrlOfficial, Encoding.UTF8.GetBytes("tampered library content"));
        var service = CreateService(handler);

        var result = await service.InstallVersionAsync(new InstallVersionRequest
        {
            GameDirectory = game,
            VersionId = InstallFixture.VersionId,
            DownloadSource = DownloadSource.Official
        });

        Assert.False(result.Succeeded);
        Assert.Equal(1, result.FailedFiles);
        Assert.Contains("下载失败", result.ErrorMessage, StringComparison.Ordinal);
        var libraryPath = Path.Combine(game, "libraries", InstallFixture.LibraryPath);
        Assert.False(File.Exists(libraryPath));
        Assert.Empty(Directory.EnumerateFiles(game, "*foxes-tmp*", SearchOption.AllDirectories));
        // 其余文件仍应完成，用户重试时只需补下失败项。
        Assert.True(File.Exists(Path.Combine(game, "versions", InstallFixture.VersionId, InstallFixture.VersionId + ".jar")));
        Assert.Equal(2, handler.Requests.Count(url => url == InstallFixture.LibraryUrlOfficial));
    }

    [Fact]
    public async Task InstallVersionAsync_WhenExistingValidJsonExists_PreservesItAndCompletesResources()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var fixture = new InstallFixture();
        var handler = new StubHttpMessageHandler();
        fixture.Register(handler);
        var versionDir = Path.Combine(game, "versions", InstallFixture.VersionId);
        Directory.CreateDirectory(versionDir);
        var customJson = fixture.VersionJson.Replace(
            "\"type\": \"release\",",
            "\"type\": \"release\",\n  \"note\": \"custom\",",
            StringComparison.Ordinal);
        await File.WriteAllTextAsync(Path.Combine(versionDir, InstallFixture.VersionId + ".json"), customJson);
        var service = CreateService(handler);

        var result = await service.InstallVersionAsync(new InstallVersionRequest
        {
            GameDirectory = game,
            VersionId = InstallFixture.VersionId,
            DownloadSource = DownloadSource.Official
        });

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(customJson, await File.ReadAllTextAsync(Path.Combine(versionDir, InstallFixture.VersionId + ".json")));
        Assert.True(File.Exists(Path.Combine(versionDir, InstallFixture.VersionId + ".jar")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("../evil")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("..")]
    public async Task InstallVersionAsync_WithUnsafeVersionId_FailsWithoutAnyRequest(string versionId)
    {
        using var temp = new TempDirectory();
        var handler = new StubHttpMessageHandler();
        var service = CreateService(handler);

        var result = await service.InstallVersionAsync(new InstallVersionRequest
        {
            GameDirectory = Path.Combine(temp.Path, ".minecraft"),
            VersionId = versionId,
            DownloadSource = DownloadSource.Official
        });

        Assert.False(result.Succeeded);
        Assert.Empty(handler.Requests);
        Assert.Empty(Directory.EnumerateFileSystemEntries(temp.Path));
    }

    [Fact]
    public async Task InstallVersionAsync_UnknownVersion_Fails()
    {
        using var temp = new TempDirectory();
        var fixture = new InstallFixture();
        var handler = new StubHttpMessageHandler();
        fixture.Register(handler);
        var service = CreateService(handler);

        var result = await service.InstallVersionAsync(new InstallVersionRequest
        {
            GameDirectory = Path.Combine(temp.Path, ".minecraft"),
            VersionId = "9.9.9",
            DownloadSource = DownloadSource.Official
        });

        Assert.False(result.Succeeded);
        Assert.Contains("未找到", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CompleteResourcesAsync_WhenVersionNotInstalled_Fails()
    {
        using var temp = new TempDirectory();
        var handler = new StubHttpMessageHandler();
        var service = CreateService(handler);

        var result = await service.CompleteResourcesAsync(new CompleteResourcesRequest
        {
            GameDirectory = Path.Combine(temp.Path, ".minecraft"),
            VersionId = "1.20.1",
            DownloadSource = DownloadSource.Official
        });

        Assert.False(result.Succeeded);
        Assert.Contains("未找到版本", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InstallVersionAsync_WhenMirrorIsRateLimited_FallsBackToOfficial()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var fixture = new InstallFixture();
        var handler = new StubHttpMessageHandler();
        fixture.Register(handler);
        handler.Add(InstallFixture.LibraryUrlMirror, Encoding.UTF8.GetBytes("rate limited"), HttpStatusCode.TooManyRequests);
        var service = CreateService(handler);

        var result = await service.InstallVersionAsync(new InstallVersionRequest
        {
            GameDirectory = game,
            VersionId = InstallFixture.VersionId,
            DownloadSource = DownloadSource.Bmclapi
        });

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(2, handler.Requests.Count(url => url == InstallFixture.LibraryUrlMirror));
        Assert.Contains(handler.Requests, url => url == InstallFixture.LibraryUrlOfficial);
        Assert.Equal(fixture.LibraryJar, await File.ReadAllBytesAsync(Path.Combine(game, "libraries", InstallFixture.LibraryPath)));
    }

    [Fact]
    public async Task CompleteResourcesAsync_WhenAssetIndexIdIsUnsafe_FailsWithoutRequestsOrPathEscape()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versionsDirectory = Path.Combine(game, "versions");
        GameFixtures.WriteVersion(versionsDirectory, "evil", """
            {
              "id": "evil",
              "type": "release",
              "mainClass": "net.minecraft.client.main.Main",
              "minecraftArguments": "--username Foxes --version evil",
              "assets": "../../evil",
              "assetIndex": { "id": "../../evil", "url": "https://piston-meta.mojang.com/v1/packages/x/evil.json" },
              "downloads": { "client": { "url": "https://piston-data.mojang.com/v1/objects/x/client.jar", "sha1": "0000000000000000000000000000000000000000", "size": 1 } },
              "libraries": [],
              "javaVersion": { "majorVersion": 17 }
            }
            """);
        GameFixtures.CreateEmptyZip(Path.Combine(versionsDirectory, "evil", "evil.jar"));
        var handler = new StubHttpMessageHandler();
        var service = CreateService(handler);

        var result = await service.CompleteResourcesAsync(new CompleteResourcesRequest
        {
            GameDirectory = game,
            VersionId = "evil",
            DownloadSource = DownloadSource.Official
        });

        Assert.False(result.Succeeded);
        Assert.Contains("资源索引 ID", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
        Assert.False(Directory.Exists(Path.Combine(game, "assets")));
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "evil")));
    }

    [Fact]
    public async Task InstallVersionAsync_WhenVersionJsonLacksClientDownload_Fails()
    {
        using var temp = new TempDirectory();
        var fixture = new InstallFixture();
        var badVersionJson = fixture.VersionJson.Replace(
            "\"downloads\": {\n    \"client\": {\n      \"url\": \"" + fixture.ClientUrlOfficial + "\",\n      \"sha1\": \"" + fixture.ClientSha1 + "\",\n      \"size\": " + fixture.ClientJar.Length + "\n    }\n  },",
            "\"downloads\": {},",
            StringComparison.Ordinal);
        Assert.NotEqual(fixture.VersionJson, badVersionJson);
        var handler = new StubHttpMessageHandler();
        fixture.Register(handler);
        handler.AddText(InstallFixture.VersionJsonUrlOfficial, badVersionJson);
        var service = CreateService(handler);

        var result = await service.InstallVersionAsync(new InstallVersionRequest
        {
            GameDirectory = Path.Combine(temp.Path, ".minecraft"),
            VersionId = InstallFixture.VersionId,
            DownloadSource = DownloadSource.Official
        });

        Assert.False(result.Succeeded);
        Assert.Contains("客户端下载信息", result.ErrorMessage, StringComparison.Ordinal);
    }
}
