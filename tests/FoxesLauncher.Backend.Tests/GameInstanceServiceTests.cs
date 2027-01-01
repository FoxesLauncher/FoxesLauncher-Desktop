using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class GameInstanceServiceTests
{
    private static GameInstanceService Create() => new(NullLogger<GameInstanceService>.Instance);

    [Fact]
    public async Task CountModsAsync_CountsTopLevelJarFilesOnly()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var mods = Path.Combine(game, "versions", "1.20.1", "mods");
        Directory.CreateDirectory(mods);
        await File.WriteAllTextAsync(Path.Combine(mods, "a.jar"), "a");
        await File.WriteAllTextAsync(Path.Combine(mods, "b.jar"), "b");
        await File.WriteAllTextAsync(Path.Combine(mods, "readme.txt"), "c");
        Directory.CreateDirectory(Path.Combine(mods, "nested"));
        await File.WriteAllTextAsync(Path.Combine(mods, "nested", "c.jar"), "c");
        var service = Create();

        var count = await service.CountModsAsync(game, "1.20.1");

        Assert.Equal(2, count);
    }

    [Fact]
    public async Task CountModsAsync_WhenNoModsDirectoryOrInvalidId_ReturnsZero()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(game, "versions", "1.20.1"));
        var service = Create();

        Assert.Equal(0, await service.CountModsAsync(game, "1.20.1"));
        Assert.Equal(0, await service.CountModsAsync(game, "../outside"));
        Assert.Equal(0, await service.CountModsAsync(game, "missing"));
        Assert.Equal(0, await service.CountModsAsync("relative/game", "1.20.1"));
    }

    [Fact]
    public async Task DeleteVersionAsync_DeletesOnlyTheRequestedVersionDirectory()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versionDir = Path.Combine(game, "versions", "1.20.1");
        Directory.CreateDirectory(Path.Combine(versionDir, "mods"));
        Directory.CreateDirectory(Path.Combine(versionDir, "saves", "world"));
        Directory.CreateDirectory(Path.Combine(versionDir, "config"));
        await File.WriteAllTextAsync(Path.Combine(versionDir, "mods", "a.jar"), "a");
        await File.WriteAllTextAsync(Path.Combine(versionDir, "saves", "world", "level.dat"), "level");
        await File.WriteAllTextAsync(Path.Combine(versionDir, "config", "settings.toml"), "config");
        await File.WriteAllTextAsync(Path.Combine(versionDir, "1.20.1.json"), "{}");

        var otherDir = Path.Combine(game, "versions", "other");
        Directory.CreateDirectory(otherDir);
        var otherJson = Path.Combine(otherDir, "other.json");
        await File.WriteAllTextAsync(otherJson, "keep-other");
        Directory.CreateDirectory(Path.Combine(game, "assets"));
        var assetFile = Path.Combine(game, "assets", "keep.txt");
        await File.WriteAllTextAsync(assetFile, "keep-asset");
        var profiles = Path.Combine(game, "launcher_profiles.json");
        await File.WriteAllTextAsync(profiles, "keep-profiles");
        var service = Create();

        var result = await service.DeleteVersionAsync(game, "1.20.1");

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(versionDir, result.DeletedPath);
        Assert.False(Directory.Exists(versionDir));
        Assert.True(File.Exists(otherJson));
        Assert.Equal("keep-other", await File.ReadAllTextAsync(otherJson));
        Assert.Equal("keep-asset", await File.ReadAllTextAsync(assetFile));
        Assert.Equal("keep-profiles", await File.ReadAllTextAsync(profiles));
        Assert.True(Directory.Exists(game));
    }

    [Fact]
    public async Task DeleteVersionAsync_WhenVersionMissing_Fails()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(game, "versions"));
        var service = Create();

        var result = await service.DeleteVersionAsync(game, "9.9.9");

        Assert.False(result.Succeeded);
        Assert.Contains("未找到版本目录", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(Directory.Exists(Path.Combine(game, "versions")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../outside")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    public async Task DeleteVersionAsync_WithUnsafeId_FailsAndDeletesNothing(string versionId)
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var outsideDir = Path.Combine(temp.Path, "outside");
        Directory.CreateDirectory(outsideDir);
        await File.WriteAllTextAsync(Path.Combine(outsideDir, "keep.txt"), "keep");
        Directory.CreateDirectory(Path.Combine(game, "versions"));
        var service = Create();

        var result = await service.DeleteVersionAsync(game, versionId);

        Assert.False(result.Succeeded);
        Assert.True(File.Exists(Path.Combine(outsideDir, "keep.txt")));
        Assert.True(Directory.Exists(outsideDir));
    }

    [Fact]
    public async Task DeleteVersionAsync_WithRelativeGameDirectory_Fails()
    {
        var service = Create();

        var result = await service.DeleteVersionAsync("relative/game", "1.20.1");

        Assert.False(result.Succeeded);
        Assert.Contains("无效", result.ErrorMessage, StringComparison.Ordinal);
    }
}
