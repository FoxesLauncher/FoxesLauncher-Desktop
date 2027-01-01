using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace FoxesLauncher.Backend.Tests;

internal sealed class FakeNeoForgeInstallerRunner : INeoForgeInstallerRunner
{
    public int Calls { get; private set; }

    public string? LastJavaPath { get; private set; }

    public string? LastInstallerPath { get; private set; }

    public string? LastGameDirectory { get; private set; }

    public Func<string, string, string, Action<string>, NeoForgeInstallerRunResult>? Handler { get; set; }

    public Task<NeoForgeInstallerRunResult> RunAsync(
        string javaExecutablePath,
        string installerJarPath,
        string gameDirectory,
        Action<string> onOutputLine,
        CancellationToken cancellationToken)
    {
        Calls++;
        LastJavaPath = javaExecutablePath;
        LastInstallerPath = installerJarPath;
        LastGameDirectory = gameDirectory;

        var result = Handler is null
            ? new NeoForgeInstallerRunResult(0, null, [])
            : Handler(javaExecutablePath, installerJarPath, gameDirectory, onOutputLine);
        return Task.FromResult(result);
    }
}

internal static class NeoForgeFixture
{
    public const string MinecraftVersion = "1.21.8";
    public const string NeoForgeVersion = "21.8.57";
    public const string TargetId = "neoforge-21.8.57";

    public static readonly string InstallerUrl =
        $"{NeoForgeLoaderInstallService.ForgeCdnReleasesRoot}/net/neoforged/neoforge/{NeoForgeVersion}/neoforge-{NeoForgeVersion}-installer.jar";

    public const string LibraryPath = "net/neoforged/neoforge/21.8.57/neoforge-21.8.57-universal.jar";
    public const string ExtraLibraryPath = "com/machinezoo/noexception/noexception/1.7.1/noexception-1.7.1.jar";
    public static readonly string LibraryUrl =
        $"https://maven.neoforged.net/releases/{LibraryPath}";
    public static readonly byte[] LibraryBytes = Encoding.UTF8.GetBytes("fake-neoforge-library");
    public static readonly byte[] ExtraLibraryBytes = Encoding.UTF8.GetBytes("fake-noexception-library");

    public const string VersionsJson = """
        {
          "isSnapshot": false,
          "versions": [
            "21.8.57", "21.8.47", "21.8.46", "21.8.0-beta",
            "21.7.1", "47.1.106", "20.2.88", "26.4.1.12-beta"
          ]
        }
        """;

    public static string ForgeCdnLibraryUrl(string path) => $"{NeoForgeLoaderInstallService.ForgeCdnReleasesRoot}/{path}";

    private static byte[]? _installerBytes;

    /// <summary>安装器是一个包含 install_profile.json 与 version.json 的 zip；内嵌依赖清单用于 ForgeCDN 预取。</summary>
    public static byte[] InstallerBytes => _installerBytes ??= BuildInstallerBytes();

    private static byte[] BuildInstallerBytes()
    {
        var profileLibraries = new object[]
        {
            LibraryEntry(LibraryPath, LibraryBytes, "net.neoforged:neoforge:21.8.57:universal"),
            LibraryEntry(ExtraLibraryPath, ExtraLibraryBytes, "com.machinezoo.noexception:noexception:1.7.1")
        };
        var profile = JsonSerializer.Serialize(new Dictionary<string, object> { ["libraries"] = profileLibraries });
        var version = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["libraries"] = new object[] { LibraryEntry(LibraryPath, LibraryBytes, "net.neoforged:neoforge:21.8.57:universal") }
        });

        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, "install_profile.json", profile);
            WriteEntry(archive, "version.json", version);
        }

        return stream.ToArray();
    }

    private static object LibraryEntry(string path, byte[] bytes, string name) => new Dictionary<string, object>
    {
        ["name"] = name,
        ["downloads"] = new Dictionary<string, object>
        {
            ["artifact"] = new Dictionary<string, object>
            {
                ["path"] = path,
                ["sha1"] = InstallFixture.Sha1(bytes),
                ["size"] = bytes.Length,
                ["url"] = $"https://maven.neoforged.net/releases/{path}"
            }
        }
    };

    private static void WriteEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    public static string VersionJson
    {
        get
        {
            var sha1 = InstallFixture.Sha1(LibraryBytes);
            return $$"""
                {
                  "id": "{{TargetId}}",
                  "inheritsFrom": "{{MinecraftVersion}}",
                  "type": "release",
                  "mainClass": "cpw.mods.bootstraplauncher.BootstrapLauncher",
                  "arguments": {
                    "game": ["--fml.neoForgeVersion", "{{NeoForgeVersion}}", "--launchTarget", "neoforgeclient"],
                    "jvm": ["-Djava.net.preferIPv6Addresses=system"]
                  },
                  "libraries": [
                    {
                      "name": "net.neoforged:neoforge:{{NeoForgeVersion}}:universal",
                      "downloads": {
                        "artifact": {
                          "path": "{{LibraryPath}}",
                          "url": "{{LibraryUrl}}",
                          "sha1": "{{sha1}}",
                          "size": {{LibraryBytes.Length}}
                        }
                      }
                    }
                  ],
                  "javaVersion": { "majorVersion": 21 }
                }
                """;
        }
    }

    public static void Register(
        StubHttpMessageHandler handler,
        bool installer = true,
        bool validSha1 = true,
        bool cdnLibraries = true,
        bool corruptExtraLibrary = false)
    {
        handler.AddText(NeoForgeLoaderInstallService.VersionsApiUrl, VersionsJson);
        handler.Add(LibraryUrl, LibraryBytes);
        if (cdnLibraries)
        {
            handler.Add(ForgeCdnLibraryUrl(LibraryPath), LibraryBytes);
            handler.Add(
                ForgeCdnLibraryUrl(ExtraLibraryPath),
                corruptExtraLibrary ? Encoding.UTF8.GetBytes("corrupted-noexception") : ExtraLibraryBytes);
        }

        if (installer)
        {
            handler.Add(InstallerUrl, InstallerBytes);
            handler.AddText(InstallerUrl + ".sha1", validSha1 ? InstallFixture.Sha1(InstallerBytes) : new string('0', 40));
        }
    }

    /// <summary>模拟 NeoForge 安装器成功：写出版本 JSON 并输出成功信息。</summary>
    public static NeoForgeInstallerRunResult InstallSucceeded(string gameDirectory, Action<string> onOutputLine)
    {
        onOutputLine("Target Directory: " + gameDirectory);
        onOutputLine("Downloading library net/neoforged/neoforge/21.8.57/neoforge-21.8.57-universal.jar");
        onOutputLine("Successfully installed client into launcher.");

        var targetDirectory = Path.Combine(gameDirectory, "versions", TargetId);
        Directory.CreateDirectory(targetDirectory);
        File.WriteAllText(Path.Combine(targetDirectory, TargetId + ".json"), VersionJson);
        return new NeoForgeInstallerRunResult(0, null, ["Successfully installed client into launcher."]);
    }

    public static bool HasNeoForgeVersionJson(string gameDirectory) =>
        File.Exists(Path.Combine(gameDirectory, "versions", TargetId, TargetId + ".json"));

    public static string ReadProfiles(string gameDirectory) =>
        File.ReadAllText(Path.Combine(gameDirectory, "launcher_profiles.json"));
}
