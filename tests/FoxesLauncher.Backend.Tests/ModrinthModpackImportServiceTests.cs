using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class ModrinthModpackImportServiceTests
{
    private const string MinecraftVersion = "1.21.8";
    private const string FabricVersion = "0.20.1";
    private const string DefaultVersionId = "Test Pack 1.0.0";

    private static (ModrinthModpackImportService Service, StubHttpMessageHandler Handler, FakeModpackGameInstallService Install, FakeModpackLoaderInstallService Loader) CreateServices()
    {
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var install = new FakeModpackGameInstallService();
        var loader = new FakeModpackLoaderInstallService();
        var service = new ModrinthModpackImportService(install, loader, factory, NullLogger<ModrinthModpackImportService>.Instance);
        return (service, handler, install, loader);
    }

    private static string PackUrl(string path)
    {
        // 测试桩以 request.RequestUri.ToString() 匹配；Uri 会规范化 %27 等转义，统一用同一规范形式。
        var raw = "https://cdn.example.test/" + string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
        return new Uri(raw).ToString();
    }

    private static string GameDir(TempDirectory temp) => Path.Combine(temp.Path, "game");

    private static string InstanceDir(TempDirectory temp, string versionId = DefaultVersionId) =>
        Path.Combine(GameDir(temp), "versions", versionId);

    private static ModpackImportRequest Request(
        TempDirectory temp,
        string packPath,
        string? instanceName = null,
        DownloadSource source = DownloadSource.Bmclapi,
        string? javaPath = null) => new()
    {
        GameDirectory = GameDir(temp),
        ModpackFilePath = packPath,
        InstanceName = instanceName,
        DownloadSource = source,
        JavaExecutablePath = javaPath
    };

    private static Dictionary<string, object?> Index(
        object[] files,
        string minecraftVersion = MinecraftVersion,
        string? fabric = FabricVersion,
        string? quilt = null,
        string? forge = null,
        string? neoforge = null,
        string name = "Test Pack",
        string versionId = "1.0.0",
        int formatVersion = 1,
        string game = "minecraft",
        bool includeDependencies = true,
        bool includeMinecraft = true)
    {
        var index = new Dictionary<string, object?>
        {
            ["formatVersion"] = formatVersion,
            ["game"] = game,
            ["versionId"] = versionId,
            ["name"] = name,
            ["files"] = files
        };
        if (includeDependencies)
        {
            var dependencies = new Dictionary<string, object?>();
            if (includeMinecraft)
                dependencies["minecraft"] = minecraftVersion;
            if (fabric is not null)
                dependencies["fabric-loader"] = fabric;
            if (quilt is not null)
                dependencies["quilt-loader"] = quilt;
            if (forge is not null)
                dependencies["forge"] = forge;
            if (neoforge is not null)
                dependencies["neoforge"] = neoforge;
            index["dependencies"] = dependencies;
        }

        return index;
    }

    private static Dictionary<string, object?> FileEntry(
        string path,
        byte[] bytes,
        string? sha1Override = null,
        string? sha512Override = null,
        long? sizeOverride = null,
        string envClient = "required",
        string[]? downloads = null,
        bool includeHashes = true,
        bool includeSize = true,
        bool includeDownloads = true,
        bool includeEnv = true,
        bool includeSha512 = false)
    {
        var entry = new Dictionary<string, object?> { ["path"] = path };
        if (includeHashes)
        {
            var hashes = new Dictionary<string, object?> { ["sha1"] = sha1Override ?? InstallFixture.Sha1(bytes) };
            if (includeSha512)
                hashes["sha512"] = sha512Override ?? Sha512(bytes);
            entry["hashes"] = hashes;
        }

        if (includeSize)
            entry["fileSize"] = sizeOverride ?? bytes.LongLength;
        if (includeDownloads)
            entry["downloads"] = downloads ?? new[] { PackUrl(path) };
        if (includeEnv)
            entry["env"] = new Dictionary<string, object?> { ["client"] = envClient, ["server"] = "required" };
        return entry;
    }

    private static string Sha512(byte[] bytes) =>
        Convert.ToHexString(SHA512.HashData(bytes)).ToLowerInvariant();

    private static string CreatePack(
        TempDirectory temp,
        object index,
        Dictionary<string, byte[]>? overrides = null,
        Dictionary<string, byte[]>? clientOverrides = null,
        string fileName = "test.mrpack")
    {
        var path = Path.Combine(temp.Path, fileName);
        using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            WriteEntry(archive, "modrinth.index.json", Encoding.UTF8.GetBytes(JsonSerializer.Serialize(index)));
            foreach (var pair in overrides ?? new Dictionary<string, byte[]>())
                WriteEntry(archive, "overrides/" + pair.Key, pair.Value);
            foreach (var pair in clientOverrides ?? new Dictionary<string, byte[]>())
                WriteEntry(archive, "client-overrides/" + pair.Key, pair.Value);
        }

        return path;
    }

    private static string CreateZip(
        TempDirectory temp,
        Dictionary<string, byte[]> entries,
        string fileName = "raw.mrpack")
    {
        var path = Path.Combine(temp.Path, fileName);
        using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            foreach (var pair in entries)
                WriteEntry(archive, pair.Key, pair.Value);
        }

        return path;
    }

    private static void WriteEntry(ZipArchive archive, string name, byte[] bytes)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(bytes, 0, bytes.Length);
    }

    private static async Task AssertNoTemporaryFilesAsync(string directory)
    {
        if (!Directory.Exists(directory))
            return;
        var parts = Directory.GetFiles(directory, "*.part", SearchOption.AllDirectories);
        Assert.Empty(parts);
    }

    [Fact]
    public async Task ImportAsync_FabricPack_InstallsMinecraftLoaderFilesAndOverrides()
    {
        using var temp = new TempDirectory();
        var modA = Encoding.UTF8.GetBytes("mod-a-bytes");
        var modB = Encoding.UTF8.GetBytes("mod-b-bytes");
        var optional = Encoding.UTF8.GetBytes("optional-mod");
        var resourcePack = Encoding.UTF8.GetBytes("resource-pack");
        const string resourcePackPath = "resourcepacks/AL's Creepers Revamped.zip";
        var pack = CreatePack(
            temp,
            Index(
            [
                FileEntry("mods/a.jar", modA, includeSha512: true),
                FileEntry("mods/b.jar", modB),
                FileEntry("mods/optional.jar", optional, envClient: "optional"),
                FileEntry(resourcePackPath, resourcePack),
                FileEntry("mods/server-only.jar", Encoding.UTF8.GetBytes("server"), envClient: "unsupported", includeHashes: false, includeDownloads: false)
            ]),
            overrides: new Dictionary<string, byte[]>
            {
                ["config/a.txt"] = Encoding.UTF8.GetBytes("base"),
                ["config/shared.txt"] = Encoding.UTF8.GetBytes("from-overrides")
            },
            clientOverrides: new Dictionary<string, byte[]>
            {
                ["config/shared.txt"] = Encoding.UTF8.GetBytes("from-client")
            });
        var (service, handler, install, loader) = CreateServices();
        handler.Add(PackUrl("mods/a.jar"), modA);
        handler.Add(PackUrl("mods/b.jar"), modB);
        handler.Add(PackUrl("mods/optional.jar"), optional);
        handler.Add(PackUrl(resourcePackPath), resourcePack);

        var result = await service.ImportAsync(Request(temp, pack, source: DownloadSource.Bmclapi, javaPath: "  C:\\jdk\\bin\\java.exe  "));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(DefaultVersionId, result.VersionId);
        Assert.Equal("Test Pack", result.ModpackName);
        Assert.Equal("1.0.0", result.ModpackVersion);
        Assert.Equal(MinecraftVersion, result.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Fabric, result.Loader);
        Assert.Equal(FabricVersion, result.LoaderVersion);
        Assert.Equal(4, result.PlannedFileCount);
        Assert.Equal(4, result.DownloadedFiles);
        Assert.Equal(0, result.SkippedFiles);
        Assert.Equal(1, result.UnsupportedFiles);
        Assert.Equal(3, result.OverrideFiles);
        Assert.Equal(modA.LongLength + modB.LongLength + optional.LongLength + resourcePack.LongLength, result.DownloadedBytes);

        var installRequest = Assert.Single(install.Requests);
        Assert.Equal(GameDir(temp), installRequest.GameDirectory);
        Assert.Equal(MinecraftVersion, installRequest.VersionId);
        Assert.Equal(DownloadSource.Bmclapi, installRequest.DownloadSource);

        var loaderRequest = Assert.Single(loader.Requests);
        Assert.Equal(GameDir(temp), loaderRequest.GameDirectory);
        Assert.Equal(MinecraftVersion, loaderRequest.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Fabric, loaderRequest.Loader);
        Assert.Equal(FabricVersion, loaderRequest.LoaderVersion);
        Assert.Equal(DefaultVersionId, loaderRequest.VersionId);
        Assert.Equal(DownloadSource.Bmclapi, loaderRequest.DownloadSource);
        Assert.Equal("C:\\jdk\\bin\\java.exe", loaderRequest.JavaExecutablePath);

        var instanceDir = InstanceDir(temp);
        Assert.Equal(modA, await File.ReadAllBytesAsync(Path.Combine(instanceDir, "mods", "a.jar")));
        Assert.Equal(modB, await File.ReadAllBytesAsync(Path.Combine(instanceDir, "mods", "b.jar")));
        Assert.Equal(optional, await File.ReadAllBytesAsync(Path.Combine(instanceDir, "mods", "optional.jar")));
        Assert.Equal(resourcePack, await File.ReadAllBytesAsync(Path.Combine(instanceDir, "resourcepacks", "AL's Creepers Revamped.zip")));
        Assert.False(File.Exists(Path.Combine(instanceDir, "mods", "server-only.jar")));
        Assert.Equal("base", await File.ReadAllTextAsync(Path.Combine(instanceDir, "config", "a.txt")));
        Assert.Equal("from-client", await File.ReadAllTextAsync(Path.Combine(instanceDir, "config", "shared.txt")));
        Assert.Equal(4, handler.Requests.Count);
        Assert.DoesNotContain(handler.Requests, url => url.Contains("server-only", StringComparison.Ordinal));
        await AssertNoTemporaryFilesAsync(instanceDir);
    }

    [Fact]
    public async Task ImportAsync_SkipsExistingValidFilesAndReplacesDifferentOnes()
    {
        using var temp = new TempDirectory();
        var modA = Encoding.UTF8.GetBytes("mod-a-bytes");
        var modB = Encoding.UTF8.GetBytes("mod-b-bytes");
        var pack = CreatePack(temp, Index([FileEntry("mods/a.jar", modA), FileEntry("mods/b.jar", modB)]));
        var instanceDir = InstanceDir(temp);
        Directory.CreateDirectory(Path.Combine(instanceDir, "mods"));
        await File.WriteAllBytesAsync(Path.Combine(instanceDir, "mods", "a.jar"), modA);
        await File.WriteAllBytesAsync(Path.Combine(instanceDir, "mods", "b.jar"), Encoding.UTF8.GetBytes("old-b"));
        var (service, handler, _, _) = CreateServices();
        handler.Add(PackUrl("mods/a.jar"), modA);
        handler.Add(PackUrl("mods/b.jar"), modB);

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(2, result.PlannedFileCount);
        Assert.Equal(1, result.DownloadedFiles);
        Assert.Equal(1, result.SkippedFiles);
        Assert.Equal(modB.LongLength, result.DownloadedBytes);
        Assert.Equal([PackUrl("mods/b.jar")], handler.Requests);
        Assert.Equal(modA, await File.ReadAllBytesAsync(Path.Combine(instanceDir, "mods", "a.jar")));
        Assert.Equal(modB, await File.ReadAllBytesAsync(Path.Combine(instanceDir, "mods", "b.jar")));
        await AssertNoTemporaryFilesAsync(instanceDir);
    }

    [Fact]
    public async Task ImportAsync_Reimport_SkipsAllValidFilesButReappliesOverrides()
    {
        using var temp = new TempDirectory();
        var modA = Encoding.UTF8.GetBytes("mod-a-bytes");
        var pack = CreatePack(
            temp,
            Index([FileEntry("mods/a.jar", modA)]),
            overrides: new Dictionary<string, byte[]> { ["config/a.txt"] = Encoding.UTF8.GetBytes("base") });
        var (service, handler, install, loader) = CreateServices();
        handler.Add(PackUrl("mods/a.jar"), modA);

        var first = await service.ImportAsync(Request(temp, pack));
        var second = await service.ImportAsync(Request(temp, pack));

        Assert.True(first.Succeeded, first.ErrorMessage);
        Assert.True(second.Succeeded, second.ErrorMessage);
        Assert.Equal(1, first.DownloadedFiles);
        Assert.Equal(0, second.DownloadedFiles);
        Assert.Equal(1, second.SkippedFiles);
        Assert.Equal(0, second.DownloadedBytes);
        Assert.Equal(1, second.OverrideFiles);
        Assert.Equal([PackUrl("mods/a.jar")], handler.Requests);
        Assert.Equal(2, install.Requests.Count);
        Assert.Equal(2, loader.Requests.Count);
        Assert.Equal("base", await File.ReadAllTextAsync(Path.Combine(InstanceDir(temp), "config", "a.txt")));
    }

    [Fact]
    public async Task ImportAsync_WhenIndexMissing_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var pack = CreateZip(temp, new Dictionary<string, byte[]> { ["readme.txt"] = Encoding.UTF8.GetBytes("no index") });
        var (service, _, install, loader) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("modrinth.index.json", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
        Assert.Empty(loader.Requests);
    }

    [Fact]
    public async Task ImportAsync_WhenIndexIsInvalidJson_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var pack = CreateZip(temp, new Dictionary<string, byte[]> { ["modrinth.index.json"] = Encoding.UTF8.GetBytes("not-json") });
        var (service, _, install, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("不是有效的 JSON", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
    }

    [Fact]
    public async Task ImportAsync_WhenFileIsNotZip_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var pack = Path.Combine(temp.Path, "broken.mrpack");
        await File.WriteAllTextAsync(pack, "not a zip");
        var (service, _, install, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("不是有效的 .mrpack", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
    }

    [Fact]
    public async Task ImportAsync_UnsupportedFormatVersion_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(temp, Index([], formatVersion: 2));
        var (service, _, install, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("formatVersion 1", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
    }

    [Fact]
    public async Task ImportAsync_WrongGame_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(temp, Index([], game: "terraria"));
        var (service, _, install, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("Minecraft", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
    }

    [Fact]
    public async Task ImportAsync_WithoutLoader_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(temp, Index([], fabric: null));
        var (service, _, install, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("未声明受支持的加载器", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
    }

    [Fact]
    public async Task ImportAsync_WithMultipleLoaders_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(temp, Index([], fabric: FabricVersion, quilt: "0.30.2"));
        var (service, _, install, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("多个加载器", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
    }

    [Fact]
    public async Task ImportAsync_WithoutMinecraftDependency_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(temp, Index([], includeMinecraft: false));
        var (service, _, install, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("Minecraft 版本", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
    }

    [Theory]
    [InlineData("../evil.jar")]
    [InlineData("mods/../evil.jar")]
    [InlineData("/mods/evil.jar")]
    [InlineData("mods\\evil.jar")]
    [InlineData("mods/CON.jar")]
    [InlineData("mods/NUL.txt")]
    [InlineData("mods/evil.jar.")]
    [InlineData("mods/ evil.jar")]
    [InlineData("mods/evil.jar ")]
    [InlineData("mods/a:b.jar")]
    [InlineData("mods//evil.jar")]
    [InlineData("")]
    public async Task ImportAsync_WithUnsafeFilePath_ReturnsFailureWithoutInstalling(string path)
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(temp, Index([FileEntry(path, Encoding.UTF8.GetBytes("x"))]));
        var (service, handler, install, loader) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("不安全的文件路径", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
        Assert.Empty(loader.Requests);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("versions/1.21.8/1.21.8.json", false)]
    [InlineData("versions/evil.txt", false)]
    [InlineData("Test Pack 1.0.0.json", true)]
    [InlineData("versions/evil.txt", true)]
    public async Task ImportAsync_WithReservedInstancePath_ReturnsFailureWithoutInstalling(string path, bool asOverride)
    {
        using var temp = new TempDirectory();
        var bytes = Encoding.UTF8.GetBytes("x");
        var pack = asOverride
            ? CreatePack(temp, Index([FileEntry("mods/a.jar", bytes)]), overrides: new Dictionary<string, byte[]> { [path] = bytes })
            : CreatePack(temp, Index([FileEntry(path, bytes)]));
        var (service, handler, install, loader) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("受保护的实例内容", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
        Assert.Empty(loader.Requests);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ImportAsync_WithDuplicateFilePaths_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var bytes = Encoding.UTF8.GetBytes("x");
        var pack = CreatePack(temp, Index([FileEntry("mods/A.jar", bytes), FileEntry("mods/a.jar", bytes)]));
        var (service, _, install, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("重复的文件路径", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
    }

    [Fact]
    public async Task ImportAsync_WithInvalidClientEnvironment_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(temp, Index([FileEntry("mods/a.jar", Encoding.UTF8.GetBytes("x"), envClient: "client")]));
        var (service, _, install, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("env.client 无效", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
    }

    [Fact]
    public async Task ImportAsync_WithoutHttpsDownloadUrl_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(
            temp,
            Index([FileEntry("mods/a.jar", Encoding.UTF8.GetBytes("x"), downloads: ["http://cdn.example.test/mods/a.jar", "ftp://cdn.example.test/a.jar"])]));
        var (service, _, install, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("HTTPS 下载地址", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
    }

    [Fact]
    public async Task ImportAsync_WithUnsafeOverridePath_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(
            temp,
            Index([FileEntry("mods/a.jar", Encoding.UTF8.GetBytes("x"))]),
            overrides: new Dictionary<string, byte[]> { ["../evil.txt"] = Encoding.UTF8.GetBytes("x") });
        var (service, _, install, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("overrides 包含不安全的路径", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
    }

    [Fact]
    public async Task ImportAsync_WhenMinecraftInstallFails_ReturnsFailureWithoutLoaderOrDownloads()
    {
        using var temp = new TempDirectory();
        var bytes = Encoding.UTF8.GetBytes("mod");
        var pack = CreatePack(temp, Index([FileEntry("mods/a.jar", bytes)]));
        var (service, handler, install, loader) = CreateServices();
        handler.Add(PackUrl("mods/a.jar"), bytes);
        install.Handler = request => InstallResult.Failure("磁盘已满。", request.VersionId);

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("安装 Minecraft 1.21.8 失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("磁盘已满", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Single(install.Requests);
        Assert.Empty(loader.Requests);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ImportAsync_WhenLoaderInstallFails_ReturnsFailureWithoutDownloads()
    {
        using var temp = new TempDirectory();
        var bytes = Encoding.UTF8.GetBytes("mod");
        var pack = CreatePack(temp, Index([FileEntry("mods/a.jar", bytes)]));
        var (service, handler, install, loader) = CreateServices();
        handler.Add(PackUrl("mods/a.jar"), bytes);
        loader.Handler = request => InstallResult.Failure("Fabric 元数据不可达。", request.ResolveVersionId());

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("安装 Fabric 0.20.1 失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("Fabric 元数据不可达", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Single(install.Requests);
        Assert.Single(loader.Requests);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ImportAsync_WhenFirstUrlFails_TriesNextUrl()
    {
        using var temp = new TempDirectory();
        var bytes = Encoding.UTF8.GetBytes("mod-bytes");
        var badUrl = "https://cdn.example.test/bad/a.jar";
        var goodUrl = "https://cdn.example.test/good/a.jar";
        var pack = CreatePack(
            temp,
            Index([FileEntry("mods/a.jar", bytes, downloads: [badUrl, goodUrl])]));
        var (service, handler, _, _) = CreateServices();
        handler.AddText(badUrl, "not found", System.Net.HttpStatusCode.NotFound);
        handler.Add(goodUrl, bytes);

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(1, result.DownloadedFiles);
        Assert.Equal([badUrl, goodUrl], handler.Requests);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(InstanceDir(temp), "mods", "a.jar")));
    }

    [Fact]
    public async Task ImportAsync_WhenAllUrlsFail_ReturnsFailureWithPartialCountsAndNoTempFiles()
    {
        using var temp = new TempDirectory();
        var bytes = Encoding.UTF8.GetBytes("mod-bytes");
        var first = "https://cdn.example.test/first/a.jar";
        var second = "https://cdn.example.test/second/a.jar";
        var pack = CreatePack(temp, Index([FileEntry("mods/a.jar", bytes, downloads: [first, second])]));
        var (service, handler, _, _) = CreateServices();
        handler.AddText(first, "not found", System.Net.HttpStatusCode.NotFound);
        handler.AddText(second, "not found", System.Net.HttpStatusCode.NotFound);

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("下载整合包文件 mods/a.jar 失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("HTTP 404", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(DefaultVersionId, result.VersionId);
        Assert.Equal("Test Pack", result.ModpackName);
        Assert.Equal(1, result.PlannedFileCount);
        Assert.Equal(0, result.DownloadedFiles);
        Assert.Equal(0, result.SkippedFiles);
        Assert.Equal(0, result.DownloadedBytes);
        Assert.Equal([first, second], handler.Requests);
        var instanceDir = InstanceDir(temp);
        Assert.False(File.Exists(Path.Combine(instanceDir, "mods", "a.jar")));
        await AssertNoTemporaryFilesAsync(instanceDir);
    }

    [Fact]
    public async Task ImportAsync_WhenSha1Mismatch_ReturnsFailureAndPreservesExistingFile()
    {
        using var temp = new TempDirectory();
        var expected = Encoding.UTF8.GetBytes("new-bytes");
        var corrupted = Encoding.UTF8.GetBytes("bad-bytes");
        Assert.Equal(expected.LongLength, corrupted.LongLength);
        var pack = CreatePack(temp, Index([FileEntry("mods/a.jar", expected)]));
        var instanceDir = InstanceDir(temp);
        Directory.CreateDirectory(Path.Combine(instanceDir, "mods"));
        var existing = Encoding.UTF8.GetBytes("old-file");
        await File.WriteAllBytesAsync(Path.Combine(instanceDir, "mods", "a.jar"), existing);
        var (service, handler, _, _) = CreateServices();
        handler.Add(PackUrl("mods/a.jar"), corrupted);

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("SHA1 校验失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(existing, await File.ReadAllBytesAsync(Path.Combine(instanceDir, "mods", "a.jar")));
        await AssertNoTemporaryFilesAsync(instanceDir);
    }

    [Fact]
    public async Task ImportAsync_WhenSha512Mismatch_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var bytes = Encoding.UTF8.GetBytes("mod-bytes");
        var wrongSha512 = new string('0', 128);
        var pack = CreatePack(temp, Index([FileEntry("mods/a.jar", bytes, sha512Override: wrongSha512, includeSha512: true)]));
        var (service, handler, _, _) = CreateServices();
        handler.Add(PackUrl("mods/a.jar"), bytes);

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("SHA512 校验失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(InstanceDir(temp), "mods", "a.jar")));
        await AssertNoTemporaryFilesAsync(InstanceDir(temp));
    }

    [Fact]
    public async Task ImportAsync_WhenDeclaredSizeDoesNotMatchDownload_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var bytes = Encoding.UTF8.GetBytes("mod-bytes");
        var pack = CreatePack(temp, Index([FileEntry("mods/a.jar", bytes, sizeOverride: bytes.LongLength + 100)]));
        var (service, handler, _, _) = CreateServices();
        handler.Add(PackUrl("mods/a.jar"), bytes);

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.False(result.Succeeded);
        Assert.Contains("失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("大小", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(InstanceDir(temp), "mods", "a.jar")));
        await AssertNoTemporaryFilesAsync(InstanceDir(temp));
    }

    [Theory]
    [InlineData("Fabulously Optimized", "6.5.0", "Fabulously Optimized 6.5.0")]
    [InlineData("Bad/Name:Pack*", "1.0", "Bad-Name-Pack- 1.0")]
    [InlineData("CON", "", "modpack-1.21.8-fabric-0.20.1")]
    [InlineData("", "", "未命名整合包")]
    public async Task ImportAsync_DefaultInstanceName_IsDerivedAndSanitized(string packName, string packVersion, string expectedVersionId)
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(temp, Index([], name: packName, versionId: packVersion));
        var (service, _, _, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(expectedVersionId, result.VersionId);
        Assert.True(InstallRequestValidator.IsSafeVersionId(result.VersionId));
    }

    [Fact]
    public async Task ImportAsync_DefaultInstanceName_IsCappedAt128Characters()
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(temp, Index([], name: new string('A', 200), versionId: "1.0.0"));
        var (service, _, _, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.True(result.VersionId.Length <= 128);
        Assert.True(InstallRequestValidator.IsSafeVersionId(result.VersionId));
        Assert.Equal(new string('A', 80) + " 1.0.0", result.VersionId);
    }

    [Fact]
    public async Task ImportAsync_WithCustomInstanceName_UsesItForFabric()
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(temp, Index([], name: "Test Pack", versionId: "1.0.0"));
        var (service, _, _, loader) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack, instanceName: "  My Custom Pack  "));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal("My Custom Pack", result.VersionId);
        var request = Assert.Single(loader.Requests);
        Assert.Equal("My Custom Pack", request.VersionId);
        Assert.True(Directory.Exists(InstanceDir(temp, "My Custom Pack")));
    }

    [Fact]
    public async Task ImportAsync_WithInvalidCustomInstanceName_ReturnsFailureWithoutInstalling()
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(temp, Index([]));
        var (service, _, install, _) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack, instanceName: "bad/name"));

        Assert.False(result.Succeeded);
        Assert.Contains("实例名包含无效字符", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
    }

    [Theory]
    [InlineData("fabric", GameLoaderKind.Fabric, "Test Pack 1.0.0")]
    [InlineData("quilt", GameLoaderKind.Quilt, "Test Pack 1.0.0")]
    [InlineData("forge", GameLoaderKind.Forge, "1.21.8-forge-47.2.0")]
    [InlineData("neoforge", GameLoaderKind.NeoForge, "neoforge-21.8.57")]
    public async Task ImportAsync_MapsLoaderDependencyAndTargetVersionId(string kind, GameLoaderKind expectedLoader, string expectedVersionId)
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(
            temp,
            kind switch
            {
                "fabric" => Index([], fabric: FabricVersion, quilt: null, forge: null, neoforge: null),
                "quilt" => Index([], fabric: null, quilt: "0.30.2"),
                "forge" => Index([], fabric: null, forge: "47.2.0"),
                _ => Index([], fabric: null, neoforge: "21.8.57")
            });
        var (service, _, install, loader) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack, javaPath: "C:\\jdk\\bin\\java.exe"));

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(expectedVersionId, result.VersionId);
        Assert.Equal(expectedLoader, result.Loader);
        Assert.Single(install.Requests);
        var request = Assert.Single(loader.Requests);
        Assert.Equal(expectedLoader, request.Loader);
        Assert.Equal(kind == "neoforge" ? "21.8.57" : kind == "forge" ? "47.2.0" : kind == "quilt" ? "0.30.2" : FabricVersion, request.LoaderVersion);
        if (expectedLoader is GameLoaderKind.Forge or GameLoaderKind.NeoForge)
        {
            Assert.Null(request.VersionId);
            Assert.Equal("C:\\jdk\\bin\\java.exe", request.JavaExecutablePath);
        }
        else
        {
            Assert.Equal(DefaultVersionId, request.VersionId);
        }
    }

    [Fact]
    public async Task ImportAsync_ForgePack_WithCustomInstanceName_ReturnsFailureWithoutInstalling()
    {
        using var temp = new TempDirectory();
        var pack = CreatePack(temp, Index([], fabric: null, forge: "47.2.0"));
        var (service, _, install, loader) = CreateServices();

        var result = await service.ImportAsync(Request(temp, pack, instanceName: "My Forge Pack"));

        Assert.False(result.Succeeded);
        Assert.Contains("固定的实例名“1.21.8-forge-47.2.0”", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(install.Requests);
        Assert.Empty(loader.Requests);
    }

    [Fact]
    public async Task ImportAsync_ReportsProgressInNonDecreasingOrder()
    {
        using var temp = new TempDirectory();
        var bytes = Encoding.UTF8.GetBytes("mod-bytes");
        var pack = CreatePack(
            temp,
            Index([FileEntry("mods/a.jar", bytes)]),
            overrides: new Dictionary<string, byte[]> { ["config/a.txt"] = Encoding.UTF8.GetBytes("cfg") });
        var (service, handler, _, _) = CreateServices();
        handler.Add(PackUrl("mods/a.jar"), bytes);
        var progress = new ProgressCollector();

        var result = await service.ImportAsync(Request(temp, pack), progress);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.NotEmpty(progress.Entries);
        Assert.Equal(1.0, progress.Entries[^1].Fraction, 3);
        Assert.Equal(InstallStage.Completed, progress.Entries[^1].Stage);
        for (var i = 1; i < progress.Entries.Count; i++)
            Assert.True(progress.Entries[i].Fraction >= progress.Entries[i - 1].Fraction, $"进度倒退：{progress.Entries[i - 1].Fraction} -> {progress.Entries[i].Fraction}");
        Assert.Contains(progress.Entries, entry => entry.Message.Contains("正在安装 Minecraft 1.21.8", StringComparison.Ordinal));
        Assert.Contains(progress.Entries, entry => entry.Message.Contains("正在安装 Fabric 0.20.1", StringComparison.Ordinal));
        Assert.Contains(progress.Entries, entry => entry.Message.Contains("正在下载整合包文件（1/1）：mods/a.jar", StringComparison.Ordinal));
        Assert.Contains(progress.Entries, entry => entry.Message.Contains("正在解压覆盖文件（1/1）：config/a.txt", StringComparison.Ordinal));
        Assert.Contains(progress.Entries, entry => entry.Message.Contains("整合包“Test Pack”导入完成", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ImportAsync_ValidatesRequest()
    {
        using var temp = new TempDirectory();
        var (service, _, install, _) = CreateServices();
        var validPack = CreatePack(temp, Index([]));

        var emptyPath = await service.ImportAsync(new ModpackImportRequest { GameDirectory = GameDir(temp), ModpackFilePath = "  " });
        Assert.False(emptyPath.Succeeded);
        Assert.Contains("请填写 .mrpack", emptyPath.ErrorMessage, StringComparison.Ordinal);

        var relativePath = await service.ImportAsync(new ModpackImportRequest { GameDirectory = GameDir(temp), ModpackFilePath = "test.mrpack" });
        Assert.False(relativePath.Succeeded);
        Assert.Contains("绝对路径", relativePath.ErrorMessage, StringComparison.Ordinal);

        var wrongExtension = await service.ImportAsync(new ModpackImportRequest { GameDirectory = GameDir(temp), ModpackFilePath = Path.Combine(temp.Path, "pack.zip") });
        Assert.False(wrongExtension.Succeeded);
        Assert.Contains("只支持 Modrinth 整合包", wrongExtension.ErrorMessage, StringComparison.Ordinal);

        var missing = await service.ImportAsync(new ModpackImportRequest { GameDirectory = GameDir(temp), ModpackFilePath = Path.Combine(temp.Path, "missing.mrpack") });
        Assert.False(missing.Succeeded);
        Assert.Contains("不存在", missing.ErrorMessage, StringComparison.Ordinal);

        var relativeGame = await service.ImportAsync(new ModpackImportRequest { GameDirectory = "relative/game", ModpackFilePath = validPack });
        Assert.False(relativeGame.Succeeded);
        Assert.Contains("游戏目录", relativeGame.ErrorMessage, StringComparison.Ordinal);

        Assert.Empty(install.Requests);
    }

    private sealed class ProgressCollector : IProgress<InstallProgress>
    {
        public List<InstallProgress> Entries { get; } = [];

        public void Report(InstallProgress value) => Entries.Add(value);
    }

    private sealed class FakeModpackGameInstallService : IGameInstallService
    {
        public List<InstallVersionRequest> Requests { get; } = [];

        public Func<InstallVersionRequest, InstallResult>? Handler { get; set; }

        public Task<IReadOnlyList<RemoteVersion>> GetAvailableVersionsAsync(DownloadSource source, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<InstallResult> InstallVersionAsync(
            InstallVersionRequest request,
            IProgress<InstallProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(Handler?.Invoke(request) ?? InstallResult.Success(request.VersionId, 0, 0, 0));
        }

        public Task<InstallResult> CompleteResourcesAsync(
            CompleteResourcesRequest request,
            IProgress<InstallProgress>? progress = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeModpackLoaderInstallService : ILoaderInstallService
    {
        public List<LoaderInstallRequest> Requests { get; } = [];

        public Func<LoaderInstallRequest, InstallResult>? Handler { get; set; }

        public Task<IReadOnlyList<LoaderVersionOption>> GetLoaderVersionsAsync(
            string minecraftVersion,
            GameLoaderKind loader,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<InstallResult> InstallLoaderAsync(
            LoaderInstallRequest request,
            IProgress<InstallProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(Handler?.Invoke(request) ?? InstallResult.Success(request.ResolveVersionId(), 0, 0, 0));
        }
    }
}
