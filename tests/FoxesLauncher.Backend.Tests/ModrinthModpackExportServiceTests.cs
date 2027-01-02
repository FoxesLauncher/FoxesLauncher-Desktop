using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class ModrinthModpackExportServiceTests
{
    private const string VersionId = "1.21.8-fabric-0.20.1";
    private const string VersionFilesUrl = "https://api.modrinth.com/v2/version_files";

    private static (ModrinthModpackExportService Service, StubHttpMessageHandler Handler) CreateServices()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var service = new ModrinthModpackExportService(factory, NullLogger<ModrinthModpackExportService>.Instance);
        return (service, handler);
    }

    private static string CreateGame(TempDirectory temp, string versionId = VersionId, string? versionJson = null)
    {
        var game = Path.Combine(temp.Path, ".minecraft");
        var instanceDirectory = Path.Combine(game, "versions", versionId);
        Directory.CreateDirectory(instanceDirectory);
        if (versionJson is not null)
            File.WriteAllText(Path.Combine(instanceDirectory, versionId + ".json"), versionJson, new UTF8Encoding(false));
        return game;
    }

    private static string VersionJson(string id, string? inheritsFrom, string? mainClass, params string[] libraryNames)
    {
        var json = new Dictionary<string, object?>
        {
            ["id"] = id,
            ["type"] = "release"
        };
        if (inheritsFrom is not null)
            json["inheritsFrom"] = inheritsFrom;
        if (mainClass is not null)
            json["mainClass"] = mainClass;
        json["libraries"] = libraryNames.Select(name => (object?)new Dictionary<string, object?> { ["name"] = name }).ToArray();
        return JsonSerializer.Serialize(json);
    }

    private static string FabricVersionJson(string id, string loaderVersion = "0.20.1") =>
        VersionJson(
            id,
            "1.21.8",
            "net.fabricmc.loader.impl.launch.knot.KnotClient",
            "net.fabricmc:fabric-loader:" + loaderVersion,
            "net.fabricmc:intermediary:1.21.8");

    private static string ModVersionJson(string hash, string sha512, string url, string fileName, long size, string clientSide = "required", string serverSide = "required") =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["project_id"] = "AANobbMI",
            ["version_number"] = "1.0.0",
            ["version_type"] = "release",
            ["client_side"] = clientSide,
            ["server_side"] = serverSide,
            ["files"] = new object[]
            {
                new Dictionary<string, object?>
                {
                    ["primary"] = true,
                    ["filename"] = fileName,
                    ["url"] = url,
                    ["size"] = size,
                    ["hashes"] = new Dictionary<string, object?> { ["sha1"] = hash, ["sha512"] = sha512 }
                }
            }
        });

    private static string MapJson(params (string Hash, string VersionJson)[] entries) =>
        JsonSerializer.Serialize(entries.ToDictionary(entry => entry.Hash, entry => JsonDocument.Parse(entry.VersionJson).RootElement.Clone()));

    private static string Sha1(byte[] bytes) => Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant();

    private static string Sha512(byte[] bytes) => Convert.ToHexString(SHA512.HashData(bytes)).ToLowerInvariant();

    private static async Task WriteInstanceFileAsync(string game, string versionId, string relativePath, string content)
    {
        var path = Path.Combine(game, "versions", versionId, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var parent = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);
        await File.WriteAllTextAsync(path, content, new UTF8Encoding(false));
    }

    private static ModpackExportRequest CreateRequest(string game, string outputPath, string versionId = VersionId, string name = "Foxes Pack", string version = "1.0.0") => new()
    {
        GameDirectory = game,
        VersionId = versionId,
        OutputPath = outputPath,
        Name = name,
        Version = version
    };

    private static string OutputPath(TempDirectory temp, string fileName = "Foxes Pack 1.0.0.mrpack") =>
        Path.Combine(temp.Path, "packs", fileName);

    private static bool NoPackFiles(TempDirectory temp, string pattern)
    {
        var packs = Path.Combine(temp.Path, "packs");
        return !Directory.Exists(packs) || Directory.GetFiles(packs, pattern, SearchOption.AllDirectories).Length == 0;
    }

    [Fact]
    public async Task ExportAsync_WithFabricInstance_WritesIndexOverridesAndBundledMods()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var irisBytes = Encoding.UTF8.GetBytes("iris-bytes");
        var customBytes = Encoding.UTF8.GetBytes("custom-bytes");
        await WriteInstanceFileAsync(game, VersionId, "mods/iris-fabric-1.9.6+mc1.21.8.jar", "iris-bytes");
        await WriteInstanceFileAsync(game, VersionId, "mods/custom-mod.jar", "custom-bytes");
        await WriteInstanceFileAsync(game, VersionId, "config/foxes.toml", "cfg=1");
        await WriteInstanceFileAsync(game, VersionId, "config/nested/extra.toml", "x=2");
        var irisSha1 = Sha1(irisBytes);
        var irisSha512 = Sha512(irisBytes);
        var customSha1 = Sha1(customBytes);
        const string irisUrl = "https://cdn.modrinth.com/data/AANobbMI/versions/x/iris.jar";
        var (service, handler) = CreateServices();
        handler.AddText(
            VersionFilesUrl,
            MapJson((irisSha1, ModVersionJson(irisSha1, irisSha512, irisUrl, "iris-fabric-1.9.6+mc1.21.8.jar", irisBytes.LongLength, "required", "optional"))));
        var outputPath = OutputPath(temp);

        var result = await service.ExportAsync(CreateRequest(game, outputPath, name: "  Foxes Pack  "));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(outputPath, result.OutputPath);
        Assert.Equal("Foxes Pack", result.Name);
        Assert.Equal("1.0.0", result.Version);
        Assert.Equal("1.21.8", result.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Fabric, result.Loader);
        Assert.Equal("0.20.1", result.LoaderVersion);
        Assert.Equal(1, result.ModrinthFileCount);
        Assert.Equal(1, result.BundledModCount);
        Assert.Equal(2, result.ConfigFileCount);
        Assert.Equal(3, result.OverrideFileCount);
        Assert.True(File.Exists(outputPath));
        Assert.Equal(new FileInfo(outputPath).Length, result.ArchiveBytes);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(outputPath)!, "*.part"));

        Assert.Equal([VersionFilesUrl], handler.Requests);
        var requestBody = Assert.Single(handler.RequestBodies);
        using (var bodyDocument = JsonDocument.Parse(requestBody))
        {
            Assert.Equal("sha1", bodyDocument.RootElement.GetProperty("algorithm").GetString());
            var hashes = bodyDocument.RootElement.GetProperty("hashes").EnumerateArray().Select(item => item.GetString()).ToList();
            Assert.Equal(2, hashes.Count);
            Assert.Contains(irisSha1, hashes);
            Assert.Contains(customSha1, hashes);
            Assert.False(bodyDocument.RootElement.TryGetProperty("loaders", out _));
            Assert.False(bodyDocument.RootElement.TryGetProperty("game_versions", out _));
        }

        using var archive = ZipFile.OpenRead(outputPath);
        var names = archive.Entries.Select(entry => entry.FullName).OrderBy(name => name, StringComparer.Ordinal).ToList();
        Assert.Equal(
            new[]
            {
                "modrinth.index.json",
                "overrides/config/foxes.toml",
                "overrides/config/nested/extra.toml",
                "overrides/mods/custom-mod.jar"
            }.OrderBy(name => name, StringComparer.Ordinal).ToList(),
            names);

        var indexEntry = archive.GetEntry("modrinth.index.json");
        Assert.NotNull(indexEntry);
        string indexText;
        using (var reader = new StreamReader(indexEntry!.Open(), Encoding.UTF8))
            indexText = await reader.ReadToEndAsync();
        using (var indexDocument = JsonDocument.Parse(indexText))
        {
            var root = indexDocument.RootElement;
            Assert.Equal(1, root.GetProperty("formatVersion").GetInt32());
            Assert.Equal("minecraft", root.GetProperty("game").GetString());
            Assert.Equal("1.0.0", root.GetProperty("versionId").GetString());
            Assert.Equal("Foxes Pack", root.GetProperty("name").GetString());
            var dependencies = root.GetProperty("dependencies");
            Assert.Equal("1.21.8", dependencies.GetProperty("minecraft").GetString());
            Assert.Equal("0.20.1", dependencies.GetProperty("fabric-loader").GetString());
            Assert.Equal(2, dependencies.EnumerateObject().Count());
            var file = Assert.Single(root.GetProperty("files").EnumerateArray());
            Assert.Equal("mods/iris-fabric-1.9.6+mc1.21.8.jar", file.GetProperty("path").GetString());
            Assert.Equal(irisSha1, file.GetProperty("hashes").GetProperty("sha1").GetString());
            Assert.Equal(irisSha512, file.GetProperty("hashes").GetProperty("sha512").GetString());
            Assert.Equal([irisUrl], file.GetProperty("downloads").EnumerateArray().Select(item => item.GetString()).ToList());
            Assert.Equal(irisBytes.LongLength, file.GetProperty("fileSize").GetInt64());
            Assert.Equal("required", file.GetProperty("env").GetProperty("client").GetString());
            Assert.Equal("optional", file.GetProperty("env").GetProperty("server").GetString());
        }

        Assert.Equal("custom-bytes", ReadZipEntry(archive, "overrides/mods/custom-mod.jar"));
        Assert.Equal("cfg=1", ReadZipEntry(archive, "overrides/config/foxes.toml"));
        Assert.Equal("x=2", ReadZipEntry(archive, "overrides/config/nested/extra.toml"));
    }

    [Fact]
    public async Task ExportAsync_WithMultipleIdentifiedMods_SortsIndexAndHasNoOverrides()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var aBytes = Encoding.UTF8.GetBytes("a-mod");
        var bBytes = Encoding.UTF8.GetBytes("b-mod");
        await WriteInstanceFileAsync(game, VersionId, "mods/b-mod.jar", "b-mod");
        await WriteInstanceFileAsync(game, VersionId, "mods/a-mod.jar", "a-mod");
        var aSha1 = Sha1(aBytes);
        var bSha1 = Sha1(bBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            VersionFilesUrl,
            MapJson(
                (aSha1, ModVersionJson(aSha1, Sha512(aBytes), "https://cdn.modrinth.com/data/A/versions/a/a-mod.jar", "a-mod.jar", aBytes.LongLength)),
                (bSha1, ModVersionJson(bSha1, Sha512(bBytes), "https://cdn.modrinth.com/data/B/versions/b/b-mod.jar", "b-mod.jar", bBytes.LongLength))));

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "two.mrpack")));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(2, result.ModrinthFileCount);
        Assert.Equal(0, result.BundledModCount);
        Assert.Equal(0, result.ConfigFileCount);
        Assert.Equal(0, result.OverrideFileCount);
        using var archive = ZipFile.OpenRead(result.OutputPath);
        Assert.Equal(["modrinth.index.json"], archive.Entries.Select(entry => entry.FullName).ToList());
        string indexText;
        using (var reader = new StreamReader(archive.GetEntry("modrinth.index.json")!.Open(), Encoding.UTF8))
            indexText = await reader.ReadToEndAsync();
        using var indexDocument = JsonDocument.Parse(indexText);
        var paths = indexDocument.RootElement.GetProperty("files").EnumerateArray().Select(file => file.GetProperty("path").GetString()).ToList();
        Assert.Equal(["mods/a-mod.jar", "mods/b-mod.jar"], paths);
    }

    [Theory]
    [InlineData("Quilt", "org.quiltmc.loader.impl.launch.knot.KnotClient", "org.quiltmc:quilt-loader:0.30.2", GameLoaderKind.Quilt, "quilt-loader", "0.30.2")]
    [InlineData("Forge", "cpw.mods.bootstraplauncher.BootstrapLauncher", "net.minecraftforge:forge:1.21.8-58.1.26:universal", GameLoaderKind.Forge, "forge", "58.1.26")]
    [InlineData("NeoForge", "cpw.mods.bootstraplauncher.BootstrapLauncher", "net.neoforged:neoforge:21.8.57:universal", GameLoaderKind.NeoForge, "neoforge", "21.8.57")]
    public async Task ExportAsync_WithQuiltForgeAndNeoForgeInstances_UsesDeclaredLoaderDependency(
        string loaderName,
        string mainClass,
        string libraryName,
        GameLoaderKind expectedLoader,
        string expectedKey,
        string expectedVersion)
    {
        using var temp = new TempDirectory();
        const string versionId = "custom-instance";
        var game = CreateGame(temp, versionId, VersionJson(versionId, "1.21.8", mainClass, libraryName));
        var (service, handler) = CreateServices();

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, loaderName + ".mrpack"), versionId: versionId));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(expectedLoader, result.Loader);
        Assert.Equal(expectedVersion, result.LoaderVersion);
        Assert.Empty(handler.Requests);
        Assert.Equal(0, result.ModrinthFileCount);
        using var archive = ZipFile.OpenRead(result.OutputPath);
        string indexText;
        using (var reader = new StreamReader(archive.GetEntry("modrinth.index.json")!.Open(), Encoding.UTF8))
            indexText = await reader.ReadToEndAsync();
        using var indexDocument = JsonDocument.Parse(indexText);
        var dependencies = indexDocument.RootElement.GetProperty("dependencies");
        Assert.Equal("1.21.8", dependencies.GetProperty("minecraft").GetString());
        Assert.Equal(expectedVersion, dependencies.GetProperty(expectedKey).GetString());
        Assert.Equal(2, dependencies.EnumerateObject().Count());
    }

    [Fact]
    public async Task ExportAsync_WithNoModsOrConfig_ExportsEmptyPack()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var (service, handler) = CreateServices();

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "empty.mrpack")));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(0, result.ModrinthFileCount);
        Assert.Equal(0, result.BundledModCount);
        Assert.Equal(0, result.ConfigFileCount);
        Assert.Empty(handler.Requests);
        using var archive = ZipFile.OpenRead(result.OutputPath);
        Assert.Equal(["modrinth.index.json"], archive.Entries.Select(entry => entry.FullName).ToList());
        string indexText;
        using (var reader = new StreamReader(archive.GetEntry("modrinth.index.json")!.Open(), Encoding.UTF8))
            indexText = await reader.ReadToEndAsync();
        using var indexDocument = JsonDocument.Parse(indexText);
        Assert.Empty(indexDocument.RootElement.GetProperty("files").EnumerateArray());
    }

    [Fact]
    public async Task ExportAsync_IgnoresDisabledJarsAndNonJarFiles()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var aBytes = Encoding.UTF8.GetBytes("enabled-mod");
        var disabledBytes = Encoding.UTF8.GetBytes("disabled-mod");
        await WriteInstanceFileAsync(game, VersionId, "mods/a.jar", "enabled-mod");
        await WriteInstanceFileAsync(game, VersionId, "mods/b.jar.disabled", "disabled-mod");
        await WriteInstanceFileAsync(game, VersionId, "mods/readme.txt", "not a mod");
        var aSha1 = Sha1(aBytes);
        var disabledSha1 = Sha1(disabledBytes);
        var (service, handler) = CreateServices();
        handler.AddText(
            VersionFilesUrl,
            MapJson(
                (aSha1, ModVersionJson(aSha1, Sha512(aBytes), "https://cdn.modrinth.com/data/A/versions/a/a.jar", "a.jar", aBytes.LongLength)),
                (disabledSha1, ModVersionJson(disabledSha1, Sha512(disabledBytes), "https://cdn.modrinth.com/data/B/versions/b/b.jar", "b.jar", disabledBytes.LongLength))));

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "disabled.mrpack")));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(1, result.ModrinthFileCount);
        Assert.Equal(0, result.BundledModCount);
        var body = Assert.Single(handler.RequestBodies);
        Assert.Contains(aSha1, body, StringComparison.Ordinal);
        Assert.DoesNotContain(disabledSha1, body, StringComparison.Ordinal);
        using var archive = ZipFile.OpenRead(result.OutputPath);
        Assert.Equal(["modrinth.index.json"], archive.Entries.Select(entry => entry.FullName).ToList());
    }

    [Fact]
    public async Task ExportAsync_SplitsModHashesIntoBatchesOf64()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var entries = new List<(string Hash, string VersionJson)>();
        for (var i = 0; i < 65; i++)
        {
            var bytes = Encoding.UTF8.GetBytes("mod-" + i);
            var fileName = $"mod-{i:D2}.jar";
            await WriteInstanceFileAsync(game, VersionId, "mods/" + fileName, "mod-" + i);
            var sha1 = Sha1(bytes);
            entries.Add((sha1, ModVersionJson(sha1, Sha512(bytes), $"https://cdn.modrinth.com/data/P{i:D4}/versions/v{i}/mod.jar", fileName, bytes.LongLength)));
        }

        var (service, handler) = CreateServices();
        handler.AddText(VersionFilesUrl, MapJson(entries.ToArray()));

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "batch.mrpack")));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(65, result.ModrinthFileCount);
        Assert.Equal(0, result.BundledModCount);
        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Equal([VersionFilesUrl, VersionFilesUrl], handler.Requests);
        using (var first = JsonDocument.Parse(handler.RequestBodies[0]))
            Assert.Equal(64, first.RootElement.GetProperty("hashes").GetArrayLength());
        using (var second = JsonDocument.Parse(handler.RequestBodies[1]))
            Assert.Equal(1, second.RootElement.GetProperty("hashes").GetArrayLength());
    }

    [Fact]
    public async Task ExportAsync_WhenModsDirectoryMissing_ExportsPackWithoutRequests()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var (service, handler) = CreateServices();

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "nomods.mrpack")));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(0, result.ModrinthFileCount);
        Assert.Empty(handler.Requests);
        Assert.True(File.Exists(result.OutputPath));
    }

    [Fact]
    public async Task ExportAsync_WhenOutputDirectoryMissing_CreatesItAndWritesPack()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var outputPath = Path.Combine(temp.Path, "nested", "packs", "out.mrpack");
        var (service, _) = CreateServices();

        var result = await service.ExportAsync(CreateRequest(game, outputPath));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.True(File.Exists(outputPath));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(outputPath)!, "*.part"));
    }

    [Theory]
    [InlineData("relative/out.mrpack", "输出路径必须是绝对路径的 .mrpack 文件。")]
    [InlineData("ABSOLUTE:out.zip", "输出文件必须以 .mrpack 结尾。")]
    public async Task ExportAsync_WithInvalidOutputPath_ReturnsFailure(string rawPath, string expectedError)
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var outputPath = rawPath.StartsWith("ABSOLUTE:", StringComparison.Ordinal)
            ? Path.Combine(temp.Path, rawPath["ABSOLUTE:".Length..])
            : rawPath;
        var (service, handler) = CreateServices();

        var result = await service.ExportAsync(CreateRequest(game, outputPath));

        Assert.False(result.Succeeded);
        Assert.Equal(expectedError, result.ErrorMessage);
        Assert.Empty(handler.Requests);
        Assert.Empty(Directory.GetFiles(temp.Path, "*.mrpack", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ExportAsync_WhenOutputExists_ReturnsFailureWithoutOverwriting()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var outputPath = OutputPath(temp, "exists.mrpack");
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        await File.WriteAllTextAsync(outputPath, "keep-me");
        var (service, handler) = CreateServices();

        var result = await service.ExportAsync(CreateRequest(game, outputPath));

        Assert.False(result.Succeeded);
        Assert.Contains("输出文件已存在", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal("keep-me", await File.ReadAllTextAsync(outputPath));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("   ", "1.0.0", "请填写整合包名称。")]
    [InlineData("Pack", "12345678901234567890123456789012345678901", "整合包版本过长")]
    public async Task ExportAsync_WithInvalidNameOrVersion_ReturnsFailure(string name, string version, string expectedError)
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var (service, handler) = CreateServices();

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "badname.mrpack"), name: name, version: version));

        Assert.False(result.Succeeded);
        Assert.Contains(expectedError, result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ExportAsync_WithTooLongName_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var (service, handler) = CreateServices();

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "longname.mrpack"), name: new string('a', 101)));

        Assert.False(result.Succeeded);
        Assert.Contains("整合包名称过长", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ExportAsync_WithMissingOrUnsafeInstance_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(game, "versions"));
        var (service, handler) = CreateServices();

        var missing = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "missing.mrpack")));
        var relativeGame = await service.ExportAsync(CreateRequest("relative/game", OutputPath(temp, "relative.mrpack")));
        var unsafeId = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "unsafe.mrpack"), versionId: "../bad"));

        Assert.False(missing.Succeeded);
        Assert.Contains("未找到该版本的目录", missing.ErrorMessage, StringComparison.Ordinal);
        Assert.False(relativeGame.Succeeded);
        Assert.Contains("游戏目录必须是绝对路径", relativeGame.ErrorMessage, StringComparison.Ordinal);
        Assert.False(unsafeId.Succeeded);
        Assert.Contains("版本 ID 无效", unsafeId.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ExportAsync_WhenVersionJsonMissingOrCorrupt_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp);
        var (service, _) = CreateServices();

        var missing = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "nojson.mrpack")));

        Assert.False(missing.Succeeded);
        Assert.Contains("未找到版本 JSON", missing.ErrorMessage, StringComparison.Ordinal);

        await File.WriteAllTextAsync(Path.Combine(game, "versions", VersionId, VersionId + ".json"), "not-json");
        var corrupt = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "corruptjson.mrpack")));

        Assert.False(corrupt.Succeeded);
        Assert.Contains("版本 JSON 无法解析", corrupt.ErrorMessage, StringComparison.Ordinal);
        Assert.True(NoPackFiles(temp, "*.mrpack"));
    }

    [Fact]
    public async Task ExportAsync_WithMissingInheritsFromOrUnsupportedLoader_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: VersionJson(VersionId, null, null));
        var (service, handler) = CreateServices();

        var missingInherits = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "noinherit.mrpack")));
        Assert.False(missingInherits.Succeeded);
        Assert.Contains("缺少有效的 inheritsFrom", missingInherits.ErrorMessage, StringComparison.Ordinal);

        const string optifineId = "custom-instance";
        var optifineGame = CreateGame(temp, optifineId, VersionJson(optifineId, "1.21.8", "optifine.OptiFineTweaker"));
        var unsupported = await service.ExportAsync(CreateRequest(optifineGame, OutputPath(temp, "optifine.mrpack"), versionId: optifineId));

        Assert.False(unsupported.Succeeded);
        Assert.Contains("只支持导出 Fabric / Quilt / Forge / NeoForge 实例", unsupported.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ExportAsync_WhenLoaderVersionMissing_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: VersionJson(
            VersionId,
            "1.21.8",
            "net.fabricmc.loader.impl.launch.knot.KnotClient",
            "net.fabricmc:intermediary:1.21.8"));
        var (service, handler) = CreateServices();

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "noloaderver.mrpack")));

        Assert.False(result.Succeeded);
        Assert.Contains("无法从版本 JSON 确定 Fabric 版本", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
        Assert.Empty(Directory.GetFiles(temp.Path, "*.mrpack", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ExportAsync_WhenModIdentificationHttpFails_ReturnsFailureAndWritesNothing()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        await WriteInstanceFileAsync(game, VersionId, "mods/mod.jar", "mod-bytes");
        var (service, handler) = CreateServices();
        handler.AddText(VersionFilesUrl, "server error", System.Net.HttpStatusCode.InternalServerError);

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "httpfail.mrpack")));

        Assert.False(result.Succeeded);
        Assert.Contains("查询 Modrinth mod 信息失败（HTTP 500）", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(NoPackFiles(temp, "*.part"));
        Assert.True(NoPackFiles(temp, "*.mrpack"));
        Assert.Equal([VersionFilesUrl], handler.Requests);
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("[]")]
    public async Task ExportAsync_WhenModIdentificationMalformedJson_ReturnsFailure(string payload)
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        await WriteInstanceFileAsync(game, VersionId, "mods/mod.jar", "mod-bytes");
        var (service, handler) = CreateServices();
        handler.AddText(VersionFilesUrl, payload);

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "badjson.mrpack")));

        Assert.False(result.Succeeded);
        Assert.Equal("Modrinth 返回了无法解析的 mod 文件信息。", result.ErrorMessage);
        Assert.Equal([VersionFilesUrl], handler.Requests);
    }

    [Fact]
    public async Task ExportAsync_WhenConfigFileExceedsOverrideLimit_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var configDirectory = Path.Combine(game, "versions", VersionId, "config");
        Directory.CreateDirectory(configDirectory);
        await using (var stream = new FileStream(Path.Combine(configDirectory, "big.bin"), FileMode.Create, FileAccess.Write, FileShare.None))
            stream.SetLength(256L * 1024 * 1024 + 1);
        var (service, handler) = CreateServices();

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "bigconfig.mrpack")));

        Assert.False(result.Succeeded);
        Assert.Contains("覆盖文件过大（单个文件上限 256 MB）", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
        Assert.Empty(Directory.GetFiles(temp.Path, "*.mrpack", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ExportAsync_WhenUnknownModJarIsBundled_PreservesBytesUnderOverrides()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, versionJson: FabricVersionJson(VersionId));
        var bytes = new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x00, 0xFF, 0x10 };
        var modsDirectory = Path.Combine(game, "versions", VersionId, "mods");
        Directory.CreateDirectory(modsDirectory);
        await File.WriteAllBytesAsync(Path.Combine(modsDirectory, "local-mod.jar"), bytes);
        var (service, handler) = CreateServices();
        handler.AddText(VersionFilesUrl, "{}");

        var result = await service.ExportAsync(CreateRequest(game, OutputPath(temp, "bundled.mrpack")));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(0, result.ModrinthFileCount);
        Assert.Equal(1, result.BundledModCount);
        Assert.Equal(1, result.OverrideFileCount);
        using var archive = ZipFile.OpenRead(result.OutputPath);
        var entry = archive.GetEntry("overrides/mods/local-mod.jar");
        Assert.NotNull(entry);
        await using var entryStream = entry!.Open();
        using var buffer = new MemoryStream();
        await entryStream.CopyToAsync(buffer);
        Assert.Equal(bytes, buffer.ToArray());
    }

    private static string ReadZipEntry(ZipArchive archive, string name)
    {
        var entry = archive.GetEntry(name);
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
