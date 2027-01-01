using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class ModrinthServiceTests
{
    private const string McVersion = "1.21.8";
    private const string VersionId = "1.21.8-fabric-0.20.1";
    private const string ProjectId = "AANobbMI";
    private const string FileUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/7pwil2dy/sodium-fabric-0.7.3.jar";
    private const string FileName = "sodium-fabric-0.7.3+mc1.21.8.jar";
    private const string ReleaseVersionNumber = "mc1.21.8-0.7.3-fabric";

    // StubHttpMessageHandler 以 request.RequestUri.ToString() 匹配；Uri 会把 facets/loaders 里的 %5B/%22 等规范化，
    // 因此注册与断言时统一用同一规范化形式。
    private static string Canon(string url) => new Uri(url).ToString();

    private static (ModrinthService Service, StubHttpMessageHandler Handler) CreateServices()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var service = new ModrinthService(factory, NullLogger<ModrinthService>.Instance);
        return (service, handler);
    }

    private static string CreateGame(TempDirectory temp, string versionId = VersionId)
    {
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(game, "versions", versionId));
        return game;
    }

    private static ModInstallRequest CreateInstallRequest(
        string game,
        GameLoaderKind loader = GameLoaderKind.Fabric,
        string projectId = ProjectId,
        string minecraftVersion = McVersion,
        string versionId = VersionId) => new()
    {
        GameDirectory = game,
        VersionId = versionId,
        MinecraftVersion = minecraftVersion,
        Loader = loader,
        ProjectId = projectId,
        ProjectTitle = "Sodium"
    };

    private static string SearchJson(params object[] hits) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["hits"] = hits,
            ["total_hits"] = hits.Length
        });

    private static Dictionary<string, object?> SearchHit(
        string projectId,
        string slug,
        string title,
        string description,
        string author,
        long downloads) => new()
    {
        ["project_id"] = projectId,
        ["slug"] = slug,
        ["title"] = title,
        ["description"] = description,
        ["author"] = author,
        ["downloads"] = downloads
    };

    private static Dictionary<string, object?> Version(
        string versionNumber,
        string versionType,
        string fileName,
        string url,
        byte[] bytes,
        string? sha1Override = null,
        long? sizeOverride = null,
        bool primary = true,
        string[]? loaders = null,
        string[]? gameVersions = null) => new()
    {
        ["id"] = "ver-" + versionNumber,
        ["version_number"] = versionNumber,
        ["version_type"] = versionType,
        ["loaders"] = loaders ?? ["fabric"],
        ["game_versions"] = gameVersions ?? [McVersion],
        ["files"] = new object[]
        {
            new Dictionary<string, object?>
            {
                ["primary"] = primary,
                ["filename"] = fileName,
                ["url"] = url,
                ["size"] = sizeOverride ?? bytes.LongLength,
                ["hashes"] = new Dictionary<string, object?>
                {
                    ["sha1"] = sha1Override ?? InstallFixture.Sha1(bytes)
                }
            }
        }
    };

    private static string VersionsJson(params object[] versions) => JsonSerializer.Serialize(versions);

    [Fact]
    public async Task SearchModsAsync_BuildsFacetsTrimsQueryAndParsesHits()
    {
        var (service, handler) = CreateServices();
        var url = Canon(ModrinthService.BuildSearchUrl("sodium", McVersion, GameLoaderKind.Fabric, 8));
        handler.AddText(url, SearchJson(
            SearchHit(ProjectId, "sodium", "Sodium", "Modern rendering engine", "jellysquid3", 272930085),
            SearchHit("PtjYWJkn", "sodium-extra", "Sodium Extra", "Extra options", "FlashyReese", 115909730),
            SearchHit("", "broken", "No project id", "should be skipped", "x", 1)));

        var results = await service.SearchModsAsync("  sodium  ", McVersion, GameLoaderKind.Fabric, 8);

        Assert.Equal(2, results.Count);
        Assert.Equal(ProjectId, results[0].ProjectId);
        Assert.Equal("sodium", results[0].Slug);
        Assert.Equal("Sodium", results[0].Title);
        Assert.Equal("Modern rendering engine", results[0].Description);
        Assert.Equal("jellysquid3", results[0].Author);
        Assert.Equal(272930085, results[0].Downloads);
        Assert.Equal("sodium-extra", results[1].Slug);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(url, request);
        var decoded = Uri.UnescapeDataString(request);
        Assert.Contains("project_type:mod", decoded, StringComparison.Ordinal);
        Assert.Contains("versions:1.21.8", decoded, StringComparison.Ordinal);
        Assert.Contains("categories:fabric", decoded, StringComparison.Ordinal);
        Assert.Contains("query=sodium", decoded, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(GameLoaderKind.Fabric, "fabric")]
    [InlineData(GameLoaderKind.Quilt, "quilt")]
    [InlineData(GameLoaderKind.Forge, "forge")]
    [InlineData(GameLoaderKind.NeoForge, "neoforge")]
    public async Task SearchModsAsync_UsesLoaderFacet(GameLoaderKind loader, string facet)
    {
        var (service, handler) = CreateServices();
        handler.AddText(Canon(ModrinthService.BuildSearchUrl("sodium", McVersion, loader, 8)), SearchJson());

        var results = await service.SearchModsAsync("sodium", McVersion, loader, 8);

        Assert.Empty(results);
        var decoded = Uri.UnescapeDataString(Assert.Single(handler.Requests));
        Assert.Contains($"categories:{facet}", decoded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchModsAsync_WithUnsupportedLoader_ThrowsArgumentException()
    {
        var (service, handler) = CreateServices();

        await Assert.ThrowsAsync<ArgumentException>(() => service.SearchModsAsync("sodium", McVersion, GameLoaderKind.Vanilla));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SearchModsAsync_WithInvalidMinecraftVersion_ThrowsArgumentException()
    {
        var (service, handler) = CreateServices();

        await Assert.ThrowsAsync<ArgumentException>(() => service.SearchModsAsync("sodium", "../1.21.8", GameLoaderKind.Fabric));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SearchModsAsync_WhenHttpFails_ThrowsInvalidOperationException()
    {
        var (service, _) = CreateServices();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SearchModsAsync("sodium", McVersion, GameLoaderKind.Fabric));

        Assert.Contains("搜索 Modrinth 失败", exception.Message, StringComparison.Ordinal);
        Assert.Contains("HTTP 404", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchModsAsync_WithMalformedJson_ThrowsInvalidOperationException()
    {
        var (service, handler) = CreateServices();
        handler.AddText(Canon(ModrinthService.BuildSearchUrl("sodium", McVersion, GameLoaderKind.Fabric, 8)), "not json");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SearchModsAsync("sodium", McVersion, GameLoaderKind.Fabric));

        Assert.Contains("无法解析", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchModsAsync_TruncatesLongDescriptionAndRespectsLimit()
    {
        var (service, handler) = CreateServices();
        var longDescription = new string('a', 300);
        handler.AddText(Canon(ModrinthService.BuildSearchUrl("mod", McVersion, GameLoaderKind.Fabric, 1)), SearchJson(
            SearchHit("p1", "one", "One", longDescription, "a", 1),
            SearchHit("p2", "two", "Two", "second", "b", 2)));

        var results = await service.SearchModsAsync("mod", McVersion, GameLoaderKind.Fabric, 1);

        var project = Assert.Single(results);
        Assert.Equal("p1", project.ProjectId);
        Assert.True(project.Description.Length <= 241);
        Assert.EndsWith("…", project.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InstallLatestAsync_DownloadsPrimaryFileVerifiesAndWritesToMods()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("fake-sodium-jar-content");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, bytes)));
        handler.Add(FileUrl, bytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(FileName, result.FileName);
        Assert.Equal(ReleaseVersionNumber, result.VersionNumber);
        Assert.Equal("release", result.VersionType);
        Assert.Equal(bytes.LongLength, result.BytesDownloaded);
        Assert.False(result.AlreadyInstalled);
        var modsDirectory = Path.Combine(game, "versions", VersionId, "mods");
        var target = Path.Combine(modsDirectory, FileName);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(target));
        Assert.Empty(Directory.GetFiles(modsDirectory, "*.part"));
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)), handler.Requests[0]);
        Assert.Equal(FileUrl, handler.Requests[1]);
    }

    [Fact]
    public async Task InstallLatestAsync_PrefersReleaseOverEarlierBeta()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("release-bytes");
        const string betaUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/beta/sodium-beta.jar";
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(
                Version("0.8.0-beta", "beta", "sodium-beta.jar", betaUrl, bytes),
                Version(ReleaseVersionNumber, "release", FileName, FileUrl, bytes)));
        handler.Add(FileUrl, bytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(FileName, result.FileName);
        Assert.Equal("release", result.VersionType);
        Assert.DoesNotContain(betaUrl, handler.Requests);
    }

    [Fact]
    public async Task InstallLatestAsync_WhenNoRelease_PicksFirstCompatibleVersion()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("beta-bytes");
        const string betaUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/beta/sodium-beta.jar";
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(
                Version("0.8.0-beta", "beta", "sodium-beta.jar", betaUrl, bytes),
                Version("0.7.0-alpha", "alpha", "sodium-alpha.jar", "https://cdn.modrinth.com/data/AANobbMI/versions/alpha/sodium-alpha.jar", bytes)));
        handler.Add(betaUrl, bytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal("sodium-beta.jar", result.FileName);
        Assert.Equal("beta", result.VersionType);
    }

    [Fact]
    public async Task InstallLatestAsync_SkipsDownloadWhenSameFileAlreadyExists()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("already-installed-content");
        var modsDirectory = Path.Combine(game, "versions", VersionId, "mods");
        Directory.CreateDirectory(modsDirectory);
        await File.WriteAllBytesAsync(Path.Combine(modsDirectory, FileName), bytes);
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, bytes)));

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.True(result.AlreadyInstalled);
        Assert.Equal(0, result.BytesDownloaded);
        Assert.DoesNotContain(FileUrl, handler.Requests);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(modsDirectory, FileName)));
    }

    [Fact]
    public async Task InstallLatestAsync_WhenDifferentFileExists_ReturnsFailureAndKeepsExisting()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("new-content");
        var existing = Encoding.UTF8.GetBytes("existing-user-file");
        var modsDirectory = Path.Combine(game, "versions", VersionId, "mods");
        Directory.CreateDirectory(modsDirectory);
        var target = Path.Combine(modsDirectory, FileName);
        await File.WriteAllBytesAsync(target, existing);
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, bytes)));

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("已存在同名文件", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(existing, await File.ReadAllBytesAsync(target));
        Assert.DoesNotContain(FileUrl, handler.Requests);
    }

    [Fact]
    public async Task InstallLatestAsync_WhenSha1Mismatch_ReturnsFailureAndLeavesNoFile()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("tampered-content");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, bytes, sha1Override: new string('0', 40))));
        handler.Add(FileUrl, bytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("SHA1 校验失败", result.ErrorMessage, StringComparison.Ordinal);
        var modsDirectory = Path.Combine(game, "versions", VersionId, "mods");
        Assert.False(File.Exists(Path.Combine(modsDirectory, FileName)));
        Assert.Empty(Directory.GetFiles(modsDirectory));
    }

    [Fact]
    public async Task InstallLatestAsync_WhenSizeMismatch_ReturnsFailureAndLeavesNoFile()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("short-content");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, bytes, sizeOverride: bytes.LongLength + 100)));
        handler.Add(FileUrl, bytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("大小", result.ErrorMessage, StringComparison.Ordinal);
        var modsDirectory = Path.Combine(game, "versions", VersionId, "mods");
        Assert.False(File.Exists(Path.Combine(modsDirectory, FileName)));
        Assert.Empty(Directory.GetFiles(modsDirectory));
    }

    [Fact]
    public async Task InstallLatestAsync_WhenDownloadReturns404_ReturnsFailureAndCleansTemp()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("missing-download");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, bytes)));

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("下载 mod 失败", result.ErrorMessage, StringComparison.Ordinal);
        var modsDirectory = Path.Combine(game, "versions", VersionId, "mods");
        Assert.Empty(Directory.GetFiles(modsDirectory));
    }

    [Fact]
    public async Task InstallLatestAsync_WhenVersionListFails_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            "upstream error",
            System.Net.HttpStatusCode.InternalServerError);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("获取 Modrinth 版本列表失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("HTTP 500", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InstallLatestAsync_WhenProjectNotFound_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, _) = CreateServices();

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("不存在该项目", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InstallLatestAsync_WhenNoCompatibleVersion_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("wrong-mc");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, bytes, gameVersions: ["1.20.1"])));

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("没有找到与 Fabric · Minecraft 1.21.8 兼容", result.ErrorMessage, StringComparison.Ordinal);
        Assert.DoesNotContain(FileUrl, handler.Requests);
    }

    [Theory]
    [InlineData("../evil.jar")]
    [InlineData("sub/dir/evil.jar")]
    [InlineData("evil.txt")]
    [InlineData(" evil.jar ")]
    public async Task InstallLatestAsync_WhenFileNameIsUnsafe_RejectsCandidateWithoutWriting(string fileName)
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("evil");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", fileName, FileUrl, bytes)));
        handler.Add(FileUrl, bytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.DoesNotContain(FileUrl, handler.Requests);
        Assert.False(File.Exists(Path.Combine(game, "evil.jar")));
        Assert.False(File.Exists(Path.Combine(temp.Path, "evil.jar")));
        var modsDirectory = Path.Combine(game, "versions", VersionId, "mods");
        if (Directory.Exists(modsDirectory))
            Assert.Empty(Directory.GetFiles(modsDirectory, "*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData(GameLoaderKind.Fabric, "fabric", "fabric-mod.jar")]
    [InlineData(GameLoaderKind.Quilt, "quilt", "quilt-mod.jar")]
    [InlineData(GameLoaderKind.Forge, "forge", "forge-mod.jar")]
    [InlineData(GameLoaderKind.NeoForge, "neoforge", "neoforge-mod.jar")]
    public async Task InstallLatestAsync_UsesLoaderAndGameVersionFilters(GameLoaderKind loader, string facet, string fileName)
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("mod-" + facet);
        var url = $"https://cdn.modrinth.com/data/AANobbMI/versions/1/{fileName}";
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, loader)),
            VersionsJson(Version(ReleaseVersionNumber, "release", fileName, url, bytes, loaders: [facet])));
        handler.Add(url, bytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game, loader));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(fileName, result.FileName);
        var versionsRequest = Assert.Single(handler.Requests, request => request.Contains("/project/AANobbMI/version?", StringComparison.Ordinal));
        var decoded = Uri.UnescapeDataString(versionsRequest);
        Assert.Contains($"\"{facet}\"", decoded, StringComparison.Ordinal);
        Assert.Contains($"\"{McVersion}\"", decoded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InstallLatestAsync_WithUnsupportedLoader_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.InstallLatestAsync(CreateInstallRequest(game, GameLoaderKind.Vanilla));

        Assert.False(result.Succeeded);
        Assert.Contains("仅 Fabric、Quilt、Forge 与 NeoForge", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("../AANobbMI")]
    [InlineData("AANobbMI/extra")]
    [InlineData("has space")]
    [InlineData("")]
    public async Task InstallLatestAsync_WithInvalidProjectId_ReturnsFailure(string projectId)
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.InstallLatestAsync(CreateInstallRequest(game, projectId: projectId));

        Assert.False(result.Succeeded);
        Assert.Contains("项目 ID 无效", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InstallLatestAsync_WhenVersionDirectoryMissing_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(game);
        var (service, handler) = CreateServices();

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("未找到该版本的目录", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InstallLatestAsync_WhenProjectIdUsesTraversal_NoRequestAndNoWrite()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.InstallLatestAsync(CreateInstallRequest(game, projectId: ".."));

        Assert.False(result.Succeeded);
        Assert.Empty(handler.Requests);
        Assert.False(Directory.Exists(Path.Combine(game, "mods")));
    }

    [Fact]
    public void IsSafeModFileName_AcceptsNormalModFileNamesAndRejectsUnsafeOnes()
    {
        Assert.True(ModrinthService.IsSafeModFileName("sodium-fabric-0.7.3+mc1.21.8.jar"));
        Assert.True(ModrinthService.IsSafeModFileName("lithium-0.15.0.jar"));
        Assert.False(ModrinthService.IsSafeModFileName("../evil.jar"));
        Assert.False(ModrinthService.IsSafeModFileName("sub/evil.jar"));
        Assert.False(ModrinthService.IsSafeModFileName("evil.txt"));
        Assert.False(ModrinthService.IsSafeModFileName(" evil.jar"));
        Assert.False(ModrinthService.IsSafeModFileName(""));
    }
}
