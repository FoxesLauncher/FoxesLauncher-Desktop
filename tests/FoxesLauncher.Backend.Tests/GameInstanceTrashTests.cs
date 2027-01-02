using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class GameInstanceTrashTests
{
    private static GameInstanceService Create() => new(NullLogger<GameInstanceService>.Instance);

    private static string CreateVersion(string game, string versionId, params (string RelativePath, string Content)[] files)
    {
        var versionDir = Path.Combine(game, "versions", versionId);
        Directory.CreateDirectory(versionDir);
        if (files.Length == 0)
            files = [($"{versionId}.json", $"{{\"id\":\"{versionId}\"}}")];
        foreach (var (relativePath, content) in files)
        {
            var path = Path.Combine(versionDir, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        return versionDir;
    }

    private static string CreateTrashEntry(string game, string entryName, string versionId, params (string RelativePath, string Content)[] files)
    {
        var entryDir = Path.Combine(game, "trash", entryName);
        var versionDir = Path.Combine(entryDir, versionId);
        Directory.CreateDirectory(versionDir);
        foreach (var (relativePath, content) in files)
        {
            var path = Path.Combine(versionDir, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        return entryDir;
    }

    [Fact]
    public async Task TrashVersionAsync_MovesVersionIntoTrashAndPreservesFiles()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versionId = "1.21.8-fabric-0.20.1";
        var json = $"{{\"id\":\"{versionId}\",\"inheritsFrom\":\"1.21.8\"}}";
        var versionDir = CreateVersion(game, versionId,
            ($"{versionId}.json", json),
            ("mods/alpha.jar", "mod"),
            ("config/nested/a.toml", "cfg"),
            ("saves/world/level.dat", "level"));
        var otherDir = CreateVersion(game, "1.21.8");
        Directory.CreateDirectory(Path.Combine(game, "assets"));
        await File.WriteAllTextAsync(Path.Combine(game, "assets", "keep.txt"), "asset");
        Directory.CreateDirectory(Path.Combine(game, "libraries"));
        await File.WriteAllTextAsync(Path.Combine(game, "libraries", "keep.lib"), "lib");
        var profiles = Path.Combine(game, "launcher_profiles.json");
        await File.WriteAllTextAsync(profiles, "keep-profiles");
        var service = Create();

        var result = await service.TrashVersionAsync(game, versionId);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(versionId, result.VersionId);
        Assert.NotNull(result.EntryName);
        Assert.StartsWith(versionId + "-", result.EntryName, StringComparison.Ordinal);
        var trashEntry = Path.Combine(game, "trash", result.EntryName!);
        Assert.Equal(trashEntry, result.TrashDirectory);
        Assert.False(Directory.Exists(versionDir));
        var trashedVersion = Path.Combine(trashEntry, versionId);
        Assert.True(File.Exists(Path.Combine(trashedVersion, $"{versionId}.json")));
        Assert.Equal("mod", await File.ReadAllTextAsync(Path.Combine(trashedVersion, "mods", "alpha.jar")));
        Assert.Equal("cfg", await File.ReadAllTextAsync(Path.Combine(trashedVersion, "config", "nested", "a.toml")));
        Assert.Equal("level", await File.ReadAllTextAsync(Path.Combine(trashedVersion, "saves", "world", "level.dat")));
        Assert.Equal(4, result.FileCount);
        Assert.Equal(json.Length + 3 + 3 + 5, result.TotalBytes);
        Assert.True(Directory.Exists(otherDir));
        Assert.Equal("asset", await File.ReadAllTextAsync(Path.Combine(game, "assets", "keep.txt")));
        Assert.Equal("lib", await File.ReadAllTextAsync(Path.Combine(game, "libraries", "keep.lib")));
        Assert.Equal("keep-profiles", await File.ReadAllTextAsync(profiles));
    }

    [Fact]
    public async Task ListTrashAsync_ReturnsEntriesNewestFirstWithSizesAndTimes()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var older = CreateTrashEntry(game, "1.20.1-20270101-100000", "1.20.1", ("1.20.1.json", "{}"), ("a.txt", "aa"));
        var newer = CreateTrashEntry(game, "1.21.8-20270102-110000", "1.21.8", ("1.21.8.json", "{}"), ("mods/b.jar", "bbb"));
        var olderTime = new DateTime(2027, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var newerTime = new DateTime(2027, 1, 2, 11, 0, 0, DateTimeKind.Utc);
        Directory.SetLastWriteTimeUtc(older, olderTime);
        Directory.SetLastWriteTimeUtc(newer, newerTime);
        var service = Create();

        var entries = await service.ListTrashAsync(game);

        Assert.Equal(2, entries.Count);
        Assert.Equal("1.21.8-20270102-110000", entries[0].EntryName);
        Assert.Equal("1.21.8", entries[0].VersionId);
        Assert.Equal(newer, entries[0].TrashDirectory);
        Assert.Equal(2, entries[0].FileCount);
        Assert.Equal(5, entries[0].SizeBytes);
        Assert.Equal(new DateTimeOffset(newerTime), entries[0].TrashedAt);
        Assert.Equal("1.20.1-20270101-100000", entries[1].EntryName);
        Assert.Equal("1.20.1", entries[1].VersionId);
        Assert.Equal(2, entries[1].FileCount);
        Assert.Equal(4, entries[1].SizeBytes);
    }

    [Fact]
    public async Task ListTrashAsync_SkipsInvalidEntriesAndReturnsEmptyWhenMissing()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        CreateTrashEntry(game, "valid-20270101-100000", "Valid", ("a.txt", "a"));
        Directory.CreateDirectory(Path.Combine(game, "trash", "empty-20270101-100000"));
        CreateTrashEntry(game, "multi-20270101-100000", "First", ("a.txt", "a"));
        CreateTrashEntry(game, "multi-20270101-100000", "Second", ("b.txt", "b"));
        await File.WriteAllTextAsync(Path.Combine(game, "trash", "stray.txt"), "stray");
        var service = Create();

        var entries = await service.ListTrashAsync(game);

        var entry = Assert.Single(entries);
        Assert.Equal("valid-20270101-100000", entry.EntryName);
        Assert.Equal("Valid", entry.VersionId);

        Assert.Empty(await service.ListTrashAsync(Path.Combine(temp.Path, "missing")));
        Assert.Empty(await service.ListTrashAsync("relative/game"));

        var game2 = Path.Combine(temp.Path, "game2");
        Directory.CreateDirectory(game2);
        await File.WriteAllTextAsync(Path.Combine(game2, "trash"), "file");
        Assert.Empty(await service.ListTrashAsync(game2));
    }

    [Fact]
    public async Task RestoreTrashAsync_MovesVersionBackAndRemovesEmptyEntry()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versionId = "1.21.8-fabric-0.20.1";
        var json = $"{{\"id\":\"{versionId}\",\"inheritsFrom\":\"1.21.8\"}}";
        CreateVersion(game, versionId, ($"{versionId}.json", json), ("mods/a.jar", "mod"), ("config/a.toml", "cfg"));
        var service = Create();
        var trashed = await service.TrashVersionAsync(game, versionId);
        Assert.True(trashed.Succeeded, trashed.ErrorMessage);

        var result = await service.RestoreTrashAsync(game, trashed.EntryName!);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(versionId, result.VersionId);
        Assert.Equal(3, result.FileCount);
        Assert.Equal(json.Length + 3 + 3, result.TotalBytes);
        var restored = Path.Combine(game, "versions", versionId);
        Assert.Equal(json, await File.ReadAllTextAsync(Path.Combine(restored, $"{versionId}.json")));
        Assert.Equal("mod", await File.ReadAllTextAsync(Path.Combine(restored, "mods", "a.jar")));
        Assert.Equal("cfg", await File.ReadAllTextAsync(Path.Combine(restored, "config", "a.toml")));
        Assert.False(Directory.Exists(trashed.TrashDirectory!));
        Assert.Empty(await service.ListTrashAsync(game));

        var again = await service.RestoreTrashAsync(game, trashed.EntryName!);
        Assert.False(again.Succeeded);
        Assert.Contains("未找到回收站条目", again.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RestoreTrashAsync_WhenTargetExists_FailsAndKeepsTrashAndTarget()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var entryDir = CreateTrashEntry(game, "1.20.1-20270101-100000", "1.20.1", ("a.txt", "trashed"));
        var targetDir = CreateVersion(game, "1.20.1", ("a.txt", "installed"));
        var service = Create();

        var result = await service.RestoreTrashAsync(game, "1.20.1-20270101-100000");

        Assert.False(result.Succeeded);
        Assert.Contains("已存在", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(entryDir, "1.20.1", "a.txt")));
        Assert.Equal("trashed", await File.ReadAllTextAsync(Path.Combine(entryDir, "1.20.1", "a.txt")));
        Assert.Equal("installed", await File.ReadAllTextAsync(Path.Combine(targetDir, "a.txt")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../escape")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("CON")]
    public async Task RestoreTrashAsync_WithInvalidEntryName_Fails(string entryName)
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        CreateTrashEntry(game, "valid-20270101-100000", "Valid", ("a.txt", "a"));
        var service = Create();

        var result = await service.RestoreTrashAsync(game, entryName);

        Assert.False(result.Succeeded);
        Assert.Contains("名称无效", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(Directory.Exists(Path.Combine(game, "trash", "valid-20270101-100000")));
    }

    [Fact]
    public async Task RestoreTrashAsync_WhenEntryMalformedOrMissing_Fails()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var service = Create();

        var missing = await service.RestoreTrashAsync(game, "nope-20270101-100000");
        Assert.False(missing.Succeeded);
        Assert.Contains("未找到回收站条目", missing.ErrorMessage, StringComparison.Ordinal);

        Directory.CreateDirectory(Path.Combine(game, "trash", "empty-20270101-100000"));
        var empty = await service.RestoreTrashAsync(game, "empty-20270101-100000");
        Assert.False(empty.Succeeded);
        Assert.Contains("未找到版本目录", empty.ErrorMessage, StringComparison.Ordinal);

        CreateTrashEntry(game, "multi-20270101-100000", "First", ("a.txt", "a"));
        CreateTrashEntry(game, "multi-20270101-100000", "Second", ("b.txt", "b"));
        var multi = await service.RestoreTrashAsync(game, "multi-20270101-100000");
        Assert.False(multi.Succeeded);
        Assert.Contains("多个版本目录", multi.ErrorMessage, StringComparison.Ordinal);
        Assert.True(Directory.Exists(Path.Combine(game, "trash", "multi-20270101-100000", "First")));
    }

    [Fact]
    public async Task DeleteTrashEntryAsync_DeletesOnlyRequestedEntry()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var first = CreateTrashEntry(game, "1.20.1-20270101-100000", "1.20.1", ("a.txt", "a"));
        var second = CreateTrashEntry(game, "1.21.8-20270102-110000", "1.21.8", ("b.txt", "b"));
        var installed = CreateVersion(game, "1.21.8");
        var service = Create();

        var result = await service.DeleteTrashEntryAsync(game, "1.20.1-20270101-100000");

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(first, result.DeletedPath);
        Assert.False(Directory.Exists(first));
        Assert.True(File.Exists(Path.Combine(second, "1.21.8", "b.txt")));
        Assert.True(File.Exists(Path.Combine(installed, "1.21.8.json")));

        var missing = await service.DeleteTrashEntryAsync(game, "1.20.1-20270101-100000");
        Assert.False(missing.Succeeded);
        Assert.Contains("未找到回收站条目", missing.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeleteTrashEntryAsync_WithInvalidEntryName_Fails()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var entry = CreateTrashEntry(game, "valid-20270101-100000", "Valid", ("a.txt", "a"));
        var service = Create();

        foreach (var bad in new[] { "", "..", "../escape", "a/b", "a\\b" })
        {
            var result = await service.DeleteTrashEntryAsync(game, bad);
            Assert.False(result.Succeeded);
            Assert.Contains("名称无效", result.ErrorMessage, StringComparison.Ordinal);
        }

        Assert.True(Directory.Exists(entry));
    }

    [Fact]
    public async Task TrashVersionAsync_WhenVersionMissingOrInvalidOrTrashIsFile_Fails()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        CreateVersion(game, "1.20.1");
        var service = Create();

        var missing = await service.TrashVersionAsync(game, "9.9.9");
        Assert.False(missing.Succeeded);
        Assert.Contains("未找到版本目录", missing.ErrorMessage, StringComparison.Ordinal);

        var unsafeId = await service.TrashVersionAsync(game, "../outside");
        Assert.False(unsafeId.Succeeded);
        Assert.Contains("无效", unsafeId.ErrorMessage, StringComparison.Ordinal);

        var relative = await service.TrashVersionAsync("relative/game", "1.20.1");
        Assert.False(relative.Succeeded);

        var game2 = Path.Combine(temp.Path, "game2");
        CreateVersion(game2, "1.20.1");
        await File.WriteAllTextAsync(Path.Combine(game2, "trash"), "file");
        var trashIsFile = await service.TrashVersionAsync(game2, "1.20.1");
        Assert.False(trashIsFile.Succeeded);
        Assert.Contains("trash 路径不是目录", trashIsFile.ErrorMessage, StringComparison.Ordinal);
        Assert.True(Directory.Exists(Path.Combine(game2, "versions", "1.20.1")));
    }

    [Fact]
    public async Task TrashAndRestore_RoundTripTwice_UsesDistinctEntryNamesOrCleansUp()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versionId = "1.20.1";
        CreateVersion(game, versionId, ($"{versionId}.json", "{\"id\":\"1.20.1\"}"));
        var service = Create();
        var first = await service.TrashVersionAsync(game, versionId);
        Assert.True(first.Succeeded, first.ErrorMessage);
        var restored = await service.RestoreTrashAsync(game, first.EntryName!);
        Assert.True(restored.Succeeded, restored.ErrorMessage);

        var second = await service.TrashVersionAsync(game, versionId);
        Assert.True(second.Succeeded, second.ErrorMessage);
        Assert.False(Directory.Exists(Path.Combine(game, "versions", versionId)));
        Assert.True(Directory.Exists(Path.Combine(game, "trash", second.EntryName!, versionId)));
        var entries = await service.ListTrashAsync(game);
        Assert.Single(entries);
        Assert.Equal(versionId, entries[0].VersionId);
    }
}
