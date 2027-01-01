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
    [Fact]
    public async Task ListModsAsync_ListsEnabledAndDisabledTopLevelMods()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var mods = Path.Combine(game, "versions", "1.20.1", "mods");
        Directory.CreateDirectory(mods);
        Directory.CreateDirectory(Path.Combine(mods, "nested"));
        await File.WriteAllTextAsync(Path.Combine(mods, "zeta.jar"), "zz");
        await File.WriteAllTextAsync(Path.Combine(mods, "alpha.jar.disabled"), "aaa");
        await File.WriteAllTextAsync(Path.Combine(mods, "readme.txt"), "not a mod");
        await File.WriteAllTextAsync(Path.Combine(mods, "nested", "deep.jar"), "deep");
        var service = Create();

        var result = await service.ListModsAsync(game, "1.20.1");

        Assert.Equal(["alpha", "zeta"], result.Select(mod => mod.DisplayName));
        Assert.Equal(["alpha.jar.disabled", "zeta.jar"], result.Select(mod => mod.FileName));
        Assert.False(result[0].IsEnabled);
        Assert.True(result[1].IsEnabled);
        Assert.Equal(3, result[0].SizeBytes);
        Assert.Equal(2, result[1].SizeBytes);
    }

    [Fact]
    public async Task ListModsAsync_WhenNoModsDirectoryOrInvalidId_ReturnsEmpty()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(game, "versions", "1.20.1"));
        var service = Create();

        Assert.Empty(await service.ListModsAsync(game, "1.20.1"));
        Assert.Empty(await service.ListModsAsync(game, "../outside"));
        Assert.Empty(await service.ListModsAsync("relative/game", "1.20.1"));
    }

    [Fact]
    public async Task SetModEnabledAsync_DisablesAndReEnablesJarWithoutLosingContent()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var mods = Path.Combine(game, "versions", "1.20.1", "mods");
        Directory.CreateDirectory(mods);
        var jar = Path.Combine(mods, "sodium.jar");
        await File.WriteAllTextAsync(jar, "mod-bytes");
        var service = Create();

        var disabled = await service.SetModEnabledAsync(game, "1.20.1", "sodium.jar", enabled: false);

        Assert.True(disabled.Succeeded, disabled.ErrorMessage);
        Assert.Equal("sodium.jar.disabled", disabled.FileName);
        Assert.False(File.Exists(jar));
        var disabledPath = Path.Combine(mods, "sodium.jar.disabled");
        Assert.Equal("mod-bytes", await File.ReadAllTextAsync(disabledPath));
        Assert.Equal(0, await service.CountModsAsync(game, "1.20.1"));
        Assert.Single(await service.ListModsAsync(game, "1.20.1"));

        var enabled = await service.SetModEnabledAsync(game, "1.20.1", "sodium.jar.disabled", enabled: true);

        Assert.True(enabled.Succeeded, enabled.ErrorMessage);
        Assert.Equal("sodium.jar", enabled.FileName);
        Assert.True(File.Exists(jar));
        Assert.False(File.Exists(disabledPath));
        Assert.Equal("mod-bytes", await File.ReadAllTextAsync(jar));
        Assert.Equal(1, await service.CountModsAsync(game, "1.20.1"));
    }

    [Fact]
    public async Task SetModEnabledAsync_WhenTargetAlreadyExists_FailsWithoutOverwriting()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var mods = Path.Combine(game, "versions", "1.20.1", "mods");
        Directory.CreateDirectory(mods);
        await File.WriteAllTextAsync(Path.Combine(mods, "sodium.jar"), "enabled");
        await File.WriteAllTextAsync(Path.Combine(mods, "sodium.jar.disabled"), "disabled");
        var service = Create();

        var result = await service.SetModEnabledAsync(game, "1.20.1", "sodium.jar", enabled: false);

        Assert.False(result.Succeeded);
        Assert.Contains("目标文件已存在", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal("enabled", await File.ReadAllTextAsync(Path.Combine(mods, "sodium.jar")));
        Assert.Equal("disabled", await File.ReadAllTextAsync(Path.Combine(mods, "sodium.jar.disabled")));
    }

    [Fact]
    public async Task SetModEnabledAsync_WhenSourceMissingOrModsDirectoryMissing_Fails()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(game, "versions", "1.20.1"));
        var service = Create();

        var noDirectory = await service.SetModEnabledAsync(game, "1.20.1", "sodium.jar", enabled: false);
        Assert.False(noDirectory.Succeeded);
        Assert.Contains("没有 mods 目录", noDirectory.ErrorMessage, StringComparison.Ordinal);

        Directory.CreateDirectory(Path.Combine(game, "versions", "1.20.1", "mods"));
        var missing = await service.SetModEnabledAsync(game, "1.20.1", "sodium.jar", enabled: false);
        Assert.False(missing.Succeeded);
        Assert.Contains("不存在", missing.ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("..")]
    [InlineData("../escape.jar")]
    [InlineData("sub/a.jar")]
    [InlineData("sub\\a.jar")]
    [InlineData("readme.txt")]
    [InlineData(".jar")]
    [InlineData("a.jar ")]
    public async Task SetModEnabledAsync_WithUnsafeName_FailsAndTouchesNothing(string fileName)
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var mods = Path.Combine(game, "versions", "1.20.1", "mods");
        Directory.CreateDirectory(mods);
        await File.WriteAllTextAsync(Path.Combine(mods, "sodium.jar"), "keep");
        var outside = Path.Combine(temp.Path, "escape.jar");
        await File.WriteAllTextAsync(outside, "outside");
        var service = Create();

        var result = await service.SetModEnabledAsync(game, "1.20.1", fileName, enabled: false);

        Assert.False(result.Succeeded);
        Assert.True(File.Exists(Path.Combine(mods, "sodium.jar")));
        Assert.True(File.Exists(outside));
    }

    [Fact]
    public async Task DeleteModAsync_DeletesOnlyTheRequestedModFile()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versionDir = Path.Combine(game, "versions", "1.20.1");
        var mods = Path.Combine(versionDir, "mods");
        Directory.CreateDirectory(mods);
        await File.WriteAllTextAsync(Path.Combine(mods, "remove.jar"), "remove");
        await File.WriteAllTextAsync(Path.Combine(mods, "keep.jar"), "keep");
        await File.WriteAllTextAsync(Path.Combine(mods, "keep.jar.disabled"), "keep-disabled");
        await File.WriteAllTextAsync(Path.Combine(versionDir, "saves.dat"), "save");
        var service = Create();

        var result = await service.DeleteModAsync(game, "1.20.1", "remove.jar");

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal("remove.jar", result.FileName);
        Assert.False(File.Exists(Path.Combine(mods, "remove.jar")));
        Assert.True(File.Exists(Path.Combine(mods, "keep.jar")));
        Assert.True(File.Exists(Path.Combine(mods, "keep.jar.disabled")));
        Assert.True(File.Exists(Path.Combine(versionDir, "saves.dat")));
    }

    [Fact]
    public async Task DeleteModAsync_CanDeleteDisabledModAndRejectsMissingOrUnsafeNames()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var mods = Path.Combine(game, "versions", "1.20.1", "mods");
        Directory.CreateDirectory(mods);
        await File.WriteAllTextAsync(Path.Combine(mods, "old.jar.disabled"), "old");
        var outside = Path.Combine(temp.Path, "escape.jar");
        await File.WriteAllTextAsync(outside, "outside");
        var service = Create();

        var disabled = await service.DeleteModAsync(game, "1.20.1", "old.jar.disabled");
        Assert.True(disabled.Succeeded, disabled.ErrorMessage);
        Assert.False(File.Exists(Path.Combine(mods, "old.jar.disabled")));

        var missing = await service.DeleteModAsync(game, "1.20.1", "old.jar.disabled");
        Assert.False(missing.Succeeded);
        Assert.Contains("不存在", missing.ErrorMessage, StringComparison.Ordinal);

        foreach (var unsafeName in new[] { "../escape.jar", "sub/a.jar", "readme.txt", ".." })
        {
            var rejected = await service.DeleteModAsync(game, "1.20.1", unsafeName);
            Assert.False(rejected.Succeeded);
            Assert.True(File.Exists(outside));
        }
    }

    [Fact]
    public void TryGetModBaseName_AcceptsOnlyPlainJarNames()
    {
        Assert.True(GameInstanceService.TryGetModBaseName("sodium-fabric-0.7.3.jar", out var baseName));
        Assert.Equal("sodium-fabric-0.7.3", baseName);
        Assert.True(GameInstanceService.TryGetModBaseName("alpha.jar.disabled", out baseName));
        Assert.Equal("alpha", baseName);
        Assert.False(GameInstanceService.TryGetModBaseName("../x.jar", out _));
        Assert.False(GameInstanceService.TryGetModBaseName("x.zip", out _));
    }
}
