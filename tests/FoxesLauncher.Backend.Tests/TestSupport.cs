using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;
using System.IO.Compression;

namespace FoxesLauncher.Backend.Tests;

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "foxes-launcher-backend-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

internal sealed class FakeJavaRuntimeProvider : IJavaRuntimeProvider
{
    public List<JavaRuntime> Runtimes { get; } = [];

    public JavaRuntime? ProbeResult { get; set; }

    public Func<string, CancellationToken, Task<JavaRuntime?>>? ProbeHandler { get; set; }

    public List<string> ProbeRequests { get; } = [];

    public Task<IReadOnlyList<JavaRuntime>> DiscoverAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<JavaRuntime>>(Runtimes);

    public Task<JavaRuntime?> ProbeAsync(string executablePath, CancellationToken cancellationToken = default)
    {
        ProbeRequests.Add(executablePath);
        return ProbeHandler is null ? Task.FromResult(ProbeResult) : ProbeHandler(executablePath, cancellationToken);
    }
}

internal sealed class RecordingProgress<T> : IProgress<T>
{
    private readonly Lock _gate = new();
    private readonly List<T> _values = [];

    public IReadOnlyList<T> Values
    {
        get
        {
            lock (_gate)
                return [.. _values];
        }
    }

    public void Report(T value)
    {
        lock (_gate)
            _values.Add(value);
    }
}

internal static class GameFixtures
{
    public const string VanillaJson = """
        {
          "id": "1.20.1",
          "type": "release",
          "mainClass": "net.minecraft.client.main.Main",
          "minecraftArguments": "--username Foxes --version 1.20.1 --gameDir . --assetsDir assets --assetIndex 5 --uuid 00000000000000000000000000000000 --accessToken offline-token",
          "assets": "5",
          "assetIndex": {
            "id": "5",
            "url": "https://piston-meta.mojang.com/v1/packages/x/5.json"
          },
          "libraries": [],
          "javaVersion": {
            "component": "java-runtime-gamma",
            "majorVersion": 17
          }
        }
        """;

    public const string ForgeJson = """
        {
          "id": "1.20.1-forge-47.2.0",
          "inheritsFrom": "1.20.1",
          "type": "release",
          "mainClass": "cpw.mods.bootstraplauncher.BootstrapLauncher",
          "arguments": { "game": [], "jvm": [] },
          "libraries": [],
          "javaVersion": { "component": "java-runtime-gamma", "majorVersion": 17 }
        }
        """;

    public const string FabricJson = """
        {
          "id": "1.20.1-fabric-0.16.9",
          "inheritsFrom": "1.20.1",
          "type": "release",
          "mainClass": "net.fabricmc.loader.impl.launch.knot.KnotClient",
          "arguments": { "game": [], "jvm": [] },
          "libraries": [],
          "javaVersion": { "component": "java-runtime-gamma", "majorVersion": 17 }
        }
        """;

    public static string CreateGame(TempDirectory temp, bool includeForge = true, bool includeBroken = true)
    {
        var gameDirectory = Path.Combine(temp.Path, ".minecraft");
        var versionsDirectory = Path.Combine(gameDirectory, "versions");
        Directory.CreateDirectory(versionsDirectory);

        WriteVersion(versionsDirectory, "1.20.1", VanillaJson);

        if (includeForge)
            WriteVersion(versionsDirectory, "1.20.1-forge-47.2.0", ForgeJson);

        if (includeBroken)
            Directory.CreateDirectory(Path.Combine(versionsDirectory, "1.20.1-broken-pack"));

        // 预检要求客户端 jar 与资源索引存在；用最小文件夹具表示一个“文件齐全”的版本。
        CreateEmptyZip(Path.Combine(versionsDirectory, "1.20.1", "1.20.1.jar"));
        var assetIndexDirectory = Path.Combine(gameDirectory, "assets", "indexes");
        Directory.CreateDirectory(assetIndexDirectory);
        File.WriteAllText(Path.Combine(assetIndexDirectory, "5.json"), "{\"objects\":{}}");

        return gameDirectory;
    }

    public static void CreateEmptyZip(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
    }

    public static void WriteVersion(string versionsDirectory, string id, string json, string? folderName = null)
    {
        var directory = Path.Combine(versionsDirectory, folderName ?? id);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, id + ".json"), json);
    }

    public static string SimpleVersionJson(string id, int javaMajor = 17) => $$"""
        {
          "id": "{{id}}",
          "type": "release",
          "mainClass": "net.minecraft.client.main.Main",
          "minecraftArguments": "--username Foxes --version {{id}}",
          "assets": "5",
          "assetIndex": { "id": "5", "url": "https://example.invalid/5.json" },
          "libraries": [],
          "javaVersion": { "component": "java-runtime-gamma", "majorVersion": {{javaMajor}} }
        }
        """;

    public static JavaRuntime Java(string path, int major, string architecture = "x64") => new()
    {
        ExecutablePath = path,
        Version = $"{major}.0.1",
        MajorVersion = major,
        Architecture = architecture,
        Vendor = "Test Runtime"
    };
}

internal sealed class TestAppPaths : IAppPaths
{
    public TestAppPaths(string root)
    {
        Root = root;
    }

    public string Root { get; }

    public string ConfigDirectory => Path.Combine(Root, "config");

    public string DataDirectory => Path.Combine(Root, "data");

    public string CacheDirectory => Path.Combine(Root, "cache");

    public string LogsDirectory => Path.Combine(Root, "logs");

    public string DefaultGameDirectory => Path.Combine(Root, ".minecraft");

    public string SettingsFilePath => Path.Combine(ConfigDirectory, "settings.json");
}

internal static class LauncherTestSupport
{
    public static ProjBobcatGameLauncher Create(
        IJavaRuntimeProvider javaRuntimeProvider,
        StubHttpClientFactory? httpClientFactory = null,
        ExternalAccountService? externalAccountService = null)
    {
        var factory = httpClientFactory ?? new StubHttpClientFactory(new StubHttpMessageHandler());
        var external = externalAccountService ??
                       new ExternalAccountService(factory, new TestAppPaths(Path.Combine(Path.GetTempPath(), "foxes-launcher-backend-tests", Guid.NewGuid().ToString("N"))), NullLogger<ExternalAccountService>.Instance);
        return new ProjBobcatGameLauncher(
            javaRuntimeProvider,
            factory,
            external,
            NullLogger<ProjBobcatGameLauncher>.Instance);
    }
}
