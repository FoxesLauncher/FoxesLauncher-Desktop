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
        string[]? gameVersions = null,
        string? versionId = null,
        string? projectId = null,
        object[]? dependencies = null)
    {
        var version = new Dictionary<string, object?>
        {
            ["id"] = versionId ?? "ver-" + versionNumber,
            ["project_id"] = projectId ?? ProjectId,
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
        if (dependencies is not null)
            version["dependencies"] = dependencies;
        return version;
    }

    private static Dictionary<string, object?> Dependency(
        string projectId,
        string type = "required",
        string? versionId = null) => new()
    {
        ["project_id"] = projectId,
        ["version_id"] = versionId,
        ["dependency_type"] = type
    };

    private static string ProjectTitleJson(string title) =>
        JsonSerializer.Serialize(new Dictionary<string, object?> { ["title"] = title, ["slug"] = title.ToLowerInvariant() });

    private static string ProjectUrl(string projectId) => Canon($"{ModrinthService.ApiRoot}/project/{projectId}");

    private static string ModVersionUrl(string versionId) => Canon($"{ModrinthService.ApiRoot}/version/{versionId}");

    private static string ModsDirectory(string game) => Path.Combine(game, "versions", VersionId, "mods");

    private static int RequestIndex(StubHttpMessageHandler handler, string url) =>
        handler.Requests.ToList().IndexOf(url);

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
    public async Task InstallLatestAsync_InstallsRequiredDependencyBeforeRoot()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var rootBytes = Encoding.UTF8.GetBytes("root-mod");
        var dependencyBytes = Encoding.UTF8.GetBytes("required-dependency");
        const string dependencyProjectId = "P7dR8mSH";
        const string dependencyFileName = "fabric-api-0.136.1+1.21.8.jar";
        const string dependencyUrl = "https://cdn.modrinth.com/data/P7dR8mSH/versions/dep/fabric-api.jar";
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(
                ReleaseVersionNumber,
                "release",
                FileName,
                FileUrl,
                rootBytes,
                dependencies: [Dependency(dependencyProjectId)])));
        handler.AddText(ProjectUrl(dependencyProjectId), ProjectTitleJson("Fabric API"));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(dependencyProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version("0.136.1+1.21.8", "release", dependencyFileName, dependencyUrl, dependencyBytes, projectId: dependencyProjectId)));
        handler.Add(FileUrl, rootBytes);
        handler.Add(dependencyUrl, dependencyBytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        var dependency = Assert.Single(result.Dependencies);
        Assert.Equal(dependencyProjectId, dependency.ProjectId);
        Assert.Equal("Fabric API", dependency.Title);
        Assert.Equal(dependencyFileName, dependency.FileName);
        Assert.Equal("0.136.1+1.21.8", dependency.VersionNumber);
        Assert.True(dependency.Succeeded);
        Assert.False(dependency.AlreadyInstalled);
        var modsDirectory = ModsDirectory(game);
        Assert.True(File.Exists(Path.Combine(modsDirectory, FileName)));
        Assert.True(File.Exists(Path.Combine(modsDirectory, dependencyFileName)));
        Assert.True(RequestIndex(handler, dependencyUrl) < RequestIndex(handler, FileUrl));
        Assert.Contains(ProjectUrl(dependencyProjectId), handler.Requests);
    }

    [Fact]
    public async Task InstallLatestAsync_RespectsPinnedDependencyVersion()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        const string rootProjectId = "YL57xq9U";
        const string pinnedVersionId = "pJRT8Zxt";
        const string rootFileName = "iris-fabric-1.9.6+mc1.21.8.jar";
        const string rootUrl = "https://cdn.modrinth.com/data/YL57xq9U/versions/iris/iris.jar";
        const string pinnedFileName = "sodium-fabric-0.7.2+mc1.21.8.jar";
        const string pinnedUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/pinned/sodium.jar";
        var rootBytes = Encoding.UTF8.GetBytes("iris-root");
        var pinnedBytes = Encoding.UTF8.GetBytes("sodium-pinned");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(rootProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(
                "1.9.6+1.21.8-fabric",
                "release",
                rootFileName,
                rootUrl,
                rootBytes,
                projectId: rootProjectId,
                dependencies: [Dependency(ProjectId, versionId: pinnedVersionId)])));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));
        handler.AddText(
            ModVersionUrl(pinnedVersionId),
            JsonSerializer.Serialize(Version(
                "mc1.21.8-0.7.2-fabric",
                "release",
                pinnedFileName,
                pinnedUrl,
                pinnedBytes,
                versionId: pinnedVersionId,
                projectId: ProjectId)));
        handler.Add(rootUrl, rootBytes);
        handler.Add(pinnedUrl, pinnedBytes);

        var request = CreateInstallRequest(game, projectId: rootProjectId) with { ProjectTitle = "Iris Shaders" };
        var result = await service.InstallLatestAsync(request);

        Assert.True(result.Succeeded, result.ErrorMessage);
        var dependency = Assert.Single(result.Dependencies);
        Assert.Equal("Sodium", dependency.Title);
        Assert.Equal(pinnedFileName, dependency.FileName);
        Assert.Equal("mc1.21.8-0.7.2-fabric", dependency.VersionNumber);
        Assert.Contains(ModVersionUrl(pinnedVersionId), handler.Requests);
        Assert.DoesNotContain(Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)), handler.Requests);
        Assert.True(File.Exists(Path.Combine(ModsDirectory(game), pinnedFileName)));
        Assert.True(File.Exists(Path.Combine(ModsDirectory(game), rootFileName)));
    }

    [Fact]
    public async Task InstallLatestAsync_WhenPinnedDependencyVersionIsUnavailable_FallsBackToLatestCompatible()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        const string rootProjectId = "YL57xq9U";
        const string pinnedVersionId = "missing1";
        const string rootFileName = "iris-fabric-1.9.6+mc1.21.8.jar";
        const string rootUrl = "https://cdn.modrinth.com/data/YL57xq9U/versions/iris/iris.jar";
        const string dependencyFileName = "sodium-fabric-0.7.3+mc1.21.8.jar";
        const string dependencyUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/latest/sodium.jar";
        var rootBytes = Encoding.UTF8.GetBytes("iris-root");
        var dependencyBytes = Encoding.UTF8.GetBytes("sodium-latest");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(rootProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(
                "1.9.6+1.21.8-fabric",
                "release",
                rootFileName,
                rootUrl,
                rootBytes,
                projectId: rootProjectId,
                dependencies: [Dependency(ProjectId, versionId: pinnedVersionId)])));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));
        handler.AddText(ModVersionUrl(pinnedVersionId), "not found", System.Net.HttpStatusCode.NotFound);
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", dependencyFileName, dependencyUrl, dependencyBytes)));
        handler.Add(rootUrl, rootBytes);
        handler.Add(dependencyUrl, dependencyBytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game, projectId: rootProjectId));

        Assert.True(result.Succeeded, result.ErrorMessage);
        var dependency = Assert.Single(result.Dependencies);
        Assert.Equal(dependencyFileName, dependency.FileName);
        Assert.Equal(rootFileName, result.FileName);
        Assert.Contains(ModVersionUrl(pinnedVersionId), handler.Requests);
        Assert.Contains(Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)), handler.Requests);
    }

    [Fact]
    public async Task InstallLatestAsync_IgnoresOptionalEmbeddedAndIncompatibleDependencies()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("root-only");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(
                ReleaseVersionNumber,
                "release",
                FileName,
                FileUrl,
                bytes,
                dependencies:
                [
                    Dependency("OptProj1", "optional"),
                    Dependency("EmbProj2", "embedded"),
                    Dependency("IncProj3", "incompatible")
                ])));
        handler.Add(FileUrl, bytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Empty(result.Dependencies);
        Assert.Equal(2, handler.Requests.Count);
        Assert.DoesNotContain(handler.Requests, request => request.Contains("OptProj1", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Requests, request => request.Contains("EmbProj2", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Requests, request => request.Contains("IncProj3", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InstallLatestAsync_InstallsTransitiveDependenciesInPostOrder()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        const string dependencyA = "DepAAAA1";
        const string dependencyB = "DepBBBB2";
        const string fileA = "lib-a.jar";
        const string fileB = "lib-b.jar";
        const string urlA = "https://cdn.modrinth.com/data/DepAAAA1/versions/a/lib-a.jar";
        const string urlB = "https://cdn.modrinth.com/data/DepBBBB2/versions/b/lib-b.jar";
        var rootBytes = Encoding.UTF8.GetBytes("root");
        var bytesA = Encoding.UTF8.GetBytes("lib-a");
        var bytesB = Encoding.UTF8.GetBytes("lib-b");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, rootBytes, dependencies: [Dependency(dependencyA)])));
        handler.AddText(ProjectUrl(dependencyA), ProjectTitleJson("Library A"));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(dependencyA, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version("1.0.0", "release", fileA, urlA, bytesA, projectId: dependencyA, dependencies: [Dependency(dependencyB)])));
        handler.AddText(ProjectUrl(dependencyB), ProjectTitleJson("Library B"));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(dependencyB, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version("2.0.0", "release", fileB, urlB, bytesB, projectId: dependencyB)));
        handler.Add(FileUrl, rootBytes);
        handler.Add(urlA, bytesA);
        handler.Add(urlB, bytesB);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(["Library B", "Library A"], result.Dependencies.Select(dependency => dependency.Title));
        Assert.Equal(["lib-b.jar", "lib-a.jar"], result.Dependencies.Select(dependency => dependency.FileName));
        Assert.True(RequestIndex(handler, urlB) < RequestIndex(handler, urlA));
        Assert.True(RequestIndex(handler, urlA) < RequestIndex(handler, FileUrl));
        Assert.True(File.Exists(Path.Combine(ModsDirectory(game), fileA)));
        Assert.True(File.Exists(Path.Combine(ModsDirectory(game), fileB)));
    }

    [Fact]
    public async Task InstallLatestAsync_WithDependencyCycle_ResolvesEachDependencyOnce()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        const string dependencyA = "DepAAAA1";
        const string dependencyB = "DepBBBB2";
        const string fileA = "lib-a.jar";
        const string fileB = "lib-b.jar";
        const string urlA = "https://cdn.modrinth.com/data/DepAAAA1/versions/a/lib-a.jar";
        const string urlB = "https://cdn.modrinth.com/data/DepBBBB2/versions/b/lib-b.jar";
        var rootBytes = Encoding.UTF8.GetBytes("root");
        var bytesA = Encoding.UTF8.GetBytes("lib-a");
        var bytesB = Encoding.UTF8.GetBytes("lib-b");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, rootBytes, dependencies: [Dependency(dependencyA)])));
        handler.AddText(ProjectUrl(dependencyA), ProjectTitleJson("Library A"));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(dependencyA, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(
                "1.0.0",
                "release",
                fileA,
                urlA,
                bytesA,
                projectId: dependencyA,
                dependencies: [Dependency(ProjectId), Dependency(dependencyB)])));
        handler.AddText(ProjectUrl(dependencyB), ProjectTitleJson("Library B"));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(dependencyB, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version("2.0.0", "release", fileB, urlB, bytesB, projectId: dependencyB, dependencies: [Dependency(dependencyA)])));
        handler.Add(FileUrl, rootBytes);
        handler.Add(urlA, bytesA);
        handler.Add(urlB, bytesB);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(["Library B", "Library A"], result.Dependencies.Select(dependency => dependency.Title));
        Assert.Single(handler.Requests, request => request.Contains("/project/DepAAAA1/version?", StringComparison.Ordinal));
        Assert.Single(handler.Requests, request => request.Contains("/project/DepBBBB2/version?", StringComparison.Ordinal));
        Assert.True(File.Exists(Path.Combine(ModsDirectory(game), fileA)));
        Assert.True(File.Exists(Path.Combine(ModsDirectory(game), fileB)));
    }

    [Fact]
    public async Task InstallLatestAsync_WhenRequiredDependencyHasNoCompatibleVersion_FailsBeforeInstallingRoot()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        const string dependencyProjectId = "P7dR8mSH";
        var rootBytes = Encoding.UTF8.GetBytes("root");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, rootBytes, dependencies: [Dependency(dependencyProjectId)])));
        handler.AddText(ProjectUrl(dependencyProjectId), ProjectTitleJson("Fabric API"));
        handler.AddText(Canon(ModrinthService.BuildVersionsUrl(dependencyProjectId, McVersion, GameLoaderKind.Fabric)), "[]");
        handler.Add(FileUrl, rootBytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("必需依赖 Fabric API", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("没有找到与 Fabric · Minecraft 1.21.8 兼容", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(result.Dependencies);
        Assert.False(File.Exists(Path.Combine(ModsDirectory(game), FileName)));
        Assert.DoesNotContain(FileUrl, handler.Requests);
    }

    [Fact]
    public async Task InstallLatestAsync_WhenDependencyFileConflicts_FailsAndLeavesRootUninstalled()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        const string dependencyProjectId = "P7dR8mSH";
        const string dependencyFileName = "fabric-api.jar";
        const string dependencyUrl = "https://cdn.modrinth.com/data/P7dR8mSH/versions/dep/fabric-api.jar";
        var rootBytes = Encoding.UTF8.GetBytes("root");
        var dependencyBytes = Encoding.UTF8.GetBytes("new-dependency");
        var modsDirectory = ModsDirectory(game);
        Directory.CreateDirectory(modsDirectory);
        await File.WriteAllBytesAsync(Path.Combine(modsDirectory, dependencyFileName), Encoding.UTF8.GetBytes("existing-dependency"));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, rootBytes, dependencies: [Dependency(dependencyProjectId)])));
        handler.AddText(ProjectUrl(dependencyProjectId), ProjectTitleJson("Fabric API"));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(dependencyProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version("1.0.0", "release", dependencyFileName, dependencyUrl, dependencyBytes, projectId: dependencyProjectId)));
        handler.Add(FileUrl, rootBytes);
        handler.Add(dependencyUrl, dependencyBytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("安装必需依赖 Fabric API 失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("已存在同名文件", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Single(result.Dependencies);
        Assert.False(result.Dependencies[0].Succeeded);
        Assert.Equal(Encoding.UTF8.GetBytes("existing-dependency"), await File.ReadAllBytesAsync(Path.Combine(modsDirectory, dependencyFileName)));
        Assert.False(File.Exists(Path.Combine(modsDirectory, FileName)));
        Assert.DoesNotContain(FileUrl, handler.Requests);
    }

    [Fact]
    public async Task InstallLatestAsync_WhenDependencyAlreadyInstalled_SkipsItsDownloadAndStillInstallsRoot()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        const string dependencyProjectId = "P7dR8mSH";
        const string dependencyFileName = "fabric-api.jar";
        const string dependencyUrl = "https://cdn.modrinth.com/data/P7dR8mSH/versions/dep/fabric-api.jar";
        var rootBytes = Encoding.UTF8.GetBytes("root");
        var dependencyBytes = Encoding.UTF8.GetBytes("existing-dependency");
        var modsDirectory = ModsDirectory(game);
        Directory.CreateDirectory(modsDirectory);
        await File.WriteAllBytesAsync(Path.Combine(modsDirectory, dependencyFileName), dependencyBytes);
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, rootBytes, dependencies: [Dependency(dependencyProjectId)])));
        handler.AddText(ProjectUrl(dependencyProjectId), ProjectTitleJson("Fabric API"));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(dependencyProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version("1.0.0", "release", dependencyFileName, dependencyUrl, dependencyBytes, projectId: dependencyProjectId)));
        handler.Add(FileUrl, rootBytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        var dependency = Assert.Single(result.Dependencies);
        Assert.True(dependency.AlreadyInstalled);
        Assert.DoesNotContain(dependencyUrl, handler.Requests);
        Assert.Contains(FileUrl, handler.Requests);
        Assert.True(File.Exists(Path.Combine(modsDirectory, FileName)));
    }

    [Fact]
    public async Task InstallLatestAsync_WhenRootAlreadyInstalledButDependencyMissing_InstallsDependency()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        const string dependencyProjectId = "P7dR8mSH";
        const string dependencyFileName = "fabric-api.jar";
        const string dependencyUrl = "https://cdn.modrinth.com/data/P7dR8mSH/versions/dep/fabric-api.jar";
        var rootBytes = Encoding.UTF8.GetBytes("root");
        var dependencyBytes = Encoding.UTF8.GetBytes("missing-dependency");
        var modsDirectory = ModsDirectory(game);
        Directory.CreateDirectory(modsDirectory);
        await File.WriteAllBytesAsync(Path.Combine(modsDirectory, FileName), rootBytes);
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, rootBytes, dependencies: [Dependency(dependencyProjectId)])));
        handler.AddText(ProjectUrl(dependencyProjectId), ProjectTitleJson("Fabric API"));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(dependencyProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version("1.0.0", "release", dependencyFileName, dependencyUrl, dependencyBytes, projectId: dependencyProjectId)));
        handler.Add(dependencyUrl, dependencyBytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.True(result.AlreadyInstalled);
        var dependency = Assert.Single(result.Dependencies);
        Assert.False(dependency.AlreadyInstalled);
        Assert.DoesNotContain(FileUrl, handler.Requests);
        Assert.Contains(dependencyUrl, handler.Requests);
        Assert.True(File.Exists(Path.Combine(modsDirectory, dependencyFileName)));
    }

    [Fact]
    public async Task InstallLatestAsync_WhenDependencySha1Mismatch_FailsAndLeavesNoRootOrDependency()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        const string dependencyProjectId = "P7dR8mSH";
        const string dependencyFileName = "fabric-api.jar";
        const string dependencyUrl = "https://cdn.modrinth.com/data/P7dR8mSH/versions/dep/fabric-api.jar";
        var rootBytes = Encoding.UTF8.GetBytes("root");
        var dependencyBytes = Encoding.UTF8.GetBytes("tampered-dependency");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, rootBytes, dependencies: [Dependency(dependencyProjectId)])));
        handler.AddText(ProjectUrl(dependencyProjectId), ProjectTitleJson("Fabric API"));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(dependencyProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version("1.0.0", "release", dependencyFileName, dependencyUrl, dependencyBytes, sha1Override: new string('0', 40), projectId: dependencyProjectId)));
        handler.Add(FileUrl, rootBytes);
        handler.Add(dependencyUrl, dependencyBytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("安装必需依赖 Fabric API 失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("SHA1 校验失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(ModsDirectory(game), dependencyFileName)));
        Assert.False(File.Exists(Path.Combine(ModsDirectory(game), FileName)));
        Assert.DoesNotContain(FileUrl, handler.Requests);
        Assert.Empty(Directory.GetFiles(ModsDirectory(game), "*.part"));
    }

    [Fact]
    public async Task InstallLatestAsync_WithInvalidRequiredDependencyProjectId_FailsWithoutDependencyRequests()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("root");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, bytes, dependencies: [Dependency("../evil")])));
        handler.Add(FileUrl, bytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("必需依赖的项目 ID 无效", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Single(handler.Requests);
        Assert.DoesNotContain(FileUrl, handler.Requests);
        Assert.False(File.Exists(Path.Combine(ModsDirectory(game), FileName)));
    }

    [Fact]
    public async Task InstallLatestAsync_WhenDependencyTitleLookupFails_FallsBackToProjectId()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        const string dependencyProjectId = "P7dR8mSH";
        const string dependencyFileName = "fabric-api.jar";
        const string dependencyUrl = "https://cdn.modrinth.com/data/P7dR8mSH/versions/dep/fabric-api.jar";
        var rootBytes = Encoding.UTF8.GetBytes("root");
        var dependencyBytes = Encoding.UTF8.GetBytes("dependency");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, rootBytes, dependencies: [Dependency(dependencyProjectId)])));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(dependencyProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version("1.0.0", "release", dependencyFileName, dependencyUrl, dependencyBytes, projectId: dependencyProjectId)));
        handler.Add(FileUrl, rootBytes);
        handler.Add(dependencyUrl, dependencyBytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        var dependency = Assert.Single(result.Dependencies);
        Assert.Equal(dependencyProjectId, dependency.Title);
        Assert.True(File.Exists(Path.Combine(ModsDirectory(game), dependencyFileName)));
    }

    [Fact]
    public async Task InstallLatestAsync_WhenRequiredDependenciesExceedLimit_FailsWithoutInstallingAnything()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var rootBytes = Encoding.UTF8.GetBytes("root");
        const int limit = 16;
        var dependencies = Enumerable.Range(0, limit + 1)
            .Select(index => Dependency($"Dep{index:D6}"))
            .ToArray();
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, rootBytes, dependencies: dependencies)));
        for (var index = 0; index < limit; index++)
        {
            var projectId = $"Dep{index:D6}";
            var fileName = $"dep-{index}.jar";
            var url = $"https://cdn.modrinth.com/data/{projectId}/versions/v/dep-{index}.jar";
            handler.AddText(ProjectUrl(projectId), ProjectTitleJson($"Dependency {index}"));
            handler.AddText(
                Canon(ModrinthService.BuildVersionsUrl(projectId, McVersion, GameLoaderKind.Fabric)),
                VersionsJson(Version("1.0.0", "release", fileName, url, Encoding.UTF8.GetBytes($"dep-{index}"), projectId: projectId)));
            handler.Add(url, Encoding.UTF8.GetBytes($"dep-{index}"));
        }
        handler.Add(FileUrl, rootBytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains($"必需依赖数量超过上限（{limit} 个）", result.ErrorMessage, StringComparison.Ordinal);
        Assert.DoesNotContain(FileUrl, handler.Requests);
        Assert.False(File.Exists(Path.Combine(ModsDirectory(game), FileName)));
        Assert.False(Directory.Exists(ModsDirectory(game)) && Directory.EnumerateFiles(ModsDirectory(game)).Any());
    }

    [Fact]
    public async Task InstallLatestAsync_WhenDependencyDepthExceedsLimit_FailsWithoutInstallingAnything()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        var rootBytes = Encoding.UTF8.GetBytes("root");
        var nodeIds = Enumerable.Range(1, 9).Select(index => $"Node{index:D4}").ToArray();
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, rootBytes, dependencies: [Dependency(nodeIds[0])])));
        for (var index = 0; index < nodeIds.Length - 1; index++)
        {
            var projectId = nodeIds[index];
            var fileName = $"node-{index}.jar";
            var url = $"https://cdn.modrinth.com/data/{projectId}/versions/v/{fileName}";
            handler.AddText(ProjectUrl(projectId), ProjectTitleJson($"Node {index}"));
            handler.AddText(
                Canon(ModrinthService.BuildVersionsUrl(projectId, McVersion, GameLoaderKind.Fabric)),
                VersionsJson(Version("1.0.0", "release", fileName, url, Encoding.UTF8.GetBytes($"node-{index}"), projectId: projectId, dependencies: [Dependency(nodeIds[index + 1])])));
            handler.Add(url, Encoding.UTF8.GetBytes($"node-{index}"));
        }
        handler.Add(FileUrl, rootBytes);

        var result = await service.InstallLatestAsync(CreateInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("必需依赖层级超过上限（8 层）", result.ErrorMessage, StringComparison.Ordinal);
        Assert.DoesNotContain(FileUrl, handler.Requests);
        Assert.False(File.Exists(Path.Combine(ModsDirectory(game), FileName)));
        Assert.False(Directory.Exists(ModsDirectory(game)) && Directory.EnumerateFiles(ModsDirectory(game)).Any());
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
