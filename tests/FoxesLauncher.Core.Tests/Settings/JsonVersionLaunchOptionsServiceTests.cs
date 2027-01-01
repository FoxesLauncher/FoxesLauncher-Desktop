using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Core.Tests.Settings;

public sealed class JsonVersionLaunchOptionsServiceTests
{
    private static JsonVersionLaunchOptionsService CreateService(TestAppPaths paths) =>
        new(paths, NullLogger<JsonVersionLaunchOptionsService>.Instance);

    private static VersionLaunchOptions Options(int minMemoryMb = 1536, int maxMemoryMb = 2560) => new()
    {
        MinMemoryMb = minMemoryMb,
        MaxMemoryMb = maxMemoryMb,
        WindowWidth = 1024,
        WindowHeight = 576,
        GcMode = GameGcMode.Parallel,
        AdditionalJvmArguments = "-Dfoxes.test=1"
    };

    [Fact]
    public async Task LoadAsync_WhenFileMissing_ReturnsEmptyWithoutCreatingFile()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);

        var loaded = await service.LoadAsync();

        Assert.Empty(loaded);
        Assert.False(File.Exists(service.FilePath));
        Assert.EndsWith(Path.Combine("config", "version-launch-options.json"), service.FilePath);
    }

    [Fact]
    public async Task SaveAsync_ThenNewServiceLoads_RoundTripsAllValues()
    {
        using var paths = new TestAppPaths();
        using (var service = CreateService(paths))
        {
            await service.SaveAsync("1.21.8-Fabric-0.20.1", Options() with { AdditionalJvmArguments = "  -Dfoxes.test=1  " });
            Assert.True(File.Exists(service.FilePath));
        }

        var json = await File.ReadAllTextAsync(Path.Combine(paths.ConfigDirectory, JsonVersionLaunchOptionsService.FileName));
        Assert.Contains("\"versions\"", json);
        Assert.Contains("\"1.21.8-Fabric-0.20.1\"", json);
        Assert.Contains("\"minMemoryMb\": 1536", json);
        Assert.Contains("\"maxMemoryMb\": 2560", json);
        Assert.Contains("\"windowWidth\": 1024", json);
        Assert.Contains("\"windowHeight\": 576", json);
        Assert.Contains("\"gcMode\": \"parallel\"", json);
        Assert.Contains("\"additionalJvmArguments\": \"-Dfoxes.test=1\"", json);

        using var reloaded = CreateService(paths);
        var loaded = await reloaded.LoadAsync();
        var options = Assert.Single(loaded).Value;
        Assert.Equal("1.21.8-Fabric-0.20.1", Assert.Single(loaded).Key);
        Assert.Equal(1536, options.MinMemoryMb);
        Assert.Equal(2560, options.MaxMemoryMb);
        Assert.Equal(1024, options.WindowWidth);
        Assert.Equal(576, options.WindowHeight);
        Assert.Equal(GameGcMode.Parallel, options.GcMode);
        Assert.Equal("-Dfoxes.test=1", options.AdditionalJvmArguments);
        // 查找不区分大小写，与本地目录/版本 ID 的比较方式一致。
        Assert.True(loaded.ContainsKey("1.21.8-fabric-0.20.1"));
        Assert.True(loaded.ContainsKey("1.21.8-FABRIC-0.20.1"));
    }

    [Fact]
    public async Task SaveAsync_WithFullscreen_RoundTripsAndDefaultsToFalseWhenMissing()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);

        await service.SaveAsync("1.21.8", Options() with { LaunchFullscreen = true });
        await service.SaveAsync("1.20.1", Options());

        var json = await File.ReadAllTextAsync(service.FilePath);
        Assert.Contains("\"launchFullscreen\": true", json);
        Assert.Contains("\"launchFullscreen\": false", json);

        using var reloaded = CreateService(paths);
        var loaded = await reloaded.LoadAsync();
        Assert.True(loaded["1.21.8"].LaunchFullscreen);
        Assert.False(loaded["1.20.1"].LaunchFullscreen);

        // 旧文件缺少 launchFullscreen 时按 false 处理。
        await File.WriteAllTextAsync(service.FilePath, """
            { "versions": { "1.19.2": { "minMemoryMb": 1024, "maxMemoryMb": 2048 } } }
            """);
        using var legacyService = CreateService(paths);
        var legacy = await legacyService.LoadAsync();
        Assert.False(legacy["1.19.2"].LaunchFullscreen);
        Assert.Equal(1024, legacy["1.19.2"].MinMemoryMb);
    }

    [Fact]
    public async Task SaveAsync_ForMultipleVersions_KeepsOthersAndOverwritesSameVersion()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);

        await service.SaveAsync("1.21.8", Options(1024, 2048));
        await service.SaveAsync("1.20.1", Options(2048, 4096));
        await service.SaveAsync("1.21.8", Options(3072, 6144) with { WindowWidth = 0, WindowHeight = 0, GcMode = GameGcMode.Zgc });

        using var reloaded = CreateService(paths);
        var loaded = await reloaded.LoadAsync();

        Assert.Equal(2, loaded.Count);
        Assert.Equal(3072, loaded["1.21.8"].MinMemoryMb);
        Assert.Equal(6144, loaded["1.21.8"].MaxMemoryMb);
        Assert.Equal(0, loaded["1.21.8"].WindowWidth);
        Assert.Equal(GameGcMode.Zgc, loaded["1.21.8"].GcMode);
        Assert.Equal(2048, loaded["1.20.1"].MinMemoryMb);
    }

    [Fact]
    public async Task SaveAsync_WithInvalidOptions_ThrowsAndDoesNotWriteFile()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);

        var exception = await Assert.ThrowsAsync<SettingsValidationException>(() =>
            service.SaveAsync("1.21.8", Options() with { MinMemoryMb = 4096, MaxMemoryMb = 2048 }));
        Assert.Contains(exception.Errors, error => error.Contains("最小内存不能大于最大内存", StringComparison.Ordinal));

        var windowException = await Assert.ThrowsAsync<SettingsValidationException>(() =>
            service.SaveAsync("1.21.8", Options() with { WindowWidth = 1024, WindowHeight = 0 }));
        Assert.Contains(windowException.Errors, error => error.Contains("窗口", StringComparison.Ordinal));

        var jvmException = await Assert.ThrowsAsync<SettingsValidationException>(() =>
            service.SaveAsync("1.21.8", Options() with { AdditionalJvmArguments = "-Xmx2G" }));
        Assert.Contains(jvmException.Errors, error => error.Contains("内存", StringComparison.Ordinal));

        Assert.False(File.Exists(service.FilePath));
        Assert.Empty(await service.LoadAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("../evil")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("..")]
    [InlineData(" 1.21.8 ")]
    public async Task SaveAsync_WithInvalidVersionId_ThrowsArgumentException(string versionId)
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);

        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(versionId, Options()));
        await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteAsync(versionId));
        Assert.False(File.Exists(service.FilePath));
    }

    [Fact]
    public async Task DeleteAsync_WhenOverrideExists_RemovesOnlyThatVersion()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);
        await service.SaveAsync("1.21.8", Options());
        await service.SaveAsync("1.20.1", Options());

        Assert.True(await service.DeleteAsync("1.21.8"));
        Assert.False(await service.DeleteAsync("1.21.8"));
        Assert.False(await service.DeleteAsync("missing"));

        using var reloaded = CreateService(paths);
        var loaded = await reloaded.LoadAsync();
        var remaining = Assert.Single(loaded);
        Assert.Equal("1.20.1", remaining.Key);
    }

    [Fact]
    public async Task DeleteAsync_WhenLastOverrideRemoved_WritesEmptyVersionsObject()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);
        await service.SaveAsync("1.21.8", Options());

        Assert.True(await service.DeleteAsync("1.21.8"));

        var json = await File.ReadAllTextAsync(service.FilePath);
        Assert.Contains("\"versions\": {}", json);
        Assert.Empty(await service.LoadAsync());
    }

    [Fact]
    public async Task LoadAsync_WhenFileCorrupt_ReturnsEmptyAndLaterSaveRecovers()
    {
        using var paths = new TestAppPaths();
        Directory.CreateDirectory(paths.ConfigDirectory);
        using var service = CreateService(paths);
        await File.WriteAllTextAsync(service.FilePath, "{ not valid json");

        Assert.Empty(await service.LoadAsync());
        Assert.True(await service.DeleteAsync("1.21.8") is false);

        await service.SaveAsync("1.21.8", Options());
        var loaded = await service.LoadAsync();
        Assert.Equal(1536, Assert.Single(loaded).Value.MinMemoryMb);
    }

    [Fact]
    public async Task LoadAsync_WithInvalidEntries_IgnoresThemAndKeepsValidOnes()
    {
        using var paths = new TestAppPaths();
        Directory.CreateDirectory(paths.ConfigDirectory);
        using var service = CreateService(paths);
        await File.WriteAllTextAsync(service.FilePath, """
            {
              "versions": {
                "1.21.8": { "minMemoryMb": 1536, "maxMemoryMb": 2560, "gcMode": "zgc", "additionalJvmArguments": "-Dfoxes.ok=1" },
                "1.20.1": { "minMemoryMb": 4096, "maxMemoryMb": 2048 },
                "bad-window": { "minMemoryMb": 1024, "maxMemoryMb": 2048, "windowWidth": 1024, "windowHeight": 0 },
                "../evil": { "minMemoryMb": 1024, "maxMemoryMb": 2048 },
                "broken": null
              }
            }
            """);

        var loaded = await service.LoadAsync();

        var entry = Assert.Single(loaded);
        Assert.Equal("1.21.8", entry.Key);
        Assert.Equal(1536, entry.Value.MinMemoryMb);
        Assert.Equal(GameGcMode.Zgc, entry.Value.GcMode);
        Assert.Equal("-Dfoxes.ok=1", entry.Value.AdditionalJvmArguments);
    }

    [Fact]
    public async Task LoadAsync_WithEmptyObjectOrBlankFile_ReturnsEmpty()
    {
        using var paths = new TestAppPaths();
        Directory.CreateDirectory(paths.ConfigDirectory);
        using var service = CreateService(paths);

        await File.WriteAllTextAsync(service.FilePath, "{}");
        Assert.Empty(await service.LoadAsync());

        await File.WriteAllTextAsync(service.FilePath, "   ");
        Assert.Empty(await service.LoadAsync());
    }
}
