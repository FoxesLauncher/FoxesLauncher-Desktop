using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class LaunchPreflightTests
{
    private static ProjBobcatGameLauncher CreateLauncher() =>
        new(new FakeJavaRuntimeProvider(), NullLogger<ProjBobcatGameLauncher>.Instance);

    private static LaunchPreflightRequest Request(string gameDirectory, string versionId, VersionIsolationMode mode = VersionIsolationMode.Auto) => new()
    {
        GameDirectory = gameDirectory,
        VersionId = versionId,
        VersionIsolationMode = mode
    };

    [Fact]
    public async Task CheckPreflightAsync_CompleteFixture_HasNoIssues()
    {
        using var temp = new TempDirectory();
        var game = GameFixtures.CreateGame(temp);
        using var launcher = CreateLauncher();

        var result = await launcher.CheckPreflightAsync(Request(game, "1.20.1"));

        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.False(result.CanRepair);
        Assert.False(result.HasErrors);
    }

    [Fact]
    public async Task CheckPreflightAsync_MissingClientJar_IsRepairableError()
    {
        using var temp = new TempDirectory();
        var game = GameFixtures.CreateGame(temp);
        File.Delete(Path.Combine(game, "versions", "1.20.1", "1.20.1.jar"));
        using var launcher = CreateLauncher();

        var result = await launcher.CheckPreflightAsync(Request(game, "1.20.1"));

        Assert.True(result.HasErrors);
        Assert.Contains(result.Errors, error => error.Contains("缺少客户端 jar", StringComparison.Ordinal));
        Assert.True(result.CanRepair);
    }

    [Fact]
    public async Task CheckPreflightAsync_MissingLibrary_IsRepairableError()
    {
        using var temp = new TempDirectory();
        var game = GameFixtures.CreateGame(temp);
        var versionsDirectory = Path.Combine(game, "versions");
        GameFixtures.WriteVersion(versionsDirectory, "withlib", """
            {
              "id": "withlib",
              "type": "release",
              "mainClass": "net.minecraft.client.main.Main",
              "minecraftArguments": "--username Foxes --version withlib",
              "assets": "5",
              "assetIndex": { "id": "5", "url": "https://piston-meta.mojang.com/v1/packages/x/5.json" },
              "libraries": [
                {
                  "name": "org.example:demo:1.0",
                  "downloads": {
                    "artifact": {
                      "path": "org/example/demo/1.0/demo-1.0.jar",
                      "url": "https://libraries.minecraft.net/org/example/demo/1.0/demo-1.0.jar",
                      "sha1": "0000000000000000000000000000000000000000",
                      "size": 1
                    }
                  }
                }
              ],
              "javaVersion": { "majorVersion": 17 }
            }
            """);
        GameFixtures.CreateEmptyZip(Path.Combine(versionsDirectory, "withlib", "withlib.jar"));
        using var launcher = CreateLauncher();

        var result = await launcher.CheckPreflightAsync(Request(game, "withlib"));

        Assert.True(result.HasErrors);
        Assert.Contains(result.Errors, error => error.Contains("缺少运行库/本地库", StringComparison.Ordinal));
        Assert.Contains(result.Errors, error => error.Contains("org/example/demo/1.0/demo-1.0.jar", StringComparison.Ordinal));
        Assert.True(result.CanRepair);
    }

    [Fact]
    public async Task CheckPreflightAsync_MissingAssetIndex_IsRepairableWarning()
    {
        using var temp = new TempDirectory();
        var game = GameFixtures.CreateGame(temp);
        File.Delete(Path.Combine(game, "assets", "indexes", "5.json"));
        using var launcher = CreateLauncher();

        var result = await launcher.CheckPreflightAsync(Request(game, "1.20.1"));

        Assert.Empty(result.Errors);
        Assert.Contains(result.Warnings, warning => warning.Contains("资源索引", StringComparison.Ordinal));
        Assert.True(result.CanRepair);
        Assert.False(result.HasErrors);
    }

    [Fact]
    public async Task CheckPreflightAsync_InstanceDataWithSharedLaunch_IsNotRepairableWarning()
    {
        using var temp = new TempDirectory();
        var game = GameFixtures.CreateGame(temp);
        var modsDirectory = Path.Combine(game, "versions", "1.20.1", "mods");
        Directory.CreateDirectory(modsDirectory);
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "example.jar"), "mod");
        using var launcher = CreateLauncher();

        var shared = await launcher.CheckPreflightAsync(Request(game, "1.20.1", VersionIsolationMode.Never));

        Assert.Empty(shared.Errors);
        Assert.Contains(shared.Warnings, warning => warning.Contains("实例数据", StringComparison.Ordinal));
        Assert.False(shared.CanRepair);

        var auto = await launcher.CheckPreflightAsync(Request(game, "1.20.1", VersionIsolationMode.Auto));
        Assert.Empty(auto.Errors);
        Assert.Empty(auto.Warnings);
        Assert.False(auto.CanRepair);
    }

    [Fact]
    public async Task CheckPreflightAsync_MissingVersion_ReturnsError()
    {
        using var temp = new TempDirectory();
        var game = GameFixtures.CreateGame(temp);
        using var launcher = CreateLauncher();

        var result = await launcher.CheckPreflightAsync(Request(game, "9.9.9"));

        Assert.True(result.HasErrors);
        Assert.Contains("未找到版本", result.Errors[0], StringComparison.Ordinal);
        Assert.False(result.CanRepair);
    }

    [Fact]
    public async Task CheckPreflightAsync_BrokenVersion_ReturnsErrorWithoutRepair()
    {
        using var temp = new TempDirectory();
        var game = GameFixtures.CreateGame(temp);
        using var launcher = CreateLauncher();

        var result = await launcher.CheckPreflightAsync(Request(game, "1.20.1-broken-pack"));

        Assert.True(result.HasErrors);
        Assert.Contains("无法启动", result.Errors[0], StringComparison.Ordinal);
        Assert.False(result.CanRepair);
    }

    [Fact]
    public async Task CheckPreflightAsync_UnsafeAssetIndexId_IsWarningWithoutPathEscape()
    {
        using var temp = new TempDirectory();
        var game = GameFixtures.CreateGame(temp);
        var versionsDirectory = Path.Combine(game, "versions");
        GameFixtures.WriteVersion(versionsDirectory, "evil", """
            {
              "id": "evil",
              "type": "release",
              "mainClass": "net.minecraft.client.main.Main",
              "minecraftArguments": "--username Foxes --version evil",
              "assets": "../../evil",
              "assetIndex": { "id": "../../evil", "url": "https://piston-meta.mojang.com/v1/packages/x/evil.json" },
              "libraries": [],
              "javaVersion": { "majorVersion": 17 }
            }
            """);
        GameFixtures.CreateEmptyZip(Path.Combine(versionsDirectory, "evil", "evil.jar"));
        using var launcher = CreateLauncher();

        var result = await launcher.CheckPreflightAsync(Request(game, "evil"));

        Assert.Empty(result.Errors);
        Assert.Contains(result.Warnings, warning => warning.Contains("资源索引 ID", StringComparison.Ordinal));
        Assert.False(result.CanRepair);
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "evil")));
    }

    [Fact]
    public async Task CheckPreflightAsync_InvalidVersionId_ReturnsError()
    {
        using var temp = new TempDirectory();
        var game = GameFixtures.CreateGame(temp);
        using var launcher = CreateLauncher();

        var result = await launcher.CheckPreflightAsync(Request(game, "../outside"));

        Assert.True(result.HasErrors);
        Assert.Contains("版本 ID", result.Errors[0], StringComparison.Ordinal);
        Assert.False(result.CanRepair);
    }
}
