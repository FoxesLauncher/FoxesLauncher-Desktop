using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class ProjBobcatGameLauncherTests
{
    [Fact]
    public async Task GetInstalledVersionsAsync_ReturnsNormalAndBrokenVersionsWithBrokenLast()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        using var launcher = CreateLauncher(new FakeJavaRuntimeProvider());

        var versions = await launcher.GetInstalledVersionsAsync(gameDirectory);

        Assert.Equal(
            ["1.20.1", "1.20.1-forge-47.2.0", "1.20.1-broken-pack"],
            versions.Select(version => version.Id));

        var vanilla = versions[0];
        Assert.Equal("1.20.1", vanilla.Name);
        Assert.Equal("1.20.1", vanilla.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Vanilla, vanilla.Loader);
        Assert.Equal(17, vanilla.RequiredJavaMajor);
        Assert.False(vanilla.IsBroken);

        var forge = versions[1];
        Assert.Equal(GameLoaderKind.Forge, forge.Loader);
        Assert.Equal("1.20.1", forge.MinecraftVersion);
        Assert.False(forge.IsBroken);

        var broken = versions[2];
        Assert.True(broken.IsBroken);
        Assert.Equal("缺少版本 JSON", broken.BrokenReason);
    }

    [Fact]
    public async Task GetInstalledVersionsAsync_WhenDirectoryMissing_ReturnsEmptyWithoutCreatingAnything()
    {
        using var temp = new TempDirectory();
        var missing = Path.Combine(temp.Path, "does-not-exist");
        using var launcher = CreateLauncher(new FakeJavaRuntimeProvider());

        var versions = await launcher.GetInstalledVersionsAsync(missing);

        Assert.Empty(versions);
        Assert.False(Directory.Exists(missing));
    }

    [Fact]
    public async Task GetInstalledVersionsAsync_SortsMinecraftVersionsNumerically()
    {
        using var temp = new TempDirectory();
        var gameDirectory = Path.Combine(temp.Path, ".minecraft");
        var versionsDirectory = Path.Combine(gameDirectory, "versions");
        Directory.CreateDirectory(versionsDirectory);
        foreach (var id in new[] { "1.9.0", "1.20.1", "1.20.10" })
            GameFixtures.WriteVersion(versionsDirectory, id, GameFixtures.SimpleVersionJson(id));
        using var launcher = CreateLauncher(new FakeJavaRuntimeProvider());

        var versions = await launcher.GetInstalledVersionsAsync(gameDirectory);

        Assert.Equal(["1.20.10", "1.20.1", "1.9.0"], versions.Select(version => version.Id));
    }

    [Fact]
    public async Task GetInstalledVersionsAsync_WhenGameDirectoryIsEmpty_ReturnsEmptyWithoutCreatingVersionsDirectory()
    {
        using var temp = new TempDirectory();
        using var launcher = CreateLauncher(new FakeJavaRuntimeProvider());

        var versions = await launcher.GetInstalledVersionsAsync(temp.Path);

        Assert.Empty(versions);
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "versions")));
    }

    [Fact]
    public async Task LaunchAsync_WhenRequestIsInvalid_FailsAndReportsProgress()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        using var launcher = CreateLauncher(new FakeJavaRuntimeProvider());
        var progress = new RecordingProgress<LaunchLogEntry>();

        var result = await launcher.LaunchAsync(
            CreateRequest(gameDirectory) with { PlayerName = "not valid" },
            progress);

        Assert.False(result.Succeeded);
        Assert.Contains("离线玩家名", result.ErrorMessage, StringComparison.Ordinal);
        var entry = Assert.Single(progress.Values);
        Assert.Equal(LaunchLogKind.Launcher, entry.Kind);
        Assert.Contains("启动失败", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LaunchAsync_WhenVersionIsMissing_FailsWithHelpfulMessage()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        using var launcher = CreateLauncher(new FakeJavaRuntimeProvider());
        var progress = new RecordingProgress<LaunchLogEntry>();

        var result = await launcher.LaunchAsync(
            CreateRequest(gameDirectory) with { VersionId = "1.99.9" },
            progress);

        Assert.False(result.Succeeded);
        Assert.Contains("未找到版本", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains(progress.Values, entry => entry.Message.Contains("启动失败", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LaunchAsync_WhenNoJavaIsDetected_FailsBeforeStarting()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        var javaProvider = new FakeJavaRuntimeProvider();
        using var launcher = CreateLauncher(javaProvider);
        var progress = new RecordingProgress<LaunchLogEntry>();

        var result = await launcher.LaunchAsync(CreateRequest(gameDirectory), progress);

        Assert.False(result.Succeeded);
        Assert.Contains("未检测到可用的 Java 运行时", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(javaProvider.ProbeRequests);
        Assert.Contains(progress.Values, entry => entry.Message.Contains("启动失败", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LaunchAsync_WhenAutoSelectedJavaIsTooOld_FailsWithJavaRequirement()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        var javaProvider = new FakeJavaRuntimeProvider();
        javaProvider.Runtimes.Add(GameFixtures.Java(Path.Combine(temp.Path, "jdk8", "bin", "java"), 8));
        using var launcher = CreateLauncher(javaProvider);

        var result = await launcher.LaunchAsync(CreateRequest(gameDirectory));

        Assert.False(result.Succeeded);
        Assert.Contains("需要 Java 17", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("Java 8", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LaunchAsync_WhenExplicitJavaCannotBeProbed_FailsWithConfiguredPath()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        var javaProvider = new FakeJavaRuntimeProvider { ProbeResult = null };
        var missingJava = Path.Combine(temp.Path, "custom", "java");
        using var launcher = CreateLauncher(javaProvider);

        var result = await launcher.LaunchAsync(CreateRequest(gameDirectory) with { JavaExecutablePath = missingJava });

        Assert.False(result.Succeeded);
        Assert.Contains("无法识别设置中指定的 Java", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(missingJava, Assert.Single(javaProvider.ProbeRequests));
    }

    [Fact]
    public async Task LaunchAsync_WithExplicitJava_ProbesItAndReportsProcessStartFailure()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        var missingJava = Path.Combine(temp.Path, "custom", "missing-java");
        var javaProvider = new FakeJavaRuntimeProvider
        {
            ProbeResult = GameFixtures.Java(missingJava, 17)
        };
        using var launcher = CreateLauncher(javaProvider);
        var progress = new RecordingProgress<LaunchLogEntry>();

        var result = await launcher.LaunchAsync(
            CreateRequest(gameDirectory) with { JavaExecutablePath = missingJava },
            progress);

        Assert.False(result.Succeeded);
        Assert.Equal(missingJava, Assert.Single(javaProvider.ProbeRequests));
        Assert.Contains("游戏启动失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains(progress.Values, entry => entry.Kind == LaunchLogKind.Launcher && entry.Message.Contains("使用 Java 17", StringComparison.Ordinal));
        Assert.Contains(progress.Values, entry => entry.Message.Contains("启动失败", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetInstalledVersionsAsync_WhenCancelled_Throws()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        using var launcher = CreateLauncher(new FakeJavaRuntimeProvider());
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => launcher.GetInstalledVersionsAsync(gameDirectory, cts.Token));
    }

    [Fact]
    public async Task LaunchAsync_WhenClientJarIsMissing_FailsPreflightWithClearMessage()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        File.Delete(Path.Combine(gameDirectory, "versions", "1.20.1", "1.20.1.jar"));
        var javaProvider = new FakeJavaRuntimeProvider();
        javaProvider.Runtimes.Add(GameFixtures.Java(Path.Combine(temp.Path, "jdk17", "bin", "java"), 17));
        using var launcher = CreateLauncher(javaProvider);
        var progress = new RecordingProgress<LaunchLogEntry>();

        var result = await launcher.LaunchAsync(CreateRequest(gameDirectory), progress);

        Assert.False(result.Succeeded);
        Assert.Contains("启动前检查未通过", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("缺少客户端 jar", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("1.20.1.jar", result.ErrorMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("游戏启动失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains(progress.Values, entry => entry.Message.Contains("启动前检查未通过", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LaunchAsync_WhenRequiredLibraryIsMissing_FailsPreflight()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        var versionsDirectory = Path.Combine(gameDirectory, "versions");
        const string json = """
            {
              "id": "1.20.1",
              "type": "release",
              "mainClass": "net.minecraft.client.main.Main",
              "minecraftArguments": "--username Foxes --version 1.20.1",
              "assets": "5",
              "assetIndex": { "id": "5", "url": "https://example.invalid/5.json" },
              "libraries": [
                {
                  "name": "com.example:missing:1.0",
                  "downloads": {
                    "artifact": {
                      "path": "com/example/missing/1.0/missing-1.0.jar",
                      "url": "https://example.invalid/missing-1.0.jar"
                    }
                  }
                }
              ],
              "javaVersion": { "component": "java-runtime-gamma", "majorVersion": 17 }
            }
            """;
        GameFixtures.WriteVersion(versionsDirectory, "1.20.1", json);
        var javaProvider = new FakeJavaRuntimeProvider();
        javaProvider.Runtimes.Add(GameFixtures.Java(Path.Combine(temp.Path, "jdk17", "bin", "java"), 17));
        using var launcher = CreateLauncher(javaProvider);

        var result = await launcher.LaunchAsync(CreateRequest(gameDirectory));

        Assert.False(result.Succeeded);
        Assert.Contains("启动前检查未通过", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("缺少运行库/本地库：com/example/missing/1.0/missing-1.0.jar", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LaunchAsync_WhenLibraryIsFilteredOutForCurrentOs_DoesNotBlockPreflight()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        var versionsDirectory = Path.Combine(gameDirectory, "versions");
        var otherOs = OperatingSystem.IsWindows() ? "osx" : "windows";
        var json = $$"""
            {
              "id": "1.20.1",
              "type": "release",
              "mainClass": "net.minecraft.client.main.Main",
              "minecraftArguments": "--username Foxes --version 1.20.1",
              "assets": "5",
              "assetIndex": { "id": "5", "url": "https://example.invalid/5.json" },
              "libraries": [
                {
                  "name": "com.example:other-os:1.0",
                  "rules": [ { "action": "allow", "os": { "name": "{{otherOs}}" } } ],
                  "downloads": {
                    "artifact": {
                      "path": "com/example/other-os/1.0/other-os-1.0.jar",
                      "url": "https://example.invalid/other-os-1.0.jar"
                    }
                  }
                }
              ],
              "javaVersion": { "component": "java-runtime-gamma", "majorVersion": 17 }
            }
            """;
        GameFixtures.WriteVersion(versionsDirectory, "1.20.1", json);
        var missingJava = Path.Combine(temp.Path, "custom", "missing-java");
        var javaProvider = new FakeJavaRuntimeProvider { ProbeResult = GameFixtures.Java(missingJava, 17) };
        using var launcher = CreateLauncher(javaProvider);
        var progress = new RecordingProgress<LaunchLogEntry>();

        var result = await launcher.LaunchAsync(
            CreateRequest(gameDirectory) with { JavaExecutablePath = missingJava },
            progress);

        Assert.False(result.Succeeded);
        Assert.DoesNotContain("启动前检查未通过", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("游戏启动失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains(progress.Values, entry => entry.Message.Contains("使用 Java 17", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LaunchAsync_WithInstanceDataAndIsolationDisabled_WarnsButContinues()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        var versionDirectory = Path.Combine(gameDirectory, "versions", "1.20.1");
        Directory.CreateDirectory(Path.Combine(versionDirectory, "mods"));
        var missingJava = Path.Combine(temp.Path, "custom", "missing-java");
        var javaProvider = new FakeJavaRuntimeProvider { ProbeResult = GameFixtures.Java(missingJava, 17) };
        using var launcher = CreateLauncher(javaProvider);
        var progress = new RecordingProgress<LaunchLogEntry>();
        var request = CreateRequest(gameDirectory) with
        {
            JavaExecutablePath = missingJava,
            VersionIsolationMode = VersionIsolationMode.Never
        };

        var result = await launcher.LaunchAsync(request, progress);

        Assert.False(result.Succeeded);
        Assert.DoesNotContain("启动前检查未通过", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("游戏启动失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains(progress.Values, entry => entry.Kind == LaunchLogKind.Launcher && entry.Message.Contains("启动前检查：", StringComparison.Ordinal) && entry.Message.Contains("实例数据", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LaunchAsync_WhenAssetIndexIsMissing_WarnsButContinues()
    {
        using var temp = new TempDirectory();
        var gameDirectory = GameFixtures.CreateGame(temp);
        File.Delete(Path.Combine(gameDirectory, "assets", "indexes", "5.json"));
        var missingJava = Path.Combine(temp.Path, "custom", "missing-java");
        var javaProvider = new FakeJavaRuntimeProvider { ProbeResult = GameFixtures.Java(missingJava, 17) };
        using var launcher = CreateLauncher(javaProvider);
        var progress = new RecordingProgress<LaunchLogEntry>();

        var result = await launcher.LaunchAsync(
            CreateRequest(gameDirectory) with { JavaExecutablePath = missingJava },
            progress);

        Assert.False(result.Succeeded);
        Assert.DoesNotContain("启动前检查未通过", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("游戏启动失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains(progress.Values, entry => entry.Message.Contains("资源索引", StringComparison.Ordinal));
    }

    private static ProjBobcatGameLauncher CreateLauncher(FakeJavaRuntimeProvider javaProvider) =>
        new(javaProvider, NullLogger<ProjBobcatGameLauncher>.Instance);

    private static LaunchRequest CreateRequest(string gameDirectory) => new()
    {
        GameDirectory = gameDirectory,
        VersionId = "1.20.1",
        JavaExecutablePath = null,
        PlayerName = "Foxes",
        MinMemoryMb = 512,
        MaxMemoryMb = 4096
    };
}
