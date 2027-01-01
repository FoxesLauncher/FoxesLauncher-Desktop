using System.Text;
using System.Text.Json;
using FoxesLauncher.Backend;

namespace FoxesLauncher.Backend.Tests;

internal sealed class FakeForgeInstallerRunner : IForgeInstallerRunner
{
    public int Calls { get; private set; }

    public string? LastJavaPath { get; private set; }

    public string? LastInstallerPath { get; private set; }

    public string? LastGameDirectory { get; private set; }

    public Func<string, string, string, Action<string>, ForgeInstallerRunResult>? Handler { get; set; }

    public Task<ForgeInstallerRunResult> RunAsync(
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
            ? new ForgeInstallerRunResult(0, null, [])
            : Handler(javaExecutablePath, installerJarPath, gameDirectory, onOutputLine);
        return Task.FromResult(result);
    }
}

internal static class ForgeFixture
{
    public const string ForgeVersion = "58.1.26";
    public const string TargetId = "1.21.8-forge-58.1.26";
    public const string FullVersion = "1.21.8-58.1.26";

    public const string MetadataOfficialUrl = "https://maven.minecraftforge.net/net/minecraftforge/forge/maven-metadata.xml";
    public const string MetadataMirrorUrl = "https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/maven-metadata.xml";
    public static readonly string InstallerOfficialUrl = $"https://maven.minecraftforge.net/net/minecraftforge/forge/{FullVersion}/forge-{FullVersion}-installer.jar";
    public static readonly string InstallerMirrorUrl = $"https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/{FullVersion}/forge-{FullVersion}-installer.jar";

    public static readonly byte[] InstallerBytes = Encoding.UTF8.GetBytes("fake-forge-installer-bytes");

    public static readonly string MetadataXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <metadata>
          <groupId>net.minecraftforge</groupId>
          <artifactId>forge</artifactId>
          <versioning>
            <versions>
              <version>1.21.8-58.1.26</version>
              <version>1.21.8-58.1.9</version>
              <version>1.21.8-58.1.10</version>
              <version>1.20.1-47.2.0</version>
              <version>1.21.8-58.1.2</version>
              <version>1.21.8-58.0.1</version>
            </versions>
          </versioning>
        </metadata>
        """;

    public const string ForgeVersionJson = """
        {
          "id": "1.21.8-forge-58.1.26",
          "inheritsFrom": "1.21.8",
          "type": "release",
          "mainClass": "net.minecraftforge.bootstrap.ForgeBootstrap",
          "arguments": {
            "game": ["--launchTarget", "forge_client"],
            "jvm": ["-Djava.net.preferIPv6Addresses=system"]
          },
          "libraries": [],
          "javaVersion": { "majorVersion": 21 }
        }
        """;

    public static void RegisterInstaller(StubHttpMessageHandler handler, bool official = true, bool mirror = true)
    {
        var sha1 = InstallFixture.Sha1(InstallerBytes);
        if (official)
        {
            handler.Add(InstallerOfficialUrl, InstallerBytes);
            handler.AddText(InstallerOfficialUrl + ".sha1", sha1);
        }

        if (mirror)
        {
            handler.Add(InstallerMirrorUrl, InstallerBytes);
            handler.AddText(InstallerMirrorUrl + ".sha1", sha1);
        }
    }

    /// <summary>模拟 Forge 安装器成功：写出版本 JSON 并输出成功信息。</summary>
    public static ForgeInstallerRunResult InstallSucceeded(string gameDirectory, Action<string> onOutputLine)
    {
        onOutputLine("Target Directory: " + gameDirectory);
        onOutputLine("Copying net/minecraft/client/Main.class");
        onOutputLine("Successfully installed client into launcher.");

        var targetDirectory = Path.Combine(gameDirectory, "versions", TargetId);
        Directory.CreateDirectory(targetDirectory);
        File.WriteAllText(Path.Combine(targetDirectory, TargetId + ".json"), ForgeVersionJson);
        return new ForgeInstallerRunResult(0, null, ["Successfully installed client into launcher."]);
    }

    public static bool HasForgeVersionJson(string gameDirectory) =>
        File.Exists(Path.Combine(gameDirectory, "versions", TargetId, TargetId + ".json"));

    public static string ReadProfiles(string gameDirectory) =>
        File.ReadAllText(Path.Combine(gameDirectory, "launcher_profiles.json"));
}
