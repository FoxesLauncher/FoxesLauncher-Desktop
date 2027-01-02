using System.IO.Compression;
using System.Text;
using System.Text.Json;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class InstanceBackupServiceTests
{
    private const string VersionId = "1.21.8-fabric-0.20.1";

    private static InstanceBackupService Create() => new(NullLogger<InstanceBackupService>.Instance);

    private static string VersionDirectory(string game, string versionId = VersionId) =>
        Path.Combine(game, "versions", versionId);

    private static async Task WriteVersionFileAsync(string game, string versionId, string relativePath, string content)
    {
        var path = Path.Combine(VersionDirectory(game, versionId), relativePath.Replace('/', Path.DirectorySeparatorChar));
        var parent = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);
        await File.WriteAllTextAsync(path, content, new UTF8Encoding(false));
    }

    private static string VersionJson(string id, string minecraftVersion = "1.21.8") =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = id,
            ["inheritsFrom"] = minecraftVersion,
            ["mainClass"] = "net.fabricmc.loader.impl.launch.knot.KnotClient",
            ["libraries"] = new[] { new Dictionary<string, object?> { ["name"] = "net.fabricmc:fabric-loader:0.20.1" } },
            ["type"] = "release"
        });

    private static async Task<string> CreateGameAsync(TempDirectory temp, string versionId = VersionId)
    {
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(game, "versions", versionId));
        await WriteVersionFileAsync(game, versionId, $"{versionId}.json", VersionJson(versionId));
        await WriteVersionFileAsync(game, versionId, "mods/iris-fabric-1.9.6+mc1.21.8.jar", "iris-bytes");
        await WriteVersionFileAsync(game, versionId, "mods/sodium-fabric-0.7.2+mc1.21.8.jar", "sodium-bytes");
        await WriteVersionFileAsync(game, versionId, "config/foxes.toml", "config=1");
        await WriteVersionFileAsync(game, versionId, "config/中文 配置.toml", "name=狐狸");
        await WriteVersionFileAsync(game, versionId, "saves/world/level.dat", "level-data");
        return game;
    }

    private static long SumFileBytes(string directory) =>
        Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Sum(path => new FileInfo(path).Length);

    private static string CreateZip(string path, params (string Name, string Content)[] entries) =>
        CreateZipWithAttributes(path, entries.Select(entry => (entry.Name, entry.Content, (int?)null)).ToArray());

    private static string CreateZipWithAttributes(string path, params (string Name, string Content, int? ExternalAttributes)[] entries)
    {
        var parent = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var (name, content, externalAttributes) in entries)
        {
            var entry = archive.CreateEntry(name);
            if (externalAttributes is { } attributes)
                entry.ExternalAttributes = attributes;
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(content);
        }

        return path;
    }

    [Fact]
    public async Task BackupAsync_CreatesZipUnderBackupsWithAllVersionFiles()
    {
        using var temp = new TempDirectory();
        var game = await CreateGameAsync(temp);
        var service = Create();

        var result = await service.BackupAsync(new InstanceBackupRequest { GameDirectory = game, VersionId = VersionId });

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(6, result.FileCount);
        Assert.Equal(SumFileBytes(VersionDirectory(game)), result.SourceBytes);
        Assert.True(result.ArchiveBytes > 0);
        Assert.Equal(result.ArchiveBytes, new FileInfo(result.BackupFilePath).Length);
        var backupsDirectory = Path.Combine(game, "backups");
        Assert.Equal(backupsDirectory, Path.GetDirectoryName(result.BackupFilePath));
        var fileName = Path.GetFileName(result.BackupFilePath);
        Assert.StartsWith(VersionId + "-", fileName, StringComparison.Ordinal);
        Assert.EndsWith(".zip", fileName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal([result.BackupFilePath], Directory.GetFiles(backupsDirectory, "*.zip"));
        Assert.Empty(Directory.GetFiles(backupsDirectory, "*.part"));

        using var archive = ZipFile.OpenRead(result.BackupFilePath);
        var names = archive.Entries.Select(entry => entry.FullName).OrderBy(name => name, StringComparer.Ordinal).ToList();
        var expected = new[]
        {
            $"{VersionId}/{VersionId}.json",
            $"{VersionId}/mods/iris-fabric-1.9.6+mc1.21.8.jar",
            $"{VersionId}/mods/sodium-fabric-0.7.2+mc1.21.8.jar",
            $"{VersionId}/config/foxes.toml",
            $"{VersionId}/config/中文 配置.toml",
            $"{VersionId}/saves/world/level.dat"
        }.OrderBy(name => name, StringComparer.Ordinal).ToList();
        Assert.Equal(expected, names);

        var jsonEntry = archive.GetEntry($"{VersionId}/{VersionId}.json");
        Assert.NotNull(jsonEntry);
        using var reader = new StreamReader(jsonEntry!.Open(), Encoding.UTF8);
        using var document = JsonDocument.Parse(await reader.ReadToEndAsync());
        Assert.Equal(VersionId, document.RootElement.GetProperty("id").GetString());
        Assert.Equal("1.21.8", document.RootElement.GetProperty("inheritsFrom").GetString());

        var listed = Assert.Single(await service.ListBackupsAsync(game));
        Assert.Equal(result.BackupFilePath, listed.FilePath);
        Assert.Equal(fileName, listed.FileName);
        Assert.Equal(result.ArchiveBytes, listed.SizeBytes);
    }

    [Fact]
    public async Task BackupAsync_TwiceWithinSameSecond_CreatesDistinctBackupFiles()
    {
        using var temp = new TempDirectory();
        var game = await CreateGameAsync(temp);
        var service = Create();

        var first = await service.BackupAsync(new InstanceBackupRequest { GameDirectory = game, VersionId = VersionId });
        var second = await service.BackupAsync(new InstanceBackupRequest { GameDirectory = game, VersionId = VersionId });

        Assert.True(first.Succeeded, first.ErrorMessage);
        Assert.True(second.Succeeded, second.ErrorMessage);
        Assert.NotEqual(first.BackupFilePath, second.BackupFilePath);
        Assert.True(File.Exists(first.BackupFilePath));
        Assert.True(File.Exists(second.BackupFilePath));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(game, "backups"), "*.zip").Length);
        Assert.Equal(2, (await service.ListBackupsAsync(game)).Count);
    }

    [Fact]
    public async Task BackupAsync_WhenVersionMissingOrIdsInvalid_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(game, "versions"));
        var service = Create();

        var missing = await service.BackupAsync(new InstanceBackupRequest { GameDirectory = game, VersionId = VersionId });
        var relativeGame = await service.BackupAsync(new InstanceBackupRequest { GameDirectory = "relative/game", VersionId = VersionId });
        var unsafeVersionId = await service.BackupAsync(new InstanceBackupRequest { GameDirectory = game, VersionId = "../bad" });

        Assert.False(missing.Succeeded);
        Assert.Contains("未找到版本目录", missing.ErrorMessage, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(game, "backups")));
        Assert.False(relativeGame.Succeeded);
        Assert.Contains("游戏目录或版本 ID 无效", relativeGame.ErrorMessage, StringComparison.Ordinal);
        Assert.False(unsafeVersionId.Succeeded);
        Assert.Contains("游戏目录或版本 ID 无效", unsafeVersionId.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BackupAsync_WhenBackupsPathIsAFile_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = await CreateGameAsync(temp);
        var backupsPath = Path.Combine(game, "backups");
        await File.WriteAllTextAsync(backupsPath, "not a directory");
        var service = Create();

        var result = await service.BackupAsync(new InstanceBackupRequest { GameDirectory = game, VersionId = VersionId });

        Assert.False(result.Succeeded);
        Assert.Contains("backups 路径是一个文件", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(File.Exists(backupsPath));
    }

    [Fact]
    public async Task ListBackupsAsync_ReturnsZipFilesNewestFirstAndIgnoresOtherEntries()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var backupsDirectory = Path.Combine(game, "backups");
        Directory.CreateDirectory(backupsDirectory);
        var oldPath = Path.Combine(backupsDirectory, "pack-old.zip");
        var newPath = Path.Combine(backupsDirectory, "pack-new.zip");
        await File.WriteAllBytesAsync(oldPath, new byte[10]);
        await File.WriteAllBytesAsync(newPath, new byte[20]);
        File.SetLastWriteTimeUtc(oldPath, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(newPath, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
        await File.WriteAllTextAsync(Path.Combine(backupsDirectory, "notes.txt"), "x");
        Directory.CreateDirectory(Path.Combine(backupsDirectory, "nested.zip"));
        var service = Create();

        var backups = await service.ListBackupsAsync(game);

        Assert.Equal(2, backups.Count);
        Assert.Equal("pack-new.zip", backups[0].FileName);
        Assert.Equal(newPath, backups[0].FilePath);
        Assert.Equal(20, backups[0].SizeBytes);
        Assert.Equal(new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), backups[0].CreatedAt.UtcDateTime);
        Assert.Equal("pack-old.zip", backups[1].FileName);
        Assert.Empty(await service.ListBackupsAsync(Path.Combine(temp.Path, "no-game")));
        Assert.Empty(await service.ListBackupsAsync("relative/game"));
    }

    [Fact]
    public async Task RestoreAsync_RestoresAllFilesRenamesVersionJsonAndRewritesId()
    {
        using var temp = new TempDirectory();
        var game = await CreateGameAsync(temp);
        var service = Create();
        var backup = await service.BackupAsync(new InstanceBackupRequest { GameDirectory = game, VersionId = VersionId });
        Assert.True(backup.Succeeded, backup.ErrorMessage);

        var result = await service.RestoreAsync(new InstanceRestoreRequest
        {
            GameDirectory = game,
            BackupFilePath = backup.BackupFilePath
        });

        Assert.True(result.Succeeded, result.ErrorMessage);
        var targetId = $"{VersionId}-restored";
        Assert.Equal(targetId, result.VersionId);
        Assert.Equal(6, result.FileCount);
        Assert.Equal(backup.SourceBytes, result.TotalBytes);
        var restoredDirectory = VersionDirectory(game, targetId);
        Assert.True(Directory.Exists(restoredDirectory));
        Assert.False(File.Exists(Path.Combine(restoredDirectory, VersionId + ".json")));
        Assert.True(File.Exists(Path.Combine(restoredDirectory, targetId + ".json")));

        using (var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(restoredDirectory, targetId + ".json"))))
        {
            Assert.Equal(targetId, document.RootElement.GetProperty("id").GetString());
            Assert.Equal("1.21.8", document.RootElement.GetProperty("inheritsFrom").GetString());
            Assert.Equal("net.fabricmc.loader.impl.launch.knot.KnotClient", document.RootElement.GetProperty("mainClass").GetString());
            Assert.Equal("net.fabricmc:fabric-loader:0.20.1", document.RootElement.GetProperty("libraries")[0].GetProperty("name").GetString());
        }

        Assert.Equal("iris-bytes", await File.ReadAllTextAsync(Path.Combine(restoredDirectory, "mods", "iris-fabric-1.9.6+mc1.21.8.jar")));
        Assert.Equal("sodium-bytes", await File.ReadAllTextAsync(Path.Combine(restoredDirectory, "mods", "sodium-fabric-0.7.2+mc1.21.8.jar")));
        Assert.Equal("config=1", await File.ReadAllTextAsync(Path.Combine(restoredDirectory, "config", "foxes.toml")));
        Assert.Equal("name=狐狸", await File.ReadAllTextAsync(Path.Combine(restoredDirectory, "config", "中文 配置.toml")));
        Assert.Equal("level-data", await File.ReadAllTextAsync(Path.Combine(restoredDirectory, "saves", "world", "level.dat")));

        // 原版本保持不变。
        using var original = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(VersionDirectory(game), VersionId + ".json")));
        Assert.Equal(VersionId, original.RootElement.GetProperty("id").GetString());
        Assert.True(File.Exists(Path.Combine(VersionDirectory(game), "mods", "iris-fabric-1.9.6+mc1.21.8.jar")));
    }

    [Fact]
    public async Task RestoreAsync_WithExplicitTargetVersionId_UsesTargetNameForDirectoryAndJson()
    {
        using var temp = new TempDirectory();
        var game = await CreateGameAsync(temp);
        var service = Create();
        var backup = await service.BackupAsync(new InstanceBackupRequest { GameDirectory = game, VersionId = VersionId });
        Assert.True(backup.Succeeded, backup.ErrorMessage);
        const string targetId = "1.21.8-fabric-restored";

        var result = await service.RestoreAsync(new InstanceRestoreRequest
        {
            GameDirectory = game,
            BackupFilePath = backup.BackupFilePath,
            TargetVersionId = targetId
        });

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(targetId, result.VersionId);
        var restoredDirectory = VersionDirectory(game, targetId);
        Assert.True(File.Exists(Path.Combine(restoredDirectory, targetId + ".json")));
        Assert.False(File.Exists(Path.Combine(restoredDirectory, VersionId + ".json")));
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(restoredDirectory, targetId + ".json")));
        Assert.Equal(targetId, document.RootElement.GetProperty("id").GetString());
    }

    [Fact]
    public async Task RestoreAsync_WhenTargetExists_ReturnsFailureAndKeepsExistingFiles()
    {
        using var temp = new TempDirectory();
        var game = await CreateGameAsync(temp);
        var service = Create();
        var backup = await service.BackupAsync(new InstanceBackupRequest { GameDirectory = game, VersionId = VersionId });
        Assert.True(backup.Succeeded, backup.ErrorMessage);
        var targetId = $"{VersionId}-restored";
        await WriteVersionFileAsync(game, targetId, "sentinel.txt", "keep");

        var result = await service.RestoreAsync(new InstanceRestoreRequest
        {
            GameDirectory = game,
            BackupFilePath = backup.BackupFilePath
        });

        Assert.False(result.Succeeded);
        Assert.Contains("已存在", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal("keep", await File.ReadAllTextAsync(Path.Combine(VersionDirectory(game, targetId), "sentinel.txt")));
        Assert.False(File.Exists(Path.Combine(VersionDirectory(game, targetId), "mods", "iris-fabric-1.9.6+mc1.21.8.jar")));
    }

    [Fact]
    public async Task RestoreAsync_WithInvalidGameOrBackupPaths_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(game, "versions"));
        var service = Create();
        var notZip = Path.Combine(temp.Path, "note.txt");
        await File.WriteAllTextAsync(notZip, "x");

        var relativeBackup = await service.RestoreAsync(new InstanceRestoreRequest { GameDirectory = game, BackupFilePath = "backups/x.zip" });
        var wrongExtension = await service.RestoreAsync(new InstanceRestoreRequest { GameDirectory = game, BackupFilePath = notZip });
        var missingFile = await service.RestoreAsync(new InstanceRestoreRequest { GameDirectory = game, BackupFilePath = Path.Combine(temp.Path, "nope.zip") });
        var relativeGame = await service.RestoreAsync(new InstanceRestoreRequest { GameDirectory = "relative/game", BackupFilePath = notZip });

        Assert.False(relativeBackup.Succeeded);
        Assert.Contains("备份文件必须是绝对路径", relativeBackup.ErrorMessage, StringComparison.Ordinal);
        Assert.False(wrongExtension.Succeeded);
        Assert.Contains("必须是 .zip 压缩包", wrongExtension.ErrorMessage, StringComparison.Ordinal);
        Assert.False(missingFile.Succeeded);
        Assert.Contains("备份文件不存在", missingFile.ErrorMessage, StringComparison.Ordinal);
        Assert.False(relativeGame.Succeeded);
        Assert.Contains("游戏目录必须是绝对路径", relativeGame.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RestoreAsync_WithCorruptZip_ReturnsFailureAndWritesNothing()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versions = Path.Combine(game, "versions");
        Directory.CreateDirectory(versions);
        var corrupt = Path.Combine(temp.Path, "corrupt.zip");
        await File.WriteAllTextAsync(corrupt, "not a zip archive");
        var service = Create();

        var result = await service.RestoreAsync(new InstanceRestoreRequest { GameDirectory = game, BackupFilePath = corrupt });

        Assert.False(result.Succeeded);
        Assert.Contains("不是有效的 zip 压缩包", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(Directory.GetDirectories(versions));
    }

    [Theory]
    [InlineData("../evil.txt", "版本目录名无效")]
    [InlineData("root/../../evil.txt", "不安全的路径")]
    [InlineData("root/mods/../../../evil.txt", "不安全的路径")]
    [InlineData("root//file.txt", "不安全的路径")]
    [InlineData("root/CON.txt", "不安全的路径")]
    public async Task RestoreAsync_WithUnsafeEntryPath_ReturnsFailureAndWritesNothing(string entryName, string expectedError)
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versions = Path.Combine(game, "versions");
        Directory.CreateDirectory(versions);
        var zip = CreateZip(
            Path.Combine(temp.Path, "unsafe.zip"),
            (entryName, "evil"),
            ("root/root.json", VersionJson("root")));
        var service = Create();

        var result = await service.RestoreAsync(new InstanceRestoreRequest { GameDirectory = game, BackupFilePath = zip });

        Assert.False(result.Succeeded);
        Assert.Contains(expectedError, result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(Directory.GetDirectories(versions));
        Assert.False(File.Exists(Path.Combine(temp.Path, "evil.txt")));
        Assert.False(File.Exists(Path.Combine(game, "evil.txt")));
    }

    [Fact]
    public async Task RestoreAsync_WithMultipleRoots_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versions = Path.Combine(game, "versions");
        Directory.CreateDirectory(versions);
        var zip = CreateZip(
            Path.Combine(temp.Path, "two-roots.zip"),
            ("root-a/root-a.json", VersionJson("root-a")),
            ("root-b/file.txt", "x"));
        var service = Create();

        var result = await service.RestoreAsync(new InstanceRestoreRequest { GameDirectory = game, BackupFilePath = zip });

        Assert.False(result.Succeeded);
        Assert.Contains("只包含一个版本目录", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(Directory.GetDirectories(versions));
    }

    [Fact]
    public async Task RestoreAsync_WithoutVersionJson_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versions = Path.Combine(game, "versions");
        Directory.CreateDirectory(versions);
        var zip = CreateZip(
            Path.Combine(temp.Path, "no-json.zip"),
            ($"{VersionId}/mods/a.jar", "x"));
        var service = Create();

        var result = await service.RestoreAsync(new InstanceRestoreRequest { GameDirectory = game, BackupFilePath = zip });

        Assert.False(result.Succeeded);
        Assert.Contains("缺少版本 JSON", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(Directory.GetDirectories(versions));
    }

    [Fact]
    public async Task RestoreAsync_WithDuplicatePaths_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versions = Path.Combine(game, "versions");
        Directory.CreateDirectory(versions);
        var zip = CreateZip(
            Path.Combine(temp.Path, "duplicate.zip"),
            ($"{VersionId}/{VersionId}.json", VersionJson(VersionId)),
            ($"{VersionId}/mods/a.jar", "a"),
            ($"{VersionId}/mods/A.JAR", "b"));
        var service = Create();

        var result = await service.RestoreAsync(new InstanceRestoreRequest { GameDirectory = game, BackupFilePath = zip });

        Assert.False(result.Succeeded);
        Assert.Contains("重复路径", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(Directory.GetDirectories(versions));
    }

    [Fact]
    public async Task RestoreAsync_WithSymlinkEntry_ReturnsFailure()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, ".minecraft");
        var versions = Path.Combine(game, "versions");
        Directory.CreateDirectory(versions);
        var zip = CreateZipWithAttributes(
            Path.Combine(temp.Path, "symlink.zip"),
            ($"{VersionId}/{VersionId}.json", VersionJson(VersionId), null),
            ($"{VersionId}/evil-link", "/etc/passwd", unchecked((int)0xA1FF0000)));
        var service = Create();

        var result = await service.RestoreAsync(new InstanceRestoreRequest { GameDirectory = game, BackupFilePath = zip });

        Assert.False(result.Succeeded);
        Assert.Contains("符号链接", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(Directory.GetDirectories(versions));
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("bad/id")]
    [InlineData("CON")]
    [InlineData("name.")]
    public async Task RestoreAsync_WithInvalidTargetVersionId_ReturnsFailure(string targetId)
    {
        using var temp = new TempDirectory();
        var game = await CreateGameAsync(temp);
        var service = Create();
        var backup = await service.BackupAsync(new InstanceBackupRequest { GameDirectory = game, VersionId = VersionId });
        Assert.True(backup.Succeeded, backup.ErrorMessage);

        var result = await service.RestoreAsync(new InstanceRestoreRequest
        {
            GameDirectory = game,
            BackupFilePath = backup.BackupFilePath,
            TargetVersionId = targetId
        });

        Assert.False(result.Succeeded);
        Assert.Contains("恢复目标版本名无效", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal([VersionId], Directory.GetDirectories(Path.Combine(game, "versions")).Select(Path.GetFileName).ToList());
    }
}
