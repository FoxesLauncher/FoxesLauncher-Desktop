using System.Text.Json;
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
    [Fact]
    public async Task RenameVersionAsync_RenamesDirectoryRewritesJsonAndKeepsInstanceFiles()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versions = Path.Combine(game, "versions");
        var oldDir = Path.Combine(versions, "1.20.1");
        Directory.CreateDirectory(Path.Combine(oldDir, "mods"));
        Directory.CreateDirectory(Path.Combine(oldDir, "config", "nested"));
        Directory.CreateDirectory(Path.Combine(oldDir, "saves", "世界"));
        await File.WriteAllTextAsync(Path.Combine(oldDir, "1.20.1.json"), """
{
  "id": "1.20.1",
  "mainClass": "net.minecraft.client.main.Main",
  "libraries": [ { "name": "com.example:lib:1.0" } ]
}
""");
        await File.WriteAllTextAsync(Path.Combine(oldDir, "mods", "alpha.jar"), "mod-bytes");
        await File.WriteAllTextAsync(Path.Combine(oldDir, "config", "nested", "a.toml"), "cfg");
        await File.WriteAllTextAsync(Path.Combine(oldDir, "saves", "世界", "level.dat"), "level");
        var otherDir = Path.Combine(versions, "1.21.8");
        Directory.CreateDirectory(otherDir);
        await File.WriteAllTextAsync(Path.Combine(otherDir, "1.21.8.json"), "{\"id\":\"1.21.8\"}");
        Directory.CreateDirectory(Path.Combine(game, "libraries"));
        await File.WriteAllTextAsync(Path.Combine(game, "libraries", "keep.lib"), "lib");
        Directory.CreateDirectory(Path.Combine(game, "assets"));
        await File.WriteAllTextAsync(Path.Combine(game, "assets", "keep.asset"), "asset");
        var profiles = Path.Combine(game, "launcher_profiles.json");
        await File.WriteAllTextAsync(profiles, "keep-profiles");
        var service = Create();

        var result = await service.RenameVersionAsync(game, "1.20.1", "  1.20.1-custom  ");

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal("1.20.1", result.OldVersionId);
        Assert.Equal("1.20.1-custom", result.NewVersionId);
        var newDir = Path.Combine(versions, "1.20.1-custom");
        Assert.Equal(newDir, result.VersionDirectory);
        Assert.False(Directory.Exists(oldDir));
        Assert.True(Directory.Exists(newDir));
        Assert.False(File.Exists(Path.Combine(newDir, "1.20.1.json")));
        var newJsonPath = Path.Combine(newDir, "1.20.1-custom.json");
        Assert.True(File.Exists(newJsonPath));
        using (var document = JsonDocument.Parse(await File.ReadAllTextAsync(newJsonPath)))
        {
            Assert.Equal("1.20.1-custom", document.RootElement.GetProperty("id").GetString());
            Assert.Equal("net.minecraft.client.main.Main", document.RootElement.GetProperty("mainClass").GetString());
            Assert.Equal("com.example:lib:1.0", document.RootElement.GetProperty("libraries")[0].GetProperty("name").GetString());
        }
        Assert.Equal("mod-bytes", await File.ReadAllTextAsync(Path.Combine(newDir, "mods", "alpha.jar")));
        Assert.Equal("cfg", await File.ReadAllTextAsync(Path.Combine(newDir, "config", "nested", "a.toml")));
        Assert.Equal("level", await File.ReadAllTextAsync(Path.Combine(newDir, "saves", "世界", "level.dat")));
        Assert.Equal("keep-profiles", await File.ReadAllTextAsync(profiles));
        Assert.Equal("lib", await File.ReadAllTextAsync(Path.Combine(game, "libraries", "keep.lib")));
        Assert.Equal("asset", await File.ReadAllTextAsync(Path.Combine(game, "assets", "keep.asset")));
        Assert.Equal("{\"id\":\"1.21.8\"}", await File.ReadAllTextAsync(Path.Combine(otherDir, "1.21.8.json")));
    }

    [Fact]
    public async Task RenameVersionAsync_ChildInstance_KeepsInheritsFromAndRewritesOnlyId()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versions = Path.Combine(game, "versions");
        var parentDir = Path.Combine(versions, "1.21.8");
        Directory.CreateDirectory(parentDir);
        await File.WriteAllTextAsync(Path.Combine(parentDir, "1.21.8.json"), "{\"id\":\"1.21.8\"}");
        var childDir = Path.Combine(versions, "1.21.8-fabric-0.20.1");
        Directory.CreateDirectory(childDir);
        await File.WriteAllTextAsync(
            Path.Combine(childDir, "1.21.8-fabric-0.20.1.json"),
            "{\"id\":\"1.21.8-fabric-0.20.1\",\"inheritsFrom\":\"1.21.8\",\"mainClass\":\"net.fabricmc.loader.impl.launch.knot.KnotClient\"}");
        var service = Create();

        var result = await service.RenameVersionAsync(game, "1.21.8-fabric-0.20.1", "fabric-custom");

        Assert.True(result.Succeeded, result.ErrorMessage);
        var newDir = Path.Combine(versions, "fabric-custom");
        Assert.True(Directory.Exists(newDir));
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(newDir, "fabric-custom.json")));
        Assert.Equal("fabric-custom", document.RootElement.GetProperty("id").GetString());
        Assert.Equal("1.21.8", document.RootElement.GetProperty("inheritsFrom").GetString());
        Assert.Equal(
            "net.fabricmc.loader.impl.launch.knot.KnotClient",
            document.RootElement.GetProperty("mainClass").GetString());
        Assert.True(File.Exists(Path.Combine(parentDir, "1.21.8.json")));
    }

    [Fact]
    public async Task RenameVersionAsync_WhenAnotherVersionInheritsFromIt_FailsAndKeepsEverything()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versions = Path.Combine(game, "versions");
        var parentDir = Path.Combine(versions, "1.21.8");
        Directory.CreateDirectory(parentDir);
        var parentJson = Path.Combine(parentDir, "1.21.8.json");
        await File.WriteAllTextAsync(parentJson, "{\"id\":\"1.21.8\",\"mainClass\":\"net.minecraft.client.main.Main\"}");
        foreach (var child in new[] { "1.21.8-fabric-0.20.1", "1.21.8-quilt-0.30.2" })
        {
            var childDir = Path.Combine(versions, child);
            Directory.CreateDirectory(childDir);
            await File.WriteAllTextAsync(
                Path.Combine(childDir, child + ".json"),
                $"{{\"id\":\"{child}\",\"inheritsFrom\":\"1.21.8\"}}");
        }
        var service = Create();

        var result = await service.RenameVersionAsync(game, "1.21.8", "1.21.8-custom");

        Assert.False(result.Succeeded);
        Assert.Contains("继承", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("1.21.8-fabric-0.20.1", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("1.21.8-quilt-0.30.2", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(File.Exists(parentJson));
        Assert.Equal("{\"id\":\"1.21.8\",\"mainClass\":\"net.minecraft.client.main.Main\"}", await File.ReadAllTextAsync(parentJson));
        Assert.False(Directory.Exists(Path.Combine(versions, "1.21.8-custom")));
        Assert.True(Directory.Exists(Path.Combine(versions, "1.21.8-fabric-0.20.1")));
        Assert.True(Directory.Exists(Path.Combine(versions, "1.21.8-quilt-0.30.2")));
    }

    [Fact]
    public async Task RenameVersionAsync_WhenTargetExists_FailsAndKeepsBothVersions()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versions = Path.Combine(game, "versions");
        var sourceDir = Path.Combine(versions, "1.20.1");
        Directory.CreateDirectory(sourceDir);
        await File.WriteAllTextAsync(Path.Combine(sourceDir, "1.20.1.json"), "{\"id\":\"1.20.1\"}");
        await File.WriteAllTextAsync(Path.Combine(sourceDir, "keep.txt"), "source");
        var targetDir = Path.Combine(versions, "taken");
        Directory.CreateDirectory(targetDir);
        await File.WriteAllTextAsync(Path.Combine(targetDir, "taken.json"), "{\"id\":\"taken\"}");
        await File.WriteAllTextAsync(Path.Combine(targetDir, "keep.txt"), "target");
        var service = Create();

        var result = await service.RenameVersionAsync(game, "1.20.1", "taken");

        Assert.False(result.Succeeded);
        Assert.Contains("已存在", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(sourceDir, "1.20.1.json")));
        Assert.Equal("source", await File.ReadAllTextAsync(Path.Combine(sourceDir, "keep.txt")));
        Assert.Equal("target", await File.ReadAllTextAsync(Path.Combine(targetDir, "keep.txt")));
        Assert.Equal("{\"id\":\"taken\"}", await File.ReadAllTextAsync(Path.Combine(targetDir, "taken.json")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("..")]
    [InlineData("../escape")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("CON")]
    [InlineData("nul")]
    [InlineData("COM1")]
    [InlineData("new.")]
    [InlineData("a:b")]
    [InlineData("a*b")]
    public async Task RenameVersionAsync_WithInvalidOrReservedNewId_FailsAndRenamesNothing(string newVersionId)
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var sourceDir = Path.Combine(game, "versions", "1.20.1");
        Directory.CreateDirectory(sourceDir);
        await File.WriteAllTextAsync(Path.Combine(sourceDir, "1.20.1.json"), "{\"id\":\"1.20.1\"}");
        var service = Create();

        var result = await service.RenameVersionAsync(game, "1.20.1", newVersionId);

        Assert.False(result.Succeeded);
        Assert.Contains("新版本名无效", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(sourceDir, "1.20.1.json")));
        Assert.Single(Directory.GetDirectories(Path.Combine(game, "versions")));
    }

    [Theory]
    [InlineData("1.20.1")]
    [InlineData("1.20.1 ")]
    public async Task RenameVersionAsync_WithSameName_Fails(string newVersionId)
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var sourceDir = Path.Combine(game, "versions", "1.20.1");
        Directory.CreateDirectory(sourceDir);
        await File.WriteAllTextAsync(Path.Combine(sourceDir, "1.20.1.json"), "{\"id\":\"1.20.1\"}");
        var service = Create();

        var result = await service.RenameVersionAsync(game, "1.20.1", newVersionId);

        Assert.False(result.Succeeded);
        Assert.Contains("相同", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(sourceDir, "1.20.1.json")));
    }

    [Fact]
    public async Task RenameVersionAsync_CaseOnlyRename_FailsAsSameName()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var sourceDir = Path.Combine(game, "versions", "Test");
        Directory.CreateDirectory(sourceDir);
        await File.WriteAllTextAsync(Path.Combine(sourceDir, "Test.json"), "{\"id\":\"Test\"}");
        var service = Create();

        var result = await service.RenameVersionAsync(game, "Test", "test");

        Assert.False(result.Succeeded);
        Assert.Contains("相同", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(Directory.Exists(sourceDir));
    }

    [Fact]
    public async Task RenameVersionAsync_WhenSourceMissingOrInvalid_Fails()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(game, "versions"));
        var service = Create();

        var missing = await service.RenameVersionAsync(game, "9.9.9", "custom");
        Assert.False(missing.Succeeded);
        Assert.Contains("未找到版本目录", missing.ErrorMessage, StringComparison.Ordinal);

        var relative = await service.RenameVersionAsync("relative/game", "1.20.1", "custom");
        Assert.False(relative.Succeeded);

        var unsafeOld = await service.RenameVersionAsync(game, "../outside", "custom");
        Assert.False(unsafeOld.Succeeded);
        Assert.Contains("无效", unsafeOld.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameVersionAsync_WhenVersionJsonMissing_FailsAndRenamesNothing()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var sourceDir = Path.Combine(game, "versions", "1.20.1");
        Directory.CreateDirectory(Path.Combine(sourceDir, "mods"));
        await File.WriteAllTextAsync(Path.Combine(sourceDir, "mods", "a.jar"), "a");
        var service = Create();

        var result = await service.RenameVersionAsync(game, "1.20.1", "custom");

        Assert.False(result.Succeeded);
        Assert.Contains("未找到版本 JSON", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(Directory.Exists(sourceDir));
        Assert.False(Directory.Exists(Path.Combine(game, "versions", "custom")));
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("[]")]
    [InlineData("null")]
    public async Task RenameVersionAsync_WhenVersionJsonCorruptOrNotObject_FailsAndRenamesNothing(string json)
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var sourceDir = Path.Combine(game, "versions", "1.20.1");
        Directory.CreateDirectory(sourceDir);
        await File.WriteAllTextAsync(Path.Combine(sourceDir, "1.20.1.json"), json);
        var service = Create();

        var result = await service.RenameVersionAsync(game, "1.20.1", "custom");

        Assert.False(result.Succeeded);
        Assert.Contains("版本 JSON", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(Directory.Exists(sourceDir));
        Assert.Equal(json, await File.ReadAllTextAsync(Path.Combine(sourceDir, "1.20.1.json")));
        Assert.False(Directory.Exists(Path.Combine(game, "versions", "custom")));
    }

}
