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
    private const string IrisProjectId = "YL57xq9U";
    private const string IrisVersionId = "Rhzf61g1";
    private const string IrisVersionNumber = "1.9.6+1.21.8-fabric";
    private const string IrisFileName = "iris-fabric-1.9.6+mc1.21.8.jar";
    private const string IrisUrl = "https://cdn.modrinth.com/data/YL57xq9U/versions/Rhzf61g1/iris-fabric-1.9.6+mc1.21.8.jar";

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
        object[]? dependencies = null,
        string? datePublished = null)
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
        if (datePublished is not null)
            version["date_published"] = datePublished;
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

    private const string UpdateUrl = "https://api.modrinth.com/v2/version_files/update";
    private const string DuplicateUrl = "https://api.modrinth.com/v2/version_files";
    private const string OldFileName = "sodium-fabric-0.7.2+mc1.21.8.jar";

    private static async Task<string> WriteModAsync(string game, string fileName, byte[] bytes)
    {
        var modsDirectory = ModsDirectory(game);
        Directory.CreateDirectory(modsDirectory);
        var path = Path.Combine(modsDirectory, fileName);
        await File.WriteAllBytesAsync(path, bytes);
        return InstallFixture.Sha1(bytes);
    }

    private static ModUpdateCheckRequest CreateCheckRequest(string game, GameLoaderKind loader = GameLoaderKind.Fabric) => new()
    {
        GameDirectory = game,
        VersionId = VersionId,
        MinecraftVersion = McVersion,
        Loader = loader
    };

    private static ModDuplicateCheckRequest CreateDuplicateRequest(string game) => new()
    {
        GameDirectory = game,
        VersionId = VersionId
    };

    private static ModUpdateRequest CreateUpdateRequest(
        string game,
        string currentFileName,
        string currentSha1,
        string expectedLatestSha1,
        string projectId = ProjectId,
        string projectTitle = "Sodium",
        GameLoaderKind loader = GameLoaderKind.Fabric,
        string minecraftVersion = McVersion) => new()
    {
        GameDirectory = game,
        VersionId = VersionId,
        MinecraftVersion = minecraftVersion,
        Loader = loader,
        ProjectId = projectId,
        ProjectTitle = projectTitle,
        CurrentFileName = currentFileName,
        CurrentSha1 = currentSha1,
        ExpectedLatestSha1 = expectedLatestSha1
    };

    private static string UpdateMapJson(params (string Hash, Dictionary<string, object?> Version)[] entries) =>
        JsonSerializer.Serialize(entries.ToDictionary(entry => entry.Hash, entry => (object?)entry.Version));

    private static ModVersionInstallRequest CreateSpecificVersionRequest(
        string game,
        string modVersionId,
        string projectId = ProjectId,
        string projectTitle = "Sodium",
        GameLoaderKind loader = GameLoaderKind.Fabric,
        string minecraftVersion = McVersion) => new()
    {
        GameDirectory = game,
        VersionId = VersionId,
        MinecraftVersion = minecraftVersion,
        Loader = loader,
        ProjectId = projectId,
        ProjectTitle = projectTitle,
        ModVersionId = modVersionId
    };

    private static ModDependencyCheckRequest CreateDependencyCheckRequest(
        string game,
        GameLoaderKind loader = GameLoaderKind.Fabric,
        string minecraftVersion = McVersion) => new()
    {
        GameDirectory = game,
        VersionId = VersionId,
        MinecraftVersion = minecraftVersion,
        Loader = loader
    };

    private static ModMissingDependencyInstallRequest CreateMissingDependencyInstallRequest(
        string game,
        string projectId = ProjectId,
        string? pinnedVersionId = null,
        string projectTitle = "Sodium",
        GameLoaderKind loader = GameLoaderKind.Fabric,
        string minecraftVersion = McVersion) => new()
    {
        GameDirectory = game,
        VersionId = VersionId,
        MinecraftVersion = minecraftVersion,
        Loader = loader,
        ProjectId = projectId,
        ProjectTitle = projectTitle,
        PinnedVersionId = pinnedVersionId
    };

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

    [Fact]
    public async Task CheckUpdatesAsync_ListsOutdatedJarWithLatestCompatibleVersionAndSendsFilters()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("new-sodium-0.7.3");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(UpdateUrl),
            UpdateMapJson((oldSha, Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes, versionId: "7pwil2dy"))));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));

        var result = await service.CheckUpdatesAsync(CreateCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(1, result.ScannedCount);
        Assert.Equal(1, result.IdentifiedCount);
        var update = Assert.Single(result.Updates);
        Assert.Equal(ProjectId, update.ProjectId);
        Assert.Equal("Sodium", update.ProjectTitle);
        Assert.Equal(OldFileName, update.CurrentFileName);
        Assert.Equal(oldSha, update.CurrentSha1);
        Assert.Equal(ReleaseVersionNumber, update.LatestVersionNumber);
        Assert.Equal("release", update.LatestVersionType);
        Assert.Equal(FileName, update.LatestFileName);
        Assert.Equal(InstallFixture.Sha1(newBytes), update.LatestFileSha1);
        Assert.Equal([Canon(UpdateUrl), ProjectUrl(ProjectId)], handler.Requests);
        var body = Assert.Single(handler.RequestBodies);
        using var document = JsonDocument.Parse(body);
        Assert.Equal("sha1", document.RootElement.GetProperty("algorithm").GetString());
        Assert.Equal("fabric", document.RootElement.GetProperty("loaders")[0].GetString());
        Assert.Equal(McVersion, document.RootElement.GetProperty("game_versions")[0].GetString());
        Assert.Contains(oldSha, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckUpdatesAsync_WhenInstalledJarIsAlreadyLatest_ReturnsNoUpdatesOrTitleLookup()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var newBytes = Encoding.UTF8.GetBytes("new-sodium-0.7.3");
        var newSha = await WriteModAsync(game, FileName, newBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(UpdateUrl),
            UpdateMapJson((newSha, Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes))));

        var result = await service.CheckUpdatesAsync(CreateCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(1, result.ScannedCount);
        Assert.Equal(1, result.IdentifiedCount);
        Assert.Empty(result.Updates);
        Assert.Equal([Canon(UpdateUrl)], handler.Requests);
    }

    [Fact]
    public async Task CheckUpdatesAsync_IgnoresDisabledJarsUnknownHashesAndNonJars()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("new-sodium-0.7.3");
        var unknownBytes = Encoding.UTF8.GetBytes("unknown-mod");
        var disabledBytes = Encoding.UTF8.GetBytes("disabled-mod");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var newSha = await WriteModAsync(game, FileName, newBytes);
        await WriteModAsync(game, "custom-mod.jar", unknownBytes);
        var modsDirectory = ModsDirectory(game);
        await File.WriteAllBytesAsync(Path.Combine(modsDirectory, "sodium-old.jar.disabled"), disabledBytes);
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "readme.txt"), "not a mod");
        var (service, handler) = CreateServices();
        var latest = Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes);
        handler.AddText(Canon(UpdateUrl), UpdateMapJson((oldSha, latest), (newSha, latest)));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));

        var result = await service.CheckUpdatesAsync(CreateCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(3, result.ScannedCount);
        Assert.Equal(2, result.IdentifiedCount);
        var update = Assert.Single(result.Updates);
        Assert.Equal(OldFileName, update.CurrentFileName);
        Assert.Equal(2, handler.Requests.Count);
        var body = Assert.Single(handler.RequestBodies);
        Assert.DoesNotContain(InstallFixture.Sha1(disabledBytes), body, StringComparison.Ordinal);
        Assert.Contains(InstallFixture.Sha1(unknownBytes), body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckUpdatesAsync_WhenModsDirectoryMissing_ReturnsEmptySuccessWithoutRequests()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.CheckUpdatesAsync(CreateCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(0, result.ScannedCount);
        Assert.Equal(0, result.IdentifiedCount);
        Assert.Empty(result.Updates);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CheckUpdatesAsync_WhenHttpFails_ReturnsFailureWithoutTitleLookup()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldSha = await WriteModAsync(game, OldFileName, Encoding.UTF8.GetBytes("old-sodium-0.7.2"));
        var (service, handler) = CreateServices();
        handler.AddText(Canon(UpdateUrl), "server error", System.Net.HttpStatusCode.InternalServerError);

        var result = await service.CheckUpdatesAsync(CreateCheckRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("检查 Modrinth 更新失败（HTTP 500）", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(1, result.ScannedCount);
        Assert.Equal(0, result.IdentifiedCount);
        Assert.Empty(result.Updates);
        Assert.Equal([Canon(UpdateUrl)], handler.Requests);
        Assert.True(File.Exists(Path.Combine(ModsDirectory(game), OldFileName)));
        _ = oldSha;
    }

    [Fact]
    public async Task CheckUpdatesAsync_WithUnsupportedLoader_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        await WriteModAsync(game, OldFileName, Encoding.UTF8.GetBytes("old-sodium-0.7.2"));
        var (service, handler) = CreateServices();

        var result = await service.CheckUpdatesAsync(CreateCheckRequest(game, GameLoaderKind.Vanilla));

        Assert.False(result.Succeeded);
        Assert.Contains("仅 Fabric、Quilt、Forge 与 NeoForge", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CheckUpdatesAsync_WithTwoOldVersionsOfSameProject_ListsEachFile()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var newBytes = Encoding.UTF8.GetBytes("new-sodium");
        const string olderFileName = "sodium-0.7.1.jar";
        const string oldFileName = "sodium-0.7.2.jar";
        var olderSha = await WriteModAsync(game, olderFileName, Encoding.UTF8.GetBytes("old-sodium-0.7.1"));
        var oldSha = await WriteModAsync(game, oldFileName, Encoding.UTF8.GetBytes("old-sodium-0.7.2"));
        var (service, handler) = CreateServices();
        var latest = Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes);
        handler.AddText(Canon(UpdateUrl), UpdateMapJson((olderSha, latest), (oldSha, latest)));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));

        var result = await service.CheckUpdatesAsync(CreateCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(2, result.ScannedCount);
        Assert.Equal(2, result.IdentifiedCount);
        Assert.Equal([olderFileName, oldFileName], result.Updates.Select(update => update.CurrentFileName));
        Assert.All(result.Updates, update => Assert.Equal("Sodium", update.ProjectTitle));
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(Canon(UpdateUrl), handler.Requests[0]);
        Assert.Equal(ProjectUrl(ProjectId), handler.Requests[1]);
    }

    [Fact]
    public async Task CheckUpdatesAsync_SplitsHashesIntoBatchesOf64()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var newBytes = Encoding.UTF8.GetBytes("latest-bytes");
        var entries = new List<(string Hash, Dictionary<string, object?> Version)>();
        for (var i = 0; i < 65; i++)
        {
            var bytes = Encoding.UTF8.GetBytes($"installed-mod-{i}");
            var sha = await WriteModAsync(game, $"mod-{i:00}.jar", bytes);
            entries.Add((sha, Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes)));
        }

        var (service, handler) = CreateServices();
        handler.AddText(Canon(UpdateUrl), UpdateMapJson([.. entries]));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));

        var result = await service.CheckUpdatesAsync(CreateCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(65, result.ScannedCount);
        Assert.Equal(65, result.IdentifiedCount);
        Assert.Equal(65, result.Updates.Count);
        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Equal(3, handler.Requests.Count);
        using var first = JsonDocument.Parse(handler.RequestBodies[0]);
        using var second = JsonDocument.Parse(handler.RequestBodies[1]);
        Assert.Equal(64, first.RootElement.GetProperty("hashes").GetArrayLength());
        Assert.Equal(1, second.RootElement.GetProperty("hashes").GetArrayLength());
    }


    [Fact]
    public async Task UpdateInstalledAsync_ReplacesOldFileWithNewNameAndRemovesOld()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("new-sodium-0.7.3");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var newSha = InstallFixture.Sha1(newBytes);
        var (service, handler) = CreateServices();
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        handler.AddText(versionsUrl, VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes)));
        handler.Add(FileUrl, newBytes);

        var result = await service.UpdateInstalledAsync(CreateUpdateRequest(game, OldFileName, oldSha, newSha));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(OldFileName, result.OldFileName);
        Assert.Equal(FileName, result.NewFileName);
        Assert.Equal(ReleaseVersionNumber, result.VersionNumber);
        Assert.Equal("release", result.VersionType);
        Assert.Equal(newBytes.LongLength, result.BytesDownloaded);
        Assert.False(result.NewFileAlreadyPresent);
        var modsDirectory = ModsDirectory(game);
        Assert.False(File.Exists(Path.Combine(modsDirectory, OldFileName)));
        Assert.Equal(newBytes, await File.ReadAllBytesAsync(Path.Combine(modsDirectory, FileName)));
        Assert.Empty(Directory.GetFiles(modsDirectory, "*.part"));
        Assert.Equal([versionsUrl, FileUrl], handler.Requests);
    }

    [Fact]
    public async Task UpdateInstalledAsync_WithSameFileName_DownloadsAndOverwritesInPlace()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium");
        var newBytes = Encoding.UTF8.GetBytes("new-sodium-with-more-bytes");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var newSha = InstallFixture.Sha1(newBytes);
        var (service, handler) = CreateServices();
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        handler.AddText(versionsUrl, VersionsJson(Version(ReleaseVersionNumber, "release", OldFileName, FileUrl, newBytes)));
        handler.Add(FileUrl, newBytes);

        var result = await service.UpdateInstalledAsync(CreateUpdateRequest(game, OldFileName, oldSha, newSha));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(OldFileName, result.OldFileName);
        Assert.Equal(OldFileName, result.NewFileName);
        Assert.False(result.NewFileAlreadyPresent);
        var modsDirectory = ModsDirectory(game);
        Assert.Equal([OldFileName], Directory.GetFiles(modsDirectory).Select(Path.GetFileName));
        Assert.Equal(newBytes, await File.ReadAllBytesAsync(Path.Combine(modsDirectory, OldFileName)));
        Assert.Empty(Directory.GetFiles(modsDirectory, "*.part"));
        Assert.Equal([versionsUrl, FileUrl], handler.Requests);
    }

    [Fact]
    public async Task UpdateInstalledAsync_WhenNewFileAlreadyPresent_RemovesOldWithoutDownloading()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("new-sodium-0.7.3");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var newSha = await WriteModAsync(game, FileName, newBytes);
        var (service, handler) = CreateServices();
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        handler.AddText(versionsUrl, VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes)));

        var result = await service.UpdateInstalledAsync(CreateUpdateRequest(game, OldFileName, oldSha, newSha));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.True(result.NewFileAlreadyPresent);
        Assert.Equal(0, result.BytesDownloaded);
        Assert.Equal(FileName, result.NewFileName);
        var modsDirectory = ModsDirectory(game);
        Assert.False(File.Exists(Path.Combine(modsDirectory, OldFileName)));
        Assert.Equal(newBytes, await File.ReadAllBytesAsync(Path.Combine(modsDirectory, FileName)));
        Assert.Equal([versionsUrl], handler.Requests);
    }

    [Fact]
    public async Task UpdateInstalledAsync_WhenNewFileNameConflicts_ReturnsFailureAndKeepsBothFiles()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("new-sodium-0.7.3");
        var conflictBytes = Encoding.UTF8.GetBytes("different-file-with-same-name");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        await WriteModAsync(game, FileName, conflictBytes);
        var (service, handler) = CreateServices();
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        handler.AddText(versionsUrl, VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes)));

        var result = await service.UpdateInstalledAsync(
            CreateUpdateRequest(game, OldFileName, oldSha, InstallFixture.Sha1(newBytes)));

        Assert.False(result.Succeeded);
        Assert.Contains("已存在同名文件", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains(FileName, result.ErrorMessage, StringComparison.Ordinal);
        var modsDirectory = ModsDirectory(game);
        Assert.Equal(oldBytes, await File.ReadAllBytesAsync(Path.Combine(modsDirectory, OldFileName)));
        Assert.Equal(conflictBytes, await File.ReadAllBytesAsync(Path.Combine(modsDirectory, FileName)));
        Assert.Equal([versionsUrl], handler.Requests);
    }

    [Fact]
    public async Task UpdateInstalledAsync_WhenCurrentFileChanged_ReturnsFailureWithoutRequests()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("new-sodium-0.7.3");
        await WriteModAsync(game, OldFileName, oldBytes);
        var (service, handler) = CreateServices();

        var result = await service.UpdateInstalledAsync(CreateUpdateRequest(
            game,
            OldFileName,
            InstallFixture.Sha1(Encoding.UTF8.GetBytes("changed-by-user")),
            InstallFixture.Sha1(newBytes)));

        Assert.False(result.Succeeded);
        Assert.Contains("当前 mod 文件内容已变化", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(oldBytes, await File.ReadAllBytesAsync(Path.Combine(ModsDirectory(game), OldFileName)));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task UpdateInstalledAsync_WhenLatestVersionChanged_ReturnsFailureAndKeepsOldFile()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("new-sodium-0.7.3");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var (service, handler) = CreateServices();
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        handler.AddText(versionsUrl, VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes)));

        var result = await service.UpdateInstalledAsync(CreateUpdateRequest(
            game, OldFileName, oldSha, InstallFixture.Sha1(Encoding.UTF8.GetBytes("expected-older-latest"))));

        Assert.False(result.Succeeded);
        Assert.Contains("该 mod 的最新版本已变化", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(oldBytes, await File.ReadAllBytesAsync(Path.Combine(ModsDirectory(game), OldFileName)));
        Assert.False(File.Exists(Path.Combine(ModsDirectory(game), FileName)));
        Assert.Equal([versionsUrl], handler.Requests);
    }

    [Fact]
    public async Task UpdateInstalledAsync_WhenAlreadyLatest_ReturnsFailureWithoutDownload()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var (service, handler) = CreateServices();
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        handler.AddText(versionsUrl, VersionsJson(Version(ReleaseVersionNumber, "release", OldFileName, FileUrl, oldBytes)));

        var result = await service.UpdateInstalledAsync(CreateUpdateRequest(game, OldFileName, oldSha, oldSha));

        Assert.False(result.Succeeded);
        Assert.Contains("当前已是最新版本", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(oldBytes, await File.ReadAllBytesAsync(Path.Combine(ModsDirectory(game), OldFileName)));
        Assert.Equal([versionsUrl], handler.Requests);
    }

    [Fact]
    public async Task UpdateInstalledAsync_WhenCurrentFileMissing_ReturnsFailureWithoutRequests()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        Directory.CreateDirectory(ModsDirectory(game));
        var (service, handler) = CreateServices();
        var sha = InstallFixture.Sha1(Encoding.UTF8.GetBytes("missing"));

        var result = await service.UpdateInstalledAsync(CreateUpdateRequest(game, OldFileName, sha, sha));

        Assert.False(result.Succeeded);
        Assert.Contains("未找到当前 mod 文件", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("../evil.jar")]
    [InlineData("sub/evil.jar")]
    [InlineData("evil.txt")]
    public async Task UpdateInstalledAsync_WithUnsafeCurrentFileName_ReturnsFailure(string fileName)
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var sha = InstallFixture.Sha1(Encoding.UTF8.GetBytes("x"));
        var (service, handler) = CreateServices();

        var result = await service.UpdateInstalledAsync(CreateUpdateRequest(game, fileName, sha, sha));

        Assert.False(result.Succeeded);
        Assert.Contains("当前 mod 文件名无效", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
        Assert.False(Directory.Exists(ModsDirectory(game)));
    }

    [Fact]
    public async Task UpdateInstalledAsync_WithInvalidSha1_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.UpdateInstalledAsync(CreateUpdateRequest(game, OldFileName, "not-a-sha1", "also-not-a-sha1"));

        Assert.False(result.Succeeded);
        Assert.Contains("mod 校验信息无效", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task UpdateInstalledAsync_WhenDownloadSha1Mismatch_ReturnsFailureAndKeepsOldFile()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("new-sodium-0.7.3");
        var corrupted = (byte[])newBytes.Clone();
        corrupted[0] ^= 0xFF;
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var (service, handler) = CreateServices();
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        handler.AddText(versionsUrl, VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes)));
        handler.Add(FileUrl, corrupted);

        var result = await service.UpdateInstalledAsync(
            CreateUpdateRequest(game, OldFileName, oldSha, InstallFixture.Sha1(newBytes)));

        Assert.False(result.Succeeded);
        Assert.Contains("SHA1 校验失败", result.ErrorMessage, StringComparison.Ordinal);
        var modsDirectory = ModsDirectory(game);
        Assert.Equal([OldFileName], Directory.GetFiles(modsDirectory).Select(Path.GetFileName));
        Assert.Equal(oldBytes, await File.ReadAllBytesAsync(Path.Combine(modsDirectory, OldFileName)));
        Assert.Empty(Directory.GetFiles(modsDirectory, "*.part"));
        Assert.Equal([versionsUrl, FileUrl], handler.Requests);
    }

    [Fact]
    public async Task UpdateInstalledAsync_WhenDownloadFails_ReturnsFailureAndKeepsOldFile()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("new-sodium-0.7.3");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var (service, handler) = CreateServices();
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        handler.AddText(versionsUrl, VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes)));
        handler.AddText(FileUrl, "not found", System.Net.HttpStatusCode.NotFound);

        var result = await service.UpdateInstalledAsync(
            CreateUpdateRequest(game, OldFileName, oldSha, InstallFixture.Sha1(newBytes)));

        Assert.False(result.Succeeded);
        Assert.Contains("下载 mod 失败（HTTP 404）", result.ErrorMessage, StringComparison.Ordinal);
        var modsDirectory = ModsDirectory(game);
        Assert.Equal([OldFileName], Directory.GetFiles(modsDirectory).Select(Path.GetFileName));
        Assert.Equal(oldBytes, await File.ReadAllBytesAsync(Path.Combine(modsDirectory, OldFileName)));
    }

    [Fact]
    public async Task UpdateInstalledAsync_WhenVersionListFails_ReturnsFailureAndKeepsOldFile()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var (service, handler) = CreateServices();
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        handler.AddText(versionsUrl, "server error", System.Net.HttpStatusCode.InternalServerError);

        var result = await service.UpdateInstalledAsync(CreateUpdateRequest(
            game, OldFileName, oldSha, InstallFixture.Sha1(Encoding.UTF8.GetBytes("latest"))));

        Assert.False(result.Succeeded);
        Assert.Contains("获取 Modrinth 版本列表失败（HTTP 500）", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(oldBytes, await File.ReadAllBytesAsync(Path.Combine(ModsDirectory(game), OldFileName)));
        Assert.Equal([versionsUrl], handler.Requests);
    }

    [Fact]
    public async Task UpdateInstalledAsync_DoesNotInstallNewDependencies()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("new-sodium-0.7.3");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var (service, handler) = CreateServices();
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        handler.AddText(
            versionsUrl,
            VersionsJson(Version(
                ReleaseVersionNumber,
                "release",
                FileName,
                FileUrl,
                newBytes,
                dependencies: [Dependency("P7dR8mSH")])));
        handler.Add(FileUrl, newBytes);

        var result = await service.UpdateInstalledAsync(
            CreateUpdateRequest(game, OldFileName, oldSha, InstallFixture.Sha1(newBytes)));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal([versionsUrl, FileUrl], handler.Requests);
        Assert.Equal([FileName], Directory.GetFiles(ModsDirectory(game)).Select(Path.GetFileName));
    }

    [Fact]
    public async Task UpdateInstalledAsync_WithUnsupportedLoader_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldSha = await WriteModAsync(game, OldFileName, Encoding.UTF8.GetBytes("old-sodium-0.7.2"));
        var (service, handler) = CreateServices();

        var result = await service.UpdateInstalledAsync(CreateUpdateRequest(
            game, OldFileName, oldSha, oldSha, loader: GameLoaderKind.Vanilla));

        Assert.False(result.Succeeded);
        Assert.Contains("仅 Fabric、Quilt、Forge 与 NeoForge", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }


    [Fact]
    public async Task GetVersionsAsync_ReturnsCompatibleVersionsInApiOrderWithMetadata()
    {
        var (service, handler) = CreateServices();
        var newBytes = Encoding.UTF8.GetBytes("new-sodium");
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium");
        const string oldFileName = "sodium-fabric-0.7.2+mc1.21.8.jar";
        const string oldUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2+mc1.21.8.jar";
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(
                Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes, versionId: "ver-new", datePublished: "2025-11-10T18:49:39Z"),
                Version("mc1.21.8-0.7.2-fabric", "beta", oldFileName, oldUrl, oldBytes, versionId: "ver-old", datePublished: "2025-10-01T12:00:00Z"),
                Version("mc1.21.8-0.7.1-fabric", "release", "sodium-quilt.jar", oldUrl, oldBytes, versionId: "ver-quilt", loaders: ["quilt"]),
                Version("other-project", "release", "other.jar", oldUrl, oldBytes, versionId: "ver-other", projectId: "OTHERPROJ"),
                Version("invalid-file", "release", "evil.txt", oldUrl, oldBytes, versionId: "ver-invalid")));

        var versions = await service.GetVersionsAsync(ProjectId, McVersion, GameLoaderKind.Fabric);

        Assert.Equal(2, versions.Count);
        Assert.Equal("ver-new", versions[0].VersionId);
        Assert.Equal(ReleaseVersionNumber, versions[0].VersionNumber);
        Assert.Equal("release", versions[0].VersionType);
        Assert.Equal(FileName, versions[0].FileName);
        Assert.Equal(InstallFixture.Sha1(newBytes), versions[0].FileSha1);
        Assert.Equal(newBytes.LongLength, versions[0].FileSizeBytes);
        var newestPublished = versions[0].PublishedAt;
        Assert.NotNull(newestPublished);
        Assert.Equal(new DateTimeOffset(2025, 11, 10, 18, 49, 39, TimeSpan.Zero), newestPublished.Value);
        Assert.Equal("ver-old", versions[1].VersionId);
        Assert.Equal("mc1.21.8-0.7.2-fabric", versions[1].VersionNumber);
        Assert.Equal("beta", versions[1].VersionType);
        Assert.Equal(oldFileName, versions[1].FileName);
        Assert.Equal(InstallFixture.Sha1(oldBytes), versions[1].FileSha1);
        Assert.Equal(oldBytes.LongLength, versions[1].FileSizeBytes);
        var olderPublished = versions[1].PublishedAt;
        Assert.NotNull(olderPublished);
        Assert.Equal(new DateTimeOffset(2025, 10, 1, 12, 0, 0, TimeSpan.Zero), olderPublished.Value);
        Assert.Single(handler.Requests);
        Assert.Equal(Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)), handler.Requests[0]);
    }

    [Fact]
    public async Task GetVersionsAsync_RespectsLimit()
    {
        var (service, handler) = CreateServices();
        var bytes = Encoding.UTF8.GetBytes("mod");
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(
                Version("1.0.0", "release", "a.jar", FileUrl, bytes, versionId: "ver-a"),
                Version("0.9.0", "release", "b.jar", FileUrl, bytes, versionId: "ver-b"),
                Version("0.8.0", "beta", "c.jar", FileUrl, bytes, versionId: "ver-c")));

        var versions = await service.GetVersionsAsync(ProjectId, McVersion, GameLoaderKind.Fabric, limit: 2);

        Assert.Equal(["ver-a", "ver-b"], versions.Select(version => version.VersionId));
    }

    [Fact]
    public async Task GetVersionsAsync_WhenNoVersions_ReturnsEmpty()
    {
        var (service, handler) = CreateServices();
        handler.AddText(Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)), "[]");

        var versions = await service.GetVersionsAsync(ProjectId, McVersion, GameLoaderKind.Fabric);

        Assert.Empty(versions);
    }

    [Fact]
    public async Task GetVersionsAsync_WhenHttpFails_Throws()
    {
        var (service, handler) = CreateServices();
        handler.AddText(Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)), "err", System.Net.HttpStatusCode.InternalServerError);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetVersionsAsync(ProjectId, McVersion, GameLoaderKind.Fabric));

        Assert.Contains("获取 Modrinth 版本列表失败（HTTP 500）", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetVersionsAsync_WhenProjectNotFound_Throws()
    {
        var (service, _) = CreateServices();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetVersionsAsync(ProjectId, McVersion, GameLoaderKind.Fabric));

        Assert.Contains("不存在该项目", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetVersionsAsync_WhenMalformedJson_Throws()
    {
        var (service, handler) = CreateServices();
        handler.AddText(Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)), "not-json");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetVersionsAsync(ProjectId, McVersion, GameLoaderKind.Fabric));

        Assert.Contains("无法解析的版本列表", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(GameLoaderKind.Vanilla)]
    [InlineData(GameLoaderKind.OptiFine)]
    [InlineData(GameLoaderKind.Unknown)]
    public async Task GetVersionsAsync_WithUnsupportedLoader_ThrowsArgumentException(GameLoaderKind loader)
    {
        var (service, handler) = CreateServices();

        await Assert.ThrowsAsync<ArgumentException>(() => service.GetVersionsAsync(ProjectId, McVersion, loader));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GetVersionsAsync_WithInvalidProjectOrMinecraftVersion_ThrowsArgumentException()
    {
        var (service, _) = CreateServices();

        await Assert.ThrowsAsync<ArgumentException>(() => service.GetVersionsAsync("../bad", McVersion, GameLoaderKind.Fabric));
        await Assert.ThrowsAsync<ArgumentException>(() => service.GetVersionsAsync(ProjectId, "../1.21.8", GameLoaderKind.Fabric));
    }

    [Fact]
    public async Task InstallSpecificVersionAsync_InstallsRequestedVersionNotLatest()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-bytes");
        const string oldVersionId = "pJRT8Zxt";
        const string oldVersionNumber = "mc1.21.8-0.7.2-fabric";
        const string oldUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2+mc1.21.8.jar";
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl(oldVersionId),
            JsonSerializer.Serialize(Version(oldVersionNumber, "release", OldFileName, oldUrl, oldBytes, versionId: oldVersionId)));
        handler.Add(oldUrl, oldBytes);

        var result = await service.InstallSpecificVersionAsync(CreateSpecificVersionRequest(game, oldVersionId));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(OldFileName, result.FileName);
        Assert.Equal(oldVersionNumber, result.VersionNumber);
        Assert.Equal("release", result.VersionType);
        Assert.Equal(oldBytes.LongLength, result.BytesDownloaded);
        Assert.False(result.AlreadyInstalled);
        Assert.Empty(result.Dependencies);
        var modsDirectory = ModsDirectory(game);
        Assert.Equal([OldFileName], Directory.GetFiles(modsDirectory).Select(Path.GetFileName));
        Assert.Equal(oldBytes, await File.ReadAllBytesAsync(Path.Combine(modsDirectory, OldFileName)));
        Assert.Equal([ModVersionUrl(oldVersionId), oldUrl], handler.Requests);
    }

    [Fact]
    public async Task InstallSpecificVersionAsync_InstallsPinnedDependenciesOfSelectedVersion()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-bytes");
        var depBytes = Encoding.UTF8.GetBytes("fabric-api-bytes");
        const string oldVersionId = "pJRT8Zxt";
        const string depProjectId = "P7dR8mSH";
        const string depVersionId = "dep-ver";
        const string depFileName = "fabric-api-0.136.1+1.21.8.jar";
        const string depUrl = "https://cdn.modrinth.com/data/P7dR8mSH/versions/dep/fabric-api.jar";
        const string oldUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2+mc1.21.8.jar";
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl(oldVersionId),
            JsonSerializer.Serialize(Version(
                "mc1.21.8-0.7.2-fabric",
                "release",
                OldFileName,
                oldUrl,
                oldBytes,
                versionId: oldVersionId,
                dependencies: [Dependency(depProjectId, "required", depVersionId)])));
        handler.AddText(ProjectUrl(depProjectId), ProjectTitleJson("Fabric API"));
        handler.AddText(
            ModVersionUrl(depVersionId),
            JsonSerializer.Serialize(Version("0.136.1+1.21.8", "release", depFileName, depUrl, depBytes, versionId: depVersionId, projectId: depProjectId)));
        handler.Add(oldUrl, oldBytes);
        handler.Add(depUrl, depBytes);

        var result = await service.InstallSpecificVersionAsync(CreateSpecificVersionRequest(game, oldVersionId));

        Assert.True(result.Succeeded, result.ErrorMessage);
        var dependency = Assert.Single(result.Dependencies);
        Assert.Equal(depProjectId, dependency.ProjectId);
        Assert.Equal("Fabric API", dependency.Title);
        Assert.Equal(depFileName, dependency.FileName);
        Assert.Equal("0.136.1+1.21.8", dependency.VersionNumber);
        Assert.True(dependency.Succeeded);
        Assert.False(dependency.AlreadyInstalled);
        var modsDirectory = ModsDirectory(game);
        Assert.True(File.Exists(Path.Combine(modsDirectory, OldFileName)));
        Assert.True(File.Exists(Path.Combine(modsDirectory, depFileName)));
        Assert.Equal(ModVersionUrl(oldVersionId), handler.Requests[0]);
        var depUrlIndex = handler.Requests.ToList().IndexOf(depUrl);
        var rootDownloadIndex = handler.Requests.ToList().IndexOf(oldUrl);
        Assert.True(depUrlIndex >= 0 && rootDownloadIndex > depUrlIndex);
        Assert.Contains(ModVersionUrl(depVersionId), handler.Requests);
        Assert.DoesNotContain(Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)), handler.Requests);
    }

    [Fact]
    public async Task InstallSpecificVersionAsync_WhenVersionIncompatible_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var bytes = Encoding.UTF8.GetBytes("x");
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl("ver-quilt"),
            JsonSerializer.Serialize(Version("1.0", "release", OldFileName, FileUrl, bytes, versionId: "ver-quilt", loaders: ["quilt"])));

        var result = await service.InstallSpecificVersionAsync(CreateSpecificVersionRequest(game, "ver-quilt"));

        Assert.False(result.Succeeded);
        Assert.Contains("所选版本与当前加载器或 Minecraft 版本不兼容", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([ModVersionUrl("ver-quilt")], handler.Requests);
        Assert.False(Directory.Exists(ModsDirectory(game)));
    }

    [Fact]
    public async Task InstallSpecificVersionAsync_WhenVersionBelongsToOtherProject_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var bytes = Encoding.UTF8.GetBytes("x");
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl("ver-other"),
            JsonSerializer.Serialize(Version("1.0", "release", OldFileName, FileUrl, bytes, versionId: "ver-other", projectId: "OTHERPROJ")));

        var result = await service.InstallSpecificVersionAsync(CreateSpecificVersionRequest(game, "ver-other"));

        Assert.False(result.Succeeded);
        Assert.Contains("所选版本不属于该项目", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([ModVersionUrl("ver-other")], handler.Requests);
        Assert.False(Directory.Exists(ModsDirectory(game)));
    }

    [Fact]
    public async Task InstallSpecificVersionAsync_WhenVersionNotFound_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.InstallSpecificVersionAsync(CreateSpecificVersionRequest(game, "missing-version"));

        Assert.False(result.Succeeded);
        Assert.Contains("所选 mod 版本不存在或已被移除", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([ModVersionUrl("missing-version")], handler.Requests);
        Assert.False(Directory.Exists(ModsDirectory(game)));
    }

    [Fact]
    public async Task InstallSpecificVersionAsync_WithInvalidVersionId_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.InstallSpecificVersionAsync(CreateSpecificVersionRequest(game, "../bad"));

        Assert.False(result.Succeeded);
        Assert.Contains("Modrinth 版本 ID 无效", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InstallSpecificVersionAsync_WhenSameFileExists_SkipsDownload()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-bytes");
        const string oldVersionId = "pJRT8Zxt";
        const string oldUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2+mc1.21.8.jar";
        await WriteModAsync(game, OldFileName, oldBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl(oldVersionId),
            JsonSerializer.Serialize(Version("mc1.21.8-0.7.2-fabric", "release", OldFileName, oldUrl, oldBytes, versionId: oldVersionId)));

        var result = await service.InstallSpecificVersionAsync(CreateSpecificVersionRequest(game, oldVersionId));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.True(result.AlreadyInstalled);
        Assert.Equal(0, result.BytesDownloaded);
        Assert.Equal([ModVersionUrl(oldVersionId)], handler.Requests);
        Assert.Equal(oldBytes, await File.ReadAllBytesAsync(Path.Combine(ModsDirectory(game), OldFileName)));
    }

    [Fact]
    public async Task InstallSpecificVersionAsync_WhenDifferentFileExists_ReturnsFailureAndKeepsExisting()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-bytes");
        var existingBytes = Encoding.UTF8.GetBytes("existing-different");
        const string oldVersionId = "pJRT8Zxt";
        const string oldUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2+mc1.21.8.jar";
        await WriteModAsync(game, OldFileName, existingBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl(oldVersionId),
            JsonSerializer.Serialize(Version("mc1.21.8-0.7.2-fabric", "release", OldFileName, oldUrl, oldBytes, versionId: oldVersionId)));

        var result = await service.InstallSpecificVersionAsync(CreateSpecificVersionRequest(game, oldVersionId));

        Assert.False(result.Succeeded);
        Assert.Contains("已存在同名文件", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("为避免覆盖", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([ModVersionUrl(oldVersionId)], handler.Requests);
        Assert.Equal(existingBytes, await File.ReadAllBytesAsync(Path.Combine(ModsDirectory(game), OldFileName)));
    }

    [Fact]
    public async Task InstallSpecificVersionAsync_WhenHttpFails_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        handler.AddText(ModVersionUrl("ver-old"), "err", System.Net.HttpStatusCode.InternalServerError);

        var result = await service.InstallSpecificVersionAsync(CreateSpecificVersionRequest(game, "ver-old"));

        Assert.False(result.Succeeded);
        Assert.Contains("获取所选 Modrinth 版本失败（HTTP 500）", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([ModVersionUrl("ver-old")], handler.Requests);
    }

    [Fact]
    public async Task InstallSpecificVersionAsync_WhenMalformedJson_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();
        handler.AddText(ModVersionUrl("ver-old"), "not-json");

        var result = await service.InstallSpecificVersionAsync(CreateSpecificVersionRequest(game, "ver-old"));

        Assert.False(result.Succeeded);
        Assert.Contains("无法解析的版本信息", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([ModVersionUrl("ver-old")], handler.Requests);
    }

    [Fact]
    public async Task InstallSpecificVersionAsync_WithUnsupportedLoader_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.InstallSpecificVersionAsync(
            CreateSpecificVersionRequest(game, "ver-old", loader: GameLoaderKind.Vanilla));

        Assert.False(result.Succeeded);
        Assert.Contains("仅 Fabric、Quilt、Forge 与 NeoForge", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InstallSpecificVersionAsync_WhenDependencyFails_ReturnsFailureWithDependencyResult()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-bytes");
        var depBytes = Encoding.UTF8.GetBytes("fabric-api-bytes");
        const string oldVersionId = "pJRT8Zxt";
        const string depProjectId = "P7dR8mSH";
        const string depFileName = "fabric-api-0.136.1+1.21.8.jar";
        const string depUrl = "https://cdn.modrinth.com/data/P7dR8mSH/versions/dep/fabric-api.jar";
        const string oldUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2+mc1.21.8.jar";
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl(oldVersionId),
            JsonSerializer.Serialize(Version("mc1.21.8-0.7.2-fabric", "release", OldFileName, oldUrl, oldBytes, versionId: oldVersionId, dependencies: [Dependency(depProjectId)])));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(depProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version("0.136.1+1.21.8", "release", depFileName, depUrl, depBytes, projectId: depProjectId)));

        var result = await service.InstallSpecificVersionAsync(CreateSpecificVersionRequest(game, oldVersionId));

        Assert.False(result.Succeeded);
        Assert.Contains("安装必需依赖", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("下载 mod 失败（HTTP 404）", result.ErrorMessage, StringComparison.Ordinal);
        var dependency = Assert.Single(result.Dependencies);
        Assert.False(dependency.Succeeded);
        Assert.Equal(depProjectId, dependency.ProjectId);
        var modsDirectory = ModsDirectory(game);
        Assert.False(File.Exists(Path.Combine(modsDirectory, OldFileName)));
        Assert.False(File.Exists(Path.Combine(modsDirectory, depFileName)));
        Assert.DoesNotContain(oldUrl, handler.Requests);
    }

    [Fact]
    public async Task CheckDuplicatesAsync_GroupsSameProjectVersionsAndSortsNewestFirst()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("sodium-0.7.3");
        var oldestBytes = Encoding.UTF8.GetBytes("sodium-0.7.0");
        var lithiumBytes = Encoding.UTF8.GetBytes("lithium-0.6.13");
        var unknownBytes = Encoding.UTF8.GetBytes("custom-mod");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var newSha = await WriteModAsync(game, FileName, newBytes);
        var oldestSha = await WriteModAsync(game, "sodium-fabric-0.7.0+mc1.21.8.jar", oldestBytes);
        var lithiumSha = await WriteModAsync(game, "lithium-fabric-0.6.13+mc1.21.8.jar", lithiumBytes);
        await WriteModAsync(game, "custom-mod.jar", unknownBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson(
                (oldSha, Version(
                    "mc1.21.8-0.7.2-fabric",
                    "release",
                    OldFileName,
                    "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2+mc1.21.8.jar",
                    oldBytes,
                    versionId: "pJRT8Zxt",
                    datePublished: "2025-10-09T20:37:15.691991Z")),
                (newSha, Version(
                    ReleaseVersionNumber,
                    "release",
                    FileName,
                    FileUrl,
                    newBytes,
                    versionId: "7pwil2dy",
                    datePublished: "2025-11-10T18:49:39.796580Z")),
                (oldestSha, Version(
                    "mc1.21.8-0.7.0-fabric",
                    "release",
                    "sodium-fabric-0.7.0+mc1.21.8.jar",
                    "https://cdn.modrinth.com/data/AANobbMI/versions/24jH02Sf/sodium-fabric-0.7.0+mc1.21.8.jar",
                    oldestBytes,
                    versionId: "24jH02Sf")),
                (lithiumSha, Version(
                    "mc1.21.8-0.6.13-fabric",
                    "release",
                    "lithium-fabric-0.6.13+mc1.21.8.jar",
                    "https://cdn.modrinth.com/data/gvQqBUqZ/versions/abc/lithium-fabric-0.6.13+mc1.21.8.jar",
                    lithiumBytes,
                    versionId: "abc",
                    projectId: "gvQqBUqZ",
                    datePublished: "2025-11-01T00:00:00Z"))));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));

        var result = await service.CheckDuplicatesAsync(CreateDuplicateRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(5, result.ScannedCount);
        Assert.Equal(4, result.IdentifiedCount);
        var group = Assert.Single(result.Groups);
        Assert.Equal(ProjectId, group.ProjectId);
        Assert.Equal("Sodium", group.ProjectTitle);
        Assert.Equal(3, group.Files.Count);
        Assert.Equal(FileName, group.Files[0].FileName);
        Assert.Equal(ReleaseVersionNumber, group.Files[0].VersionNumber);
        Assert.Equal("release", group.Files[0].VersionType);
        Assert.Equal("7pwil2dy", group.Files[0].VersionId);
        var newestPublished = group.Files[0].PublishedAt;
        Assert.NotNull(newestPublished);
        Assert.Equal(new DateTimeOffset(2025, 11, 10, 18, 49, 39, TimeSpan.Zero).AddTicks(7_965_800), newestPublished.Value);
        Assert.Equal(OldFileName, group.Files[1].FileName);
        Assert.Equal("mc1.21.8-0.7.2-fabric", group.Files[1].VersionNumber);
        Assert.Equal("pJRT8Zxt", group.Files[1].VersionId);
        var olderPublished = group.Files[1].PublishedAt;
        Assert.NotNull(olderPublished);
        Assert.Equal(new DateTimeOffset(2025, 10, 9, 20, 37, 15, TimeSpan.Zero).AddTicks(6_919_910), olderPublished.Value);
        // 缺少 date_published 的版本排在最后，但仍保留版本号与文件名。
        Assert.Equal("sodium-fabric-0.7.0+mc1.21.8.jar", group.Files[2].FileName);
        Assert.Equal("mc1.21.8-0.7.0-fabric", group.Files[2].VersionNumber);
        Assert.Null(group.Files[2].PublishedAt);
        Assert.Equal([Canon(DuplicateUrl), ProjectUrl(ProjectId)], handler.Requests);
        var body = Assert.Single(handler.RequestBodies);
        using var document = JsonDocument.Parse(body);
        Assert.Equal("sha1", document.RootElement.GetProperty("algorithm").GetString());
        var hashes = document.RootElement.GetProperty("hashes").EnumerateArray().Select(item => item.GetString()).ToList();
        Assert.Equal(5, hashes.Count);
        Assert.Contains(newSha, hashes);
        Assert.Contains(oldSha, hashes);
        Assert.Contains(oldestSha, hashes);
        Assert.Contains(lithiumSha, hashes);
        Assert.False(document.RootElement.TryGetProperty("loaders", out _));
        Assert.False(document.RootElement.TryGetProperty("game_versions", out _));
    }

    [Fact]
    public async Task CheckDuplicatesAsync_WhenNoProjectHasMultipleFiles_ReturnsEmptyAndSkipsTitleLookup()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var sodiumBytes = Encoding.UTF8.GetBytes("sodium-0.7.3");
        var lithiumBytes = Encoding.UTF8.GetBytes("lithium-0.6.13");
        var sodiumSha = await WriteModAsync(game, FileName, sodiumBytes);
        var lithiumSha = await WriteModAsync(game, "lithium-fabric-0.6.13+mc1.21.8.jar", lithiumBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson(
                (sodiumSha, Version(ReleaseVersionNumber, "release", FileName, FileUrl, sodiumBytes, versionId: "7pwil2dy", datePublished: "2025-11-10T18:49:39Z")),
                (lithiumSha, Version(
                    "mc1.21.8-0.6.13-fabric",
                    "release",
                    "lithium-fabric-0.6.13+mc1.21.8.jar",
                    "https://cdn.modrinth.com/data/gvQqBUqZ/versions/abc/lithium.jar",
                    lithiumBytes,
                    versionId: "abc",
                    projectId: "gvQqBUqZ"))));

        var result = await service.CheckDuplicatesAsync(CreateDuplicateRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(2, result.ScannedCount);
        Assert.Equal(2, result.IdentifiedCount);
        Assert.Empty(result.Groups);
        Assert.Equal([Canon(DuplicateUrl)], handler.Requests);
    }

    [Fact]
    public async Task CheckDuplicatesAsync_IgnoresDisabledJarsUnknownHashesAndNonJars()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var newBytes = Encoding.UTF8.GetBytes("sodium-0.7.3");
        var disabledBytes = Encoding.UTF8.GetBytes("sodium-0.7.2-disabled");
        var unknownBytes = Encoding.UTF8.GetBytes("unknown-mod");
        var newSha = await WriteModAsync(game, FileName, newBytes);
        var unknownSha = await WriteModAsync(game, "custom-mod.jar", unknownBytes);
        var modsDirectory = ModsDirectory(game);
        var disabledSha = InstallFixture.Sha1(disabledBytes);
        await File.WriteAllBytesAsync(Path.Combine(modsDirectory, OldFileName + ".disabled"), disabledBytes);
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "readme.txt"), "not a mod");
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson(
                (newSha, Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes, versionId: "7pwil2dy", datePublished: "2025-11-10T18:49:39Z")),
                (disabledSha, Version("mc1.21.8-0.7.2-fabric", "release", OldFileName, "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2.jar", disabledBytes, versionId: "pJRT8Zxt"))));

        var result = await service.CheckDuplicatesAsync(CreateDuplicateRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(2, result.ScannedCount);
        Assert.Equal(1, result.IdentifiedCount);
        Assert.Empty(result.Groups);
        Assert.Equal([Canon(DuplicateUrl)], handler.Requests);
        var body = Assert.Single(handler.RequestBodies);
        Assert.Contains(newSha, body, StringComparison.Ordinal);
        Assert.Contains(unknownSha, body, StringComparison.Ordinal);
        Assert.DoesNotContain(disabledSha, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckDuplicatesAsync_WhenModsDirectoryMissing_ReturnsEmptySuccessWithoutRequests()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.CheckDuplicatesAsync(CreateDuplicateRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(0, result.ScannedCount);
        Assert.Equal(0, result.IdentifiedCount);
        Assert.Empty(result.Groups);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CheckDuplicatesAsync_WhenHttpFails_ReturnsFailureWithoutTitleLookup()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        await WriteModAsync(game, OldFileName, Encoding.UTF8.GetBytes("old-sodium-0.7.2"));
        await WriteModAsync(game, FileName, Encoding.UTF8.GetBytes("new-sodium-0.7.3"));
        var (service, handler) = CreateServices();
        handler.AddText(Canon(DuplicateUrl), "server error", System.Net.HttpStatusCode.InternalServerError);

        var result = await service.CheckDuplicatesAsync(CreateDuplicateRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("检查 Modrinth 重复 mod 失败（HTTP 500）。请稍后重试。", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(2, result.ScannedCount);
        Assert.Equal(0, result.IdentifiedCount);
        Assert.Empty(result.Groups);
        Assert.Equal([Canon(DuplicateUrl)], handler.Requests);
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("[]")]
    public async Task CheckDuplicatesAsync_WhenMalformedJson_ReturnsFailure(string payload)
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        await WriteModAsync(game, FileName, Encoding.UTF8.GetBytes("sodium-0.7.3"));
        var (service, handler) = CreateServices();
        handler.AddText(Canon(DuplicateUrl), payload);

        var result = await service.CheckDuplicatesAsync(CreateDuplicateRequest(game));

        Assert.False(result.Succeeded);
        Assert.Equal("Modrinth 返回了无法解析的重复 mod 数据。", result.ErrorMessage);
        Assert.Equal(1, result.ScannedCount);
        Assert.Equal(0, result.IdentifiedCount);
        Assert.Empty(result.Groups);
        Assert.Equal([Canon(DuplicateUrl)], handler.Requests);
    }

    [Fact]
    public async Task CheckDuplicatesAsync_SplitsHashesIntoBatchesOf64AndMergesGroups()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var entries = new List<(string Hash, Dictionary<string, object?> Version)>();
        for (var i = 0; i < 63; i++)
        {
            var bytes = Encoding.UTF8.GetBytes("custom-" + i);
            var fileName = $"custom-mod-{i:D2}.jar";
            var sha = await WriteModAsync(game, fileName, bytes);
            entries.Add((sha, Version(
                $"1.0.{i}",
                "release",
                fileName,
                $"https://cdn.modrinth.com/data/P{i:D4}/versions/v{i}/custom.jar",
                bytes,
                versionId: $"v{i}",
                projectId: $"P{i:D4}")));
        }

        var oldBytes = Encoding.UTF8.GetBytes("sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("sodium-0.7.3");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var newSha = await WriteModAsync(game, FileName, newBytes);
        entries.Add((oldSha, Version(
            "mc1.21.8-0.7.2-fabric",
            "release",
            OldFileName,
            "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2.jar",
            oldBytes,
            versionId: "pJRT8Zxt",
            datePublished: "2025-10-09T20:37:15Z")));
        entries.Add((newSha, Version(
            ReleaseVersionNumber,
            "release",
            FileName,
            FileUrl,
            newBytes,
            versionId: "7pwil2dy",
            datePublished: "2025-11-10T18:49:39Z")));
        var (service, handler) = CreateServices();
        handler.AddText(Canon(DuplicateUrl), UpdateMapJson(entries.ToArray()));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));

        var result = await service.CheckDuplicatesAsync(CreateDuplicateRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(65, result.ScannedCount);
        Assert.Equal(65, result.IdentifiedCount);
        var group = Assert.Single(result.Groups);
        Assert.Equal(ProjectId, group.ProjectId);
        // 0.7.2 与 0.7.3 分属两批哈希，仍应合并为同一重复组并按发布时间从新到旧排序。
        Assert.Equal([FileName, OldFileName], group.Files.Select(file => file.FileName).ToList());
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(2, handler.RequestBodies.Count);
        using var first = JsonDocument.Parse(handler.RequestBodies[0]);
        using var second = JsonDocument.Parse(handler.RequestBodies[1]);
        Assert.Equal(64, first.RootElement.GetProperty("hashes").GetArrayLength());
        Assert.Equal(1, second.RootElement.GetProperty("hashes").GetArrayLength());
    }

    [Fact]
    public async Task CheckDuplicatesAsync_WithIdenticalContentUnderDifferentNames_ListsAllFiles()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var bytes = Encoding.UTF8.GetBytes("same-sodium-content");
        var sha = await WriteModAsync(game, "sodium-copy-a.jar", bytes);
        await WriteModAsync(game, "sodium-copy-b.jar", bytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson((sha, Version(ReleaseVersionNumber, "release", "sodium-copy-a.jar", FileUrl, bytes, versionId: "7pwil2dy", datePublished: "2025-11-10T18:49:39Z"))));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));

        var result = await service.CheckDuplicatesAsync(CreateDuplicateRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(2, result.ScannedCount);
        Assert.Equal(1, result.IdentifiedCount);
        var group = Assert.Single(result.Groups);
        Assert.Equal(["sodium-copy-a.jar", "sodium-copy-b.jar"], group.Files.Select(file => file.FileName).ToList());
        Assert.All(group.Files, file => Assert.Equal(ReleaseVersionNumber, file.VersionNumber));
        var body = Assert.Single(handler.RequestBodies);
        Assert.Contains(sha, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckDuplicatesAsync_WhenTitleLookupFails_FallsBackToProjectId()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("sodium-0.7.3");
        var oldSha = await WriteModAsync(game, OldFileName, oldBytes);
        var newSha = await WriteModAsync(game, FileName, newBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson(
                (oldSha, Version("mc1.21.8-0.7.2-fabric", "release", OldFileName, "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2.jar", oldBytes, versionId: "pJRT8Zxt", datePublished: "2025-10-09T20:37:15Z")),
                (newSha, Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes, versionId: "7pwil2dy", datePublished: "2025-11-10T18:49:39Z"))));
        // 不注册项目标题地址：桩返回 404，标题回退为项目 ID。

        var result = await service.CheckDuplicatesAsync(CreateDuplicateRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        var group = Assert.Single(result.Groups);
        Assert.Equal(ProjectId, group.ProjectTitle);
        Assert.Equal(2, group.Files.Count);
        Assert.Equal([Canon(DuplicateUrl), ProjectUrl(ProjectId)], handler.Requests);
    }

    [Fact]
    public async Task CheckDuplicatesAsync_WhenVersionDirectoryMissing_ReturnsFailureWithoutRequests()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(game, "versions"));
        var (service, handler) = CreateServices();

        var result = await service.CheckDuplicatesAsync(CreateDuplicateRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("未找到该版本的目录", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(0, result.ScannedCount);
        Assert.Equal(0, result.IdentifiedCount);
        Assert.Empty(result.Groups);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CheckDependenciesAsync_ReportsMissingRequiredDependencyWithPinnedVersion()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var irisBytes = Encoding.UTF8.GetBytes("iris-1.9.6");
        var irisSha = await WriteModAsync(game, IrisFileName, irisBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson((irisSha, Version(
                IrisVersionNumber,
                "release",
                IrisFileName,
                IrisUrl,
                irisBytes,
                versionId: IrisVersionId,
                projectId: IrisProjectId,
                dependencies: [Dependency(ProjectId, versionId: "pJRT8Zxt")],
                datePublished: "2025-10-09T19:56:55Z"))));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(1, result.ScannedCount);
        Assert.Equal(1, result.IdentifiedCount);
        var missing = Assert.Single(result.MissingDependencies);
        Assert.Equal(ProjectId, missing.ProjectId);
        Assert.Equal("Sodium", missing.ProjectTitle);
        Assert.Equal("pJRT8Zxt", missing.PinnedVersionId);
        Assert.Equal([IrisFileName], missing.RequiredByFiles);
        Assert.Equal([Canon(DuplicateUrl), ProjectUrl(ProjectId)], handler.Requests);
        var body = Assert.Single(handler.RequestBodies);
        using var document = JsonDocument.Parse(body);
        Assert.Equal("sha1", document.RootElement.GetProperty("algorithm").GetString());
        Assert.False(document.RootElement.TryGetProperty("loaders", out _));
        Assert.False(document.RootElement.TryGetProperty("game_versions", out _));
    }

    [Fact]
    public async Task CheckDependenciesAsync_WhenRequiredProjectInstalled_ReportsNoMissingDependency()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var irisBytes = Encoding.UTF8.GetBytes("iris-1.9.6");
        var sodiumBytes = Encoding.UTF8.GetBytes("sodium-0.7.3");
        var irisSha = await WriteModAsync(game, IrisFileName, irisBytes);
        var sodiumSha = await WriteModAsync(game, FileName, sodiumBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson(
                (irisSha, Version(
                    IrisVersionNumber,
                    "release",
                    IrisFileName,
                    IrisUrl,
                    irisBytes,
                    versionId: IrisVersionId,
                    projectId: IrisProjectId,
                    dependencies: [Dependency(ProjectId, versionId: "pJRT8Zxt")])),
                (sodiumSha, Version(ReleaseVersionNumber, "release", FileName, FileUrl, sodiumBytes, versionId: "7pwil2dy"))));

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(2, result.ScannedCount);
        Assert.Equal(2, result.IdentifiedCount);
        Assert.Empty(result.MissingDependencies);
        // 依赖项目已安装（任一版本）即视为满足，不需要查询任何项目标题。
        Assert.Equal([Canon(DuplicateUrl)], handler.Requests);
    }

    [Fact]
    public async Task CheckDependenciesAsync_IgnoresOptionalEmbeddedIncompatibleAndInvalidDependencies()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var bytes = Encoding.UTF8.GetBytes("mod-with-deps");
        var sha = await WriteModAsync(game, "mod-with-deps.jar", bytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson((sha, Version(
                "1.0.0",
                "release",
                "mod-with-deps.jar",
                "https://cdn.modrinth.com/data/MOD00001/versions/v1/mod-with-deps.jar",
                bytes,
                versionId: "v1",
                projectId: "MOD00001",
                dependencies:
                [
                    Dependency("Missing1"),
                    Dependency("Missing2", "optional"),
                    Dependency("Missing3", "embedded"),
                    Dependency("Missing4", "incompatible"),
                    Dependency("bad id!", "required"),
                    Dependency("", "required")
                ]))));

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(1, result.ScannedCount);
        Assert.Equal(1, result.IdentifiedCount);
        var missing = Assert.Single(result.MissingDependencies);
        Assert.Equal("Missing1", missing.ProjectId);
        // 未注册项目标题：回退为项目 ID。
        Assert.Equal("Missing1", missing.ProjectTitle);
        Assert.Null(missing.PinnedVersionId);
        Assert.Equal(["mod-with-deps.jar"], missing.RequiredByFiles);
        Assert.Equal([Canon(DuplicateUrl), ProjectUrl("Missing1")], handler.Requests);
    }

    [Fact]
    public async Task CheckDependenciesAsync_WithMultipleRequiringMods_UsesUnanimousPinnedVersionAndSortedFiles()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var alphaBytes = Encoding.UTF8.GetBytes("alpha-mod");
        var betaBytes = Encoding.UTF8.GetBytes("beta-mod");
        var alphaSha = await WriteModAsync(game, "alpha-mod.jar", alphaBytes);
        var betaSha = await WriteModAsync(game, "beta-mod.jar", betaBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson(
                (alphaSha, Version(
                    "1.0.0",
                    "release",
                    "alpha-mod.jar",
                    "https://cdn.modrinth.com/data/MOD0000A/versions/a/alpha.jar",
                    alphaBytes,
                    versionId: "a",
                    projectId: "MOD0000A",
                    dependencies: [Dependency(ProjectId, versionId: "pJRT8Zxt")])),
                (betaSha, Version(
                    "2.0.0",
                    "release",
                    "beta-mod.jar",
                    "https://cdn.modrinth.com/data/MOD0000B/versions/b/beta.jar",
                    betaBytes,
                    versionId: "b",
                    projectId: "MOD0000B",
                    dependencies: [Dependency(ProjectId, versionId: "pJRT8Zxt")]))));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(2, result.ScannedCount);
        Assert.Equal(2, result.IdentifiedCount);
        var missing = Assert.Single(result.MissingDependencies);
        Assert.Equal(ProjectId, missing.ProjectId);
        Assert.Equal("Sodium", missing.ProjectTitle);
        Assert.Equal("pJRT8Zxt", missing.PinnedVersionId);
        Assert.Equal(["alpha-mod.jar", "beta-mod.jar"], missing.RequiredByFiles);
        Assert.Equal([Canon(DuplicateUrl), ProjectUrl(ProjectId)], handler.Requests);
    }

    [Fact]
    public async Task CheckDependenciesAsync_WithConflictingPinnedVersions_LeavesPinnedNull()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var alphaBytes = Encoding.UTF8.GetBytes("alpha-mod");
        var betaBytes = Encoding.UTF8.GetBytes("beta-mod");
        var alphaSha = await WriteModAsync(game, "alpha-mod.jar", alphaBytes);
        var betaSha = await WriteModAsync(game, "beta-mod.jar", betaBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson(
                (alphaSha, Version(
                    "1.0.0",
                    "release",
                    "alpha-mod.jar",
                    "https://cdn.modrinth.com/data/MOD0000A/versions/a/alpha.jar",
                    alphaBytes,
                    versionId: "a",
                    projectId: "MOD0000A",
                    dependencies: [Dependency(ProjectId, versionId: "pJRT8Zxt")])),
                (betaSha, Version(
                    "2.0.0",
                    "release",
                    "beta-mod.jar",
                    "https://cdn.modrinth.com/data/MOD0000B/versions/b/beta.jar",
                    betaBytes,
                    versionId: "b",
                    projectId: "MOD0000B",
                    dependencies: [Dependency(ProjectId, versionId: "24jH02Sf")]))));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        var missing = Assert.Single(result.MissingDependencies);
        Assert.Equal(ProjectId, missing.ProjectId);
        // 两个依赖方指定的固定版本不一致：不强行选择，安装时取最新兼容版本。
        Assert.Null(missing.PinnedVersionId);
        Assert.Equal(["alpha-mod.jar", "beta-mod.jar"], missing.RequiredByFiles);
        Assert.Equal([Canon(DuplicateUrl), ProjectUrl(ProjectId)], handler.Requests);
    }

    [Fact]
    public async Task CheckDependenciesAsync_IgnoresSelfDependency()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var bytes = Encoding.UTF8.GetBytes("self-dep");
        var sha = await WriteModAsync(game, "self-dep.jar", bytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson((sha, Version(
                "1.0.0",
                "release",
                "self-dep.jar",
                "https://cdn.modrinth.com/data/MOD00001/versions/v1/self-dep.jar",
                bytes,
                versionId: "v1",
                projectId: "MOD00001",
                dependencies: [Dependency("MOD00001")]))));

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Empty(result.MissingDependencies);
        Assert.Equal([Canon(DuplicateUrl)], handler.Requests);
    }

    [Fact]
    public async Task CheckDependenciesAsync_IgnoresDisabledJarsUnknownHashesAndNonJars()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var irisBytes = Encoding.UTF8.GetBytes("iris-1.9.6");
        var disabledBytes = Encoding.UTF8.GetBytes("sodium-disabled");
        var unknownBytes = Encoding.UTF8.GetBytes("unknown-mod");
        var irisSha = await WriteModAsync(game, IrisFileName, irisBytes);
        var unknownSha = await WriteModAsync(game, "custom-mod.jar", unknownBytes);
        var modsDirectory = ModsDirectory(game);
        var disabledSha = InstallFixture.Sha1(disabledBytes);
        await File.WriteAllBytesAsync(Path.Combine(modsDirectory, OldFileName + ".disabled"), disabledBytes);
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "readme.txt"), "not a mod");
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson(
                (irisSha, Version(
                    IrisVersionNumber,
                    "release",
                    IrisFileName,
                    IrisUrl,
                    irisBytes,
                    versionId: IrisVersionId,
                    projectId: IrisProjectId,
                    dependencies: [Dependency(ProjectId, versionId: "pJRT8Zxt")])),
                (unknownSha, Version(
                    "1.0.0",
                    "release",
                    "custom-mod.jar",
                    "https://cdn.modrinth.com/data/gvQqBUqZ/versions/u/custom.jar",
                    unknownBytes,
                    versionId: "u",
                    projectId: "gvQqBUqZ")),
                (disabledSha, Version(
                    "mc1.21.8-0.7.2-fabric",
                    "release",
                    OldFileName,
                    "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2.jar",
                    disabledBytes,
                    versionId: "pJRT8Zxt"))));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(2, result.ScannedCount);
        Assert.Equal(2, result.IdentifiedCount);
        var missing = Assert.Single(result.MissingDependencies);
        Assert.Equal(ProjectId, missing.ProjectId);
        Assert.Equal("pJRT8Zxt", missing.PinnedVersionId);
        Assert.Equal([IrisFileName], missing.RequiredByFiles);
        // 被禁用的 sodium jar 不参与识别：既不发送它的哈希，也不能满足依赖。
        Assert.Equal([Canon(DuplicateUrl), ProjectUrl(ProjectId)], handler.Requests);
        var body = Assert.Single(handler.RequestBodies);
        Assert.Contains(irisSha, body, StringComparison.Ordinal);
        Assert.Contains(unknownSha, body, StringComparison.Ordinal);
        Assert.DoesNotContain(disabledSha, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckDependenciesAsync_WhenModsDirectoryMissing_ReturnsEmptySuccessWithoutRequests()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(0, result.ScannedCount);
        Assert.Equal(0, result.IdentifiedCount);
        Assert.Empty(result.MissingDependencies);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CheckDependenciesAsync_WhenHttpFails_ReturnsFailureWithoutTitleLookup()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        await WriteModAsync(game, IrisFileName, Encoding.UTF8.GetBytes("iris-1.9.6"));
        var (service, handler) = CreateServices();
        handler.AddText(Canon(DuplicateUrl), "server error", System.Net.HttpStatusCode.InternalServerError);

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("检查 Modrinth 依赖失败（HTTP 500）。请稍后重试。", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(1, result.ScannedCount);
        Assert.Equal(0, result.IdentifiedCount);
        Assert.Empty(result.MissingDependencies);
        Assert.Equal([Canon(DuplicateUrl)], handler.Requests);
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("[]")]
    public async Task CheckDependenciesAsync_WhenMalformedJson_ReturnsFailure(string payload)
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        await WriteModAsync(game, IrisFileName, Encoding.UTF8.GetBytes("iris-1.9.6"));
        var (service, handler) = CreateServices();
        handler.AddText(Canon(DuplicateUrl), payload);

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.False(result.Succeeded);
        Assert.Equal("Modrinth 返回了无法解析的依赖数据。", result.ErrorMessage);
        Assert.Equal(1, result.ScannedCount);
        Assert.Equal(0, result.IdentifiedCount);
        Assert.Empty(result.MissingDependencies);
        Assert.Equal([Canon(DuplicateUrl)], handler.Requests);
    }

    [Fact]
    public async Task CheckDependenciesAsync_SplitsHashesIntoBatchesOf64AndMergesMissingDependencies()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var entries = new List<(string Hash, Dictionary<string, object?> Version)>();
        for (var i = 0; i < 64; i++)
        {
            var bytes = Encoding.UTF8.GetBytes("custom-dep-" + i);
            var fileName = $"custom-mod-{i:D2}.jar";
            var sha = await WriteModAsync(game, fileName, bytes);
            entries.Add((sha, Version(
                $"1.0.{i}",
                "release",
                fileName,
                $"https://cdn.modrinth.com/data/P{i:D4}/versions/v{i}/custom.jar",
                bytes,
                versionId: $"v{i}",
                projectId: $"P{i:D4}")));
        }

        var irisBytes = Encoding.UTF8.GetBytes("iris-1.9.6");
        var irisSha = await WriteModAsync(game, IrisFileName, irisBytes);
        entries.Add((irisSha, Version(
            IrisVersionNumber,
            "release",
            IrisFileName,
            IrisUrl,
            irisBytes,
            versionId: IrisVersionId,
            projectId: IrisProjectId,
            dependencies: [Dependency(ProjectId, versionId: "pJRT8Zxt")])));
        var (service, handler) = CreateServices();
        handler.AddText(Canon(DuplicateUrl), UpdateMapJson(entries.ToArray()));
        handler.AddText(ProjectUrl(ProjectId), ProjectTitleJson("Sodium"));

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(65, result.ScannedCount);
        Assert.Equal(65, result.IdentifiedCount);
        var missing = Assert.Single(result.MissingDependencies);
        Assert.Equal(ProjectId, missing.ProjectId);
        Assert.Equal("pJRT8Zxt", missing.PinnedVersionId);
        Assert.Equal([IrisFileName], missing.RequiredByFiles);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(2, handler.RequestBodies.Count);
        using var first = JsonDocument.Parse(handler.RequestBodies[0]);
        using var second = JsonDocument.Parse(handler.RequestBodies[1]);
        Assert.Equal(64, first.RootElement.GetProperty("hashes").GetArrayLength());
        Assert.Equal(1, second.RootElement.GetProperty("hashes").GetArrayLength());
    }

    [Fact]
    public async Task CheckDependenciesAsync_WhenTitleLookupFails_FallsBackToProjectId()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var irisBytes = Encoding.UTF8.GetBytes("iris-1.9.6");
        var irisSha = await WriteModAsync(game, IrisFileName, irisBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            Canon(DuplicateUrl),
            UpdateMapJson((irisSha, Version(
                IrisVersionNumber,
                "release",
                IrisFileName,
                IrisUrl,
                irisBytes,
                versionId: IrisVersionId,
                projectId: IrisProjectId,
                dependencies: [Dependency(ProjectId, versionId: "pJRT8Zxt")]))));
        // 不注册项目标题地址：桩返回 404，标题回退为项目 ID。

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        var missing = Assert.Single(result.MissingDependencies);
        Assert.Equal(ProjectId, missing.ProjectTitle);
        Assert.Equal([Canon(DuplicateUrl), ProjectUrl(ProjectId)], handler.Requests);
    }

    [Fact]
    public async Task CheckDependenciesAsync_WithUnsupportedLoader_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        await WriteModAsync(game, IrisFileName, Encoding.UTF8.GetBytes("iris-1.9.6"));
        var (service, handler) = CreateServices();

        var result = await service.CheckDependenciesAsync(
            CreateDependencyCheckRequest(game, loader: GameLoaderKind.Vanilla));

        Assert.False(result.Succeeded);
        Assert.Contains("仅 Fabric、Quilt、Forge 与 NeoForge 实例支持检查 Modrinth mod 依赖。", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CheckDependenciesAsync_WithInvalidMinecraftVersion_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.CheckDependenciesAsync(
            CreateDependencyCheckRequest(game, minecraftVersion: "../1.21.8"));

        Assert.False(result.Succeeded);
        Assert.Contains("Minecraft 版本 ID 无效，无法检查 mod 依赖。", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CheckDependenciesAsync_WhenVersionDirectoryMissing_ReturnsFailureWithoutRequests()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(game, "versions"));
        var (service, handler) = CreateServices();

        var result = await service.CheckDependenciesAsync(CreateDependencyCheckRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("未找到该版本的目录", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(result.MissingDependencies);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InstallMissingDependencyAsync_WithPinnedVersion_InstallsThatVersionWithRequiredDependencies()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-bytes");
        var depBytes = Encoding.UTF8.GetBytes("fabric-api-bytes");
        const string oldVersionId = "pJRT8Zxt";
        const string depProjectId = "P7dR8mSH";
        const string depFileName = "fabric-api-0.136.1+1.21.8.jar";
        const string depUrl = "https://cdn.modrinth.com/data/P7dR8mSH/versions/dep/fabric-api.jar";
        const string oldUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2+mc1.21.8.jar";
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl(oldVersionId),
            JsonSerializer.Serialize(Version(
                "mc1.21.8-0.7.2-fabric",
                "release",
                OldFileName,
                oldUrl,
                oldBytes,
                versionId: oldVersionId,
                datePublished: "2025-10-09T20:37:15Z",
                dependencies: [Dependency(depProjectId)])));
        handler.AddText(ProjectUrl(depProjectId), ProjectTitleJson("Fabric API"));
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(depProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version("0.136.1+1.21.8", "release", depFileName, depUrl, depBytes, projectId: depProjectId)));
        handler.Add(oldUrl, oldBytes);
        handler.Add(depUrl, depBytes);

        var result = await service.InstallMissingDependencyAsync(
            CreateMissingDependencyInstallRequest(game, pinnedVersionId: oldVersionId));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal("mc1.21.8-0.7.2-fabric", result.VersionNumber);
        Assert.Equal(OldFileName, result.FileName);
        Assert.Equal(oldBytes.LongLength, result.BytesDownloaded);
        var dependency = Assert.Single(result.Dependencies);
        Assert.True(dependency.Succeeded);
        Assert.Equal(depProjectId, dependency.ProjectId);
        Assert.Equal(depFileName, dependency.FileName);
        var modsDirectory = ModsDirectory(game);
        Assert.Equal(
            [depFileName, OldFileName],
            Directory.GetFiles(modsDirectory).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToList());
        Assert.True(RequestIndex(handler, depUrl) < RequestIndex(handler, oldUrl));
        Assert.DoesNotContain(Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric)), handler.Requests);
    }

    [Fact]
    public async Task InstallMissingDependencyAsync_WithoutPinnedVersion_InstallsLatestCompatible()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var bytes = Encoding.UTF8.GetBytes("sodium-0.7.3");
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        var (service, handler) = CreateServices();
        handler.AddText(versionsUrl, VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, bytes)));
        handler.Add(FileUrl, bytes);

        var result = await service.InstallMissingDependencyAsync(CreateMissingDependencyInstallRequest(game));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(ReleaseVersionNumber, result.VersionNumber);
        Assert.Equal(FileName, result.FileName);
        Assert.Empty(result.Dependencies);
        Assert.Equal([versionsUrl, FileUrl], handler.Requests);
        Assert.Equal([FileName], Directory.GetFiles(ModsDirectory(game)).Select(Path.GetFileName).ToList());
    }

    [Fact]
    public async Task InstallMissingDependencyAsync_WhenPinnedVersionUnavailable_FallsBackToLatestCompatible()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var bytes = Encoding.UTF8.GetBytes("sodium-0.7.3");
        const string missingVersionId = "pJRT8Zxt";
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        var (service, handler) = CreateServices();
        // 不注册固定版本地址：桩返回 404，回退到最新兼容版本。
        handler.AddText(versionsUrl, VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, bytes)));
        handler.Add(FileUrl, bytes);

        var result = await service.InstallMissingDependencyAsync(
            CreateMissingDependencyInstallRequest(game, pinnedVersionId: missingVersionId));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(ReleaseVersionNumber, result.VersionNumber);
        Assert.Equal(FileName, result.FileName);
        Assert.Equal([ModVersionUrl(missingVersionId), versionsUrl, FileUrl], handler.Requests);
    }

    [Fact]
    public async Task InstallMissingDependencyAsync_WhenPinnedVersionIncompatible_FallsBackToLatestCompatible()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        var newBytes = Encoding.UTF8.GetBytes("sodium-0.7.3");
        const string oldVersionId = "pJRT8Zxt";
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl(oldVersionId),
            JsonSerializer.Serialize(Version(
                "mc1.21.8-0.7.2-fabric",
                "release",
                OldFileName,
                "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2.jar",
                oldBytes,
                versionId: oldVersionId,
                loaders: ["forge"])));
        handler.AddText(versionsUrl, VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes)));
        handler.Add(FileUrl, newBytes);

        var result = await service.InstallMissingDependencyAsync(
            CreateMissingDependencyInstallRequest(game, pinnedVersionId: oldVersionId));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(ReleaseVersionNumber, result.VersionNumber);
        Assert.Equal(FileName, result.FileName);
        Assert.Equal([ModVersionUrl(oldVersionId), versionsUrl, FileUrl], handler.Requests);
    }

    [Fact]
    public async Task InstallMissingDependencyAsync_WhenPinnedVersionBelongsToOtherProject_FallsBackToLatestCompatible()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var otherBytes = Encoding.UTF8.GetBytes("other-project");
        var newBytes = Encoding.UTF8.GetBytes("sodium-0.7.3");
        const string oldVersionId = "pJRT8Zxt";
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl(oldVersionId),
            JsonSerializer.Serialize(Version(
                "mc1.21.8-0.7.2-fabric",
                "release",
                OldFileName,
                "https://cdn.modrinth.com/data/gvQqBUqZ/versions/pJRT8Zxt/other.jar",
                otherBytes,
                versionId: oldVersionId,
                projectId: "gvQqBUqZ")));
        handler.AddText(versionsUrl, VersionsJson(Version(ReleaseVersionNumber, "release", FileName, FileUrl, newBytes)));
        handler.Add(FileUrl, newBytes);

        var result = await service.InstallMissingDependencyAsync(
            CreateMissingDependencyInstallRequest(game, pinnedVersionId: oldVersionId));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(ReleaseVersionNumber, result.VersionNumber);
        Assert.Equal(FileName, result.FileName);
        Assert.Equal([ModVersionUrl(oldVersionId), versionsUrl, FileUrl], handler.Requests);
    }

    [Fact]
    public async Task InstallMissingDependencyAsync_WhenDependencyFails_ReturnsFailureWithDependencyResult()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-bytes");
        const string oldVersionId = "pJRT8Zxt";
        const string depProjectId = "P7dR8mSH";
        const string oldUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2+mc1.21.8.jar";
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl(oldVersionId),
            JsonSerializer.Serialize(Version(
                "mc1.21.8-0.7.2-fabric",
                "release",
                OldFileName,
                oldUrl,
                oldBytes,
                versionId: oldVersionId,
                dependencies: [Dependency(depProjectId)])));
        handler.AddText(ProjectUrl(depProjectId), ProjectTitleJson("Fabric API"));
        // 依赖没有兼容 Fabric 1.21.8 的版本：根 mod 不安装，保留失败依赖结果。
        handler.AddText(
            Canon(ModrinthService.BuildVersionsUrl(depProjectId, McVersion, GameLoaderKind.Fabric)),
            VersionsJson(Version(
                "0.136.1+1.21.8",
                "release",
                "fabric-api-0.136.1+1.21.8.jar",
                "https://cdn.modrinth.com/data/P7dR8mSH/versions/dep/fabric-api.jar",
                Encoding.UTF8.GetBytes("fabric-api-bytes"),
                projectId: depProjectId,
                loaders: ["forge"])));

        var result = await service.InstallMissingDependencyAsync(
            CreateMissingDependencyInstallRequest(game, pinnedVersionId: oldVersionId));

        Assert.False(result.Succeeded);
        Assert.Contains("必需依赖 Fabric API", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("没有找到与 Fabric · Minecraft 1.21.8 兼容", result.ErrorMessage, StringComparison.Ordinal);
        // 依赖解析阶段失败（尚未尝试安装任何文件），没有依赖结果，根 mod 也不安装。
        Assert.Empty(result.Dependencies);
        var modsDirectory = ModsDirectory(game);
        Assert.False(File.Exists(Path.Combine(modsDirectory, OldFileName)));
        Assert.Empty(Directory.GetFiles(modsDirectory));
        Assert.DoesNotContain(oldUrl, handler.Requests);
    }

    [Fact]
    public async Task InstallMissingDependencyAsync_WhenSameFileExists_SkipsDownload()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-0.7.2");
        const string oldVersionId = "pJRT8Zxt";
        await WriteModAsync(game, OldFileName, oldBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl(oldVersionId),
            JsonSerializer.Serialize(Version(
                "mc1.21.8-0.7.2-fabric",
                "release",
                OldFileName,
                "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2.jar",
                oldBytes,
                versionId: oldVersionId)));

        var result = await service.InstallMissingDependencyAsync(
            CreateMissingDependencyInstallRequest(game, pinnedVersionId: oldVersionId));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.True(result.AlreadyInstalled);
        Assert.Equal(OldFileName, result.FileName);
        Assert.Equal([ModVersionUrl(oldVersionId)], handler.Requests);
        Assert.Equal([OldFileName], Directory.GetFiles(ModsDirectory(game)).Select(Path.GetFileName).ToList());
    }

    [Fact]
    public async Task InstallMissingDependencyAsync_WhenDownloadFails_ReturnsFailureAndLeavesNoFile()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var oldBytes = Encoding.UTF8.GetBytes("old-sodium-bytes");
        const string oldVersionId = "pJRT8Zxt";
        var (service, handler) = CreateServices();
        handler.AddText(
            ModVersionUrl(oldVersionId),
            JsonSerializer.Serialize(Version(
                "mc1.21.8-0.7.2-fabric",
                "release",
                OldFileName,
                "https://cdn.modrinth.com/data/AANobbMI/versions/pJRT8Zxt/sodium-fabric-0.7.2.jar",
                oldBytes,
                versionId: oldVersionId)));
        // 不注册下载地址：桩返回 404。

        var result = await service.InstallMissingDependencyAsync(
            CreateMissingDependencyInstallRequest(game, pinnedVersionId: oldVersionId));

        Assert.False(result.Succeeded);
        Assert.Contains("下载 mod 失败（HTTP 404）", result.ErrorMessage, StringComparison.Ordinal);
        var modsDirectory = ModsDirectory(game);
        Assert.False(File.Exists(Path.Combine(modsDirectory, OldFileName)));
        Assert.Empty(Directory.GetFiles(modsDirectory));
    }

    [Fact]
    public async Task InstallMissingDependencyAsync_WithUnsupportedLoader_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.InstallMissingDependencyAsync(
            CreateMissingDependencyInstallRequest(game, loader: GameLoaderKind.Vanilla));

        Assert.False(result.Succeeded);
        Assert.Contains("仅 Fabric、Quilt、Forge 与 NeoForge 实例支持从 Modrinth 安装 mod。", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("bad id!", null, "Modrinth 项目 ID 无效。")]
    [InlineData(ProjectId, "bad id!", "Modrinth 依赖版本 ID 无效。")]
    public async Task InstallMissingDependencyAsync_WithInvalidProjectOrPinnedVersionId_ReturnsFailure(
        string projectId,
        string? pinnedVersionId,
        string expected)
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, handler) = CreateServices();

        var result = await service.InstallMissingDependencyAsync(
            CreateMissingDependencyInstallRequest(game, projectId: projectId, pinnedVersionId: pinnedVersionId));

        Assert.False(result.Succeeded);
        Assert.Equal(expected, result.ErrorMessage);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task InstallMissingDependencyAsync_WhenHttpFails_ReturnsFailureWithoutDownload()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var versionsUrl = Canon(ModrinthService.BuildVersionsUrl(ProjectId, McVersion, GameLoaderKind.Fabric));
        var (service, handler) = CreateServices();
        handler.AddText(versionsUrl, "server error", System.Net.HttpStatusCode.InternalServerError);

        var result = await service.InstallMissingDependencyAsync(CreateMissingDependencyInstallRequest(game));

        Assert.False(result.Succeeded);
        Assert.Contains("获取 Modrinth 版本列表失败（HTTP 500）", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([versionsUrl], handler.Requests);
        var modsDirectory = ModsDirectory(game);
        Assert.True(!Directory.Exists(modsDirectory) || Directory.GetFiles(modsDirectory).Length == 0);
    }

}
