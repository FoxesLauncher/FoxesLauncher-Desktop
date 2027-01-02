using System.IO.Compression;
using System.Text;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class ResourcePackServiceTests
{
    private const string VersionId = "1.21.8-fabric-0.20.1";
    private const string PackMeta = "{\"pack\":{\"pack_format\":64,\"description\":\"Foxes test pack\"}}";

    private static ResourcePackService Create() => new(NullLogger<ResourcePackService>.Instance);

    private static (string Game, string VersionDirectory, string PacksDirectory) CreateVersion(TempDirectory temp, bool createPacksDirectory = true)
    {
        var game = Path.Combine(temp.Path, ".minecraft");
        var versionDirectory = Path.Combine(game, "versions", VersionId);
        var packsDirectory = Path.Combine(versionDirectory, "resourcepacks");
        Directory.CreateDirectory(packsDirectory);
        return (game, versionDirectory, packsDirectory);
    }

    private static string CreateZip(string path, params (string Name, string Content)[] entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var (name, content) in entries)
        {
            var entry = archive.CreateEntry(name);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(content);
        }

        return path;
    }

    private static string CreateFolderPack(string packsDirectory, string name)
    {
        var directory = Path.Combine(packsDirectory, name);
        Directory.CreateDirectory(Path.Combine(directory, "assets", "minecraft"));
        File.WriteAllText(Path.Combine(directory, "pack.mcmeta"), PackMeta);
        File.WriteAllText(Path.Combine(directory, "assets", "minecraft", "note.txt"), "note");
        return directory;
    }

    private static string OptionsLine(string optionsPath, string key) =>
        File.ReadAllLines(optionsPath).Single(line => line.StartsWith(key + ":", StringComparison.Ordinal));

    [Fact]
    public async Task ListAsync_ReturnsZipAndFolderPacksWithEnabledState()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        CreateZip(Path.Combine(packsDirectory, "AlphaPack.zip"), ("pack.mcmeta", PackMeta), ("assets/minecraft/x.txt", "x"));
        CreateFolderPack(packsDirectory, "BetaPack");
        File.WriteAllText(Path.Combine(packsDirectory, "readme.txt"), "ignored");
        File.WriteAllText(
            Path.Combine(versionDirectory, "options.txt"),
            "resourcePacks:[\"vanilla\",\"fabric\",\"file/BetaPack\"]\nincompatibleResourcePacks:[]\n");
        var service = Create();

        var result = await service.ListAsync(game, VersionId);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Null(result.OptionsWarning);
        Assert.Equal(2, result.Packs.Count);
        Assert.Equal("AlphaPack.zip", result.Packs[0].Name);
        Assert.Equal("AlphaPack", result.Packs[0].DisplayName);
        Assert.Equal(ResourcePackKind.Zip, result.Packs[0].Kind);
        Assert.False(result.Packs[0].IsEnabled);
        Assert.True(result.Packs[0].SizeBytes > 0);
        Assert.Equal("BetaPack", result.Packs[1].Name);
        Assert.Equal("BetaPack", result.Packs[1].DisplayName);
        Assert.Equal(ResourcePackKind.Folder, result.Packs[1].Kind);
        Assert.True(result.Packs[1].IsEnabled);
        Assert.Equal(PackMeta.Length + 4, result.Packs[1].SizeBytes);
    }

    [Fact]
    public async Task ListAsync_WhenNoResourcePacksOrOptions_ReturnsEmpty()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, _) = CreateVersion(temp);
        Directory.Delete(Path.Combine(versionDirectory, "resourcepacks"));
        var service = Create();

        var result = await service.ListAsync(game, VersionId);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Empty(result.Packs);
        Assert.Null(result.OptionsWarning);
    }

    [Fact]
    public async Task ListAsync_WithMalformedOptions_ReturnsPacksWithWarning()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        CreateFolderPack(packsDirectory, "BetaPack");
        File.WriteAllText(Path.Combine(versionDirectory, "options.txt"), "resourcePacks:[broken\n");
        var service = Create();

        var result = await service.ListAsync(game, VersionId);

        Assert.True(result.Succeeded, result.ErrorMessage);
        var pack = Assert.Single(result.Packs);
        Assert.False(pack.IsEnabled);
        Assert.NotNull(result.OptionsWarning);
        Assert.Contains("无法解析", result.OptionsWarning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListAsync_WhenVersionMissingOrInvalid_Fails()
    {
        using var temp = new TempDirectory();
        var (game, _, _) = CreateVersion(temp);
        var service = Create();

        var missing = await service.ListAsync(game, "9.9.9");
        Assert.False(missing.Succeeded);
        Assert.Contains("未找到版本目录", missing.ErrorMessage, StringComparison.Ordinal);

        var unsafeId = await service.ListAsync(game, "../outside");
        Assert.False(unsafeId.Succeeded);
        Assert.Contains("无效", unsafeId.ErrorMessage, StringComparison.Ordinal);

        var relative = await service.ListAsync("relative/game", VersionId);
        Assert.False(relative.Succeeded);
    }

    [Fact]
    public async Task SetEnabledAsync_EnablesPackAndCreatesOptions()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        CreateZip(Path.Combine(packsDirectory, "AlphaPack.zip"), ("pack.mcmeta", PackMeta));
        var service = Create();

        var result = await service.SetEnabledAsync(game, VersionId, "AlphaPack.zip", enabled: true);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.True(result.IsEnabled);
        Assert.Equal("AlphaPack.zip", result.PackName);
        var optionsPath = Path.Combine(versionDirectory, "options.txt");
        Assert.True(File.Exists(optionsPath));
        Assert.Equal("resourcePacks:[\"vanilla\",\"file/AlphaPack.zip\"]", OptionsLine(optionsPath, "resourcePacks"));
        Assert.False(File.Exists(optionsPath + ".foxes.tmp"));

        var listed = await service.ListAsync(game, VersionId);
        Assert.True(Assert.Single(listed.Packs).IsEnabled);
    }

    [Fact]
    public async Task SetEnabledAsync_PreservesOtherOptionsLinesAndDisableRemovesEntry()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        var packDirectory = CreateFolderPack(packsDirectory, "BetaPack");
        var optionsPath = Path.Combine(versionDirectory, "options.txt");
        File.WriteAllText(optionsPath, "version:3465\nresourcePacks:[\"vanilla\",\"fabric\"]\nlang:zh_cn\n");
        var service = Create();

        var enabled = await service.SetEnabledAsync(game, VersionId, "BetaPack", enabled: true);
        Assert.True(enabled.Succeeded, enabled.ErrorMessage);
        Assert.Equal(
            ["version:3465", "resourcePacks:[\"vanilla\",\"fabric\",\"file/BetaPack\"]", "lang:zh_cn"],
            await File.ReadAllLinesAsync(optionsPath));
        Assert.EndsWith("\n", await File.ReadAllTextAsync(optionsPath));

        var disabled = await service.SetEnabledAsync(game, VersionId, "BetaPack", enabled: false);
        Assert.True(disabled.Succeeded, disabled.ErrorMessage);
        Assert.False(disabled.IsEnabled);
        Assert.Equal(
            ["version:3465", "resourcePacks:[\"vanilla\",\"fabric\"]", "lang:zh_cn"],
            await File.ReadAllLinesAsync(optionsPath));
        Assert.True(Directory.Exists(packDirectory));
    }

    [Fact]
    public async Task SetEnabledAsync_DisableRemovesIncompatibleEntry()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        CreateFolderPack(packsDirectory, "BetaPack");
        var optionsPath = Path.Combine(versionDirectory, "options.txt");
        File.WriteAllText(
            optionsPath,
            "resourcePacks:[\"vanilla\",\"file/BetaPack\"]\nincompatibleResourcePacks:[\"file/BetaPack\",\"file/Other.zip\"]\n");
        var service = Create();

        var result = await service.SetEnabledAsync(game, VersionId, "BetaPack", enabled: false);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal("resourcePacks:[\"vanilla\"]", OptionsLine(optionsPath, "resourcePacks"));
        Assert.Equal("incompatibleResourcePacks:[\"file/Other.zip\"]", OptionsLine(optionsPath, "incompatibleResourcePacks"));
    }

    [Fact]
    public async Task SetEnabledAsync_IsIdempotentAndNoOpDisableDoesNotCreateOptions()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        CreateFolderPack(packsDirectory, "BetaPack");
        var optionsPath = Path.Combine(versionDirectory, "options.txt");
        var service = Create();

        var noop = await service.SetEnabledAsync(game, VersionId, "BetaPack", enabled: false);
        Assert.True(noop.Succeeded, noop.ErrorMessage);
        Assert.False(File.Exists(optionsPath));

        var enabled = await service.SetEnabledAsync(game, VersionId, "BetaPack", enabled: true);
        Assert.True(enabled.Succeeded, enabled.ErrorMessage);
        var enabledAgain = await service.SetEnabledAsync(game, VersionId, "BetaPack", enabled: true);
        Assert.True(enabledAgain.Succeeded, enabledAgain.ErrorMessage);
        Assert.Equal("resourcePacks:[\"vanilla\",\"file/BetaPack\"]", OptionsLine(optionsPath, "resourcePacks"));
        Assert.False(File.Exists(optionsPath + ".foxes.tmp"));
    }

    [Fact]
    public async Task SetEnabledAsync_WithMalformedOptions_FailsAndLeavesOptionsUnchanged()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        CreateFolderPack(packsDirectory, "BetaPack");
        var optionsPath = Path.Combine(versionDirectory, "options.txt");
        File.WriteAllText(optionsPath, "resourcePacks:[broken\n");
        var service = Create();

        var result = await service.SetEnabledAsync(game, VersionId, "BetaPack", enabled: true);

        Assert.False(result.Succeeded);
        Assert.Contains("无法解析", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal("resourcePacks:[broken\n", await File.ReadAllTextAsync(optionsPath));
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../outside.zip")]
    [InlineData("a/b.zip")]
    [InlineData("a\\b.zip")]
    [InlineData("CON")]
    [InlineData("dir.")]
    [InlineData("bad\u0001.zip")]
    public async Task SetEnabledAsync_WithInvalidPackName_Fails(string packName)
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, _) = CreateVersion(temp);
        var service = Create();

        var result = await service.SetEnabledAsync(game, VersionId, packName, enabled: true);

        Assert.False(result.Succeeded);
        Assert.Contains("名称无效", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(versionDirectory, "options.txt")));
    }

    [Fact]
    public async Task SetEnabledAsync_WithMissingOrNonZipPack_Fails()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        File.WriteAllText(Path.Combine(packsDirectory, "readme.txt"), "not a pack");
        var service = Create();

        var missing = await service.SetEnabledAsync(game, VersionId, "Nope.zip", enabled: true);
        Assert.False(missing.Succeeded);
        Assert.Contains("未找到资源包", missing.ErrorMessage, StringComparison.Ordinal);

        var nonZip = await service.SetEnabledAsync(game, VersionId, "readme.txt", enabled: true);
        Assert.False(nonZip.Succeeded);
        Assert.Contains("未找到资源包", nonZip.ErrorMessage, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(versionDirectory, "options.txt")));
    }

    [Fact]
    public async Task SetEnabledAsync_WhenOptionsPathIsDirectory_FailsAndCleansTempFile()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        CreateFolderPack(packsDirectory, "BetaPack");
        var optionsPath = Path.Combine(versionDirectory, "options.txt");
        Directory.CreateDirectory(optionsPath);
        var service = Create();

        var result = await service.SetEnabledAsync(game, VersionId, "BetaPack", enabled: true);

        Assert.False(result.Succeeded);
        Assert.Contains("写入 options.txt 失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.False(File.Exists(optionsPath + ".foxes.tmp"));
        Assert.True(Directory.Exists(optionsPath));
    }

    [Fact]
    public async Task ImportAsync_CopiesValidZipAndCreatesDirectory()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        Directory.Delete(packsDirectory);
        var source = CreateZip(
            Path.Combine(temp.Path, "downloads", "FoxesPack.zip"),
            ("pack.mcmeta", PackMeta),
            ("assets/minecraft/font.txt", "font"));
        var service = Create();

        var result = await service.ImportAsync(game, VersionId, "  " + source + "  ");

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal("FoxesPack.zip", result.PackName);
        var target = Path.Combine(packsDirectory, "FoxesPack.zip");
        Assert.True(File.Exists(target));
        Assert.Equal(new FileInfo(source).Length, result.SizeBytes);
        Assert.Equal(new FileInfo(source).Length, new FileInfo(target).Length);
        Assert.True(File.Exists(source));
        Assert.False(File.Exists(target + ".part"));
        var listed = await service.ListAsync(game, VersionId);
        var pack = Assert.Single(listed.Packs);
        Assert.Equal("FoxesPack.zip", pack.Name);
        Assert.False(pack.IsEnabled);
    }

    [Fact]
    public async Task ImportAsync_WhenTargetExists_FailsAndKeepsBothFiles()
    {
        using var temp = new TempDirectory();
        var (game, _, packsDirectory) = CreateVersion(temp);
        var source = CreateZip(Path.Combine(temp.Path, "downloads", "FoxesPack.zip"), ("pack.mcmeta", PackMeta), ("new.txt", "new"));
        var target = Path.Combine(packsDirectory, "FoxesPack.zip");
        File.WriteAllText(target, "existing");
        var service = Create();

        var result = await service.ImportAsync(game, VersionId, source);

        Assert.False(result.Succeeded);
        Assert.Contains("已存在同名资源包", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal("existing", await File.ReadAllTextAsync(target));
        Assert.True(File.Exists(source));
        Assert.False(File.Exists(target + ".part"));
    }

    [Fact]
    public async Task ImportAsync_WhenZipIsInvalidOrLacksValidPackMeta_FailsAndLeavesNothing()
    {
        using var temp = new TempDirectory();
        var (game, _, packsDirectory) = CreateVersion(temp);
        var downloads = Path.Combine(temp.Path, "downloads");
        Directory.CreateDirectory(downloads);
        var service = Create();

        var notZip = Path.Combine(downloads, "NotZip.zip");
        await File.WriteAllTextAsync(notZip, "plain text");
        var notZipResult = await service.ImportAsync(game, VersionId, notZip);
        Assert.False(notZipResult.Succeeded);
        Assert.Contains("不是有效的 zip", notZipResult.ErrorMessage, StringComparison.Ordinal);

        var noMeta = CreateZip(Path.Combine(downloads, "NoMeta.zip"), ("assets/minecraft/x.txt", "x"));
        var noMetaResult = await service.ImportAsync(game, VersionId, noMeta);
        Assert.False(noMetaResult.Succeeded);
        Assert.Contains("缺少 pack.mcmeta", noMetaResult.ErrorMessage, StringComparison.Ordinal);

        var badMeta = CreateZip(Path.Combine(downloads, "BadMeta.zip"), ("pack.mcmeta", "not json"));
        var badMetaResult = await service.ImportAsync(game, VersionId, badMeta);
        Assert.False(badMetaResult.Succeeded);
        Assert.Contains("无法解析", badMetaResult.ErrorMessage, StringComparison.Ordinal);

        var arrayMeta = CreateZip(Path.Combine(downloads, "ArrayMeta.zip"), ("pack.mcmeta", "[]"));
        var arrayMetaResult = await service.ImportAsync(game, VersionId, arrayMeta);
        Assert.False(arrayMetaResult.Succeeded);
        Assert.Contains("格式不正确", arrayMetaResult.ErrorMessage, StringComparison.Ordinal);

        Assert.Empty(Directory.GetFileSystemEntries(packsDirectory));
    }

    [Fact]
    public async Task ImportAsync_WhenSourceInvalid_Fails()
    {
        using var temp = new TempDirectory();
        var (game, _, _) = CreateVersion(temp);
        var service = Create();

        var blank = await service.ImportAsync(game, VersionId, "   ");
        Assert.False(blank.Succeeded);
        Assert.Contains("绝对路径", blank.ErrorMessage, StringComparison.Ordinal);

        var relative = await service.ImportAsync(game, VersionId, "packs/FoxesPack.zip");
        Assert.False(relative.Succeeded);
        Assert.Contains("绝对路径", relative.ErrorMessage, StringComparison.Ordinal);

        var missing = await service.ImportAsync(game, VersionId, Path.Combine(temp.Path, "missing.zip"));
        Assert.False(missing.Succeeded);
        Assert.Contains("未找到资源包文件", missing.ErrorMessage, StringComparison.Ordinal);

        var rar = Path.Combine(temp.Path, "pack.rar");
        await File.WriteAllTextAsync(rar, "rar");
        var wrongExtension = await service.ImportAsync(game, VersionId, rar);
        Assert.False(wrongExtension.Succeeded);
        Assert.Contains("只支持导入 .zip", wrongExtension.ErrorMessage, StringComparison.Ordinal);

        var empty = Path.Combine(temp.Path, "Empty.zip");
        await File.WriteAllBytesAsync(empty, []);
        var emptyResult = await service.ImportAsync(game, VersionId, empty);
        Assert.False(emptyResult.Succeeded);
        Assert.Contains("为空", emptyResult.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportAsync_WhenSourceIsInsideResourcePacks_Fails()
    {
        using var temp = new TempDirectory();
        var (game, _, packsDirectory) = CreateVersion(temp);
        var source = CreateZip(Path.Combine(packsDirectory, "Inner.zip"), ("pack.mcmeta", PackMeta));
        var service = Create();

        var result = await service.ImportAsync(game, VersionId, source);

        Assert.False(result.Succeeded);
        Assert.Contains("已位于当前实例", result.ErrorMessage, StringComparison.Ordinal);
        Assert.True(File.Exists(source));
    }

    [Fact]
    public async Task DeleteAsync_DeletesZipAndCleansOptions()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        var zip = CreateZip(Path.Combine(packsDirectory, "AlphaPack.zip"), ("pack.mcmeta", PackMeta));
        CreateFolderPack(packsDirectory, "BetaPack");
        var optionsPath = Path.Combine(versionDirectory, "options.txt");
        File.WriteAllText(
            optionsPath,
            "resourcePacks:[\"vanilla\",\"file/AlphaPack.zip\",\"file/BetaPack\"]\nincompatibleResourcePacks:[\"file/AlphaPack.zip\"]\n");
        var service = Create();

        var result = await service.DeleteAsync(game, VersionId, "AlphaPack.zip");

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal("AlphaPack.zip", result.PackName);
        Assert.False(File.Exists(zip));
        Assert.Equal("resourcePacks:[\"vanilla\",\"file/BetaPack\"]", OptionsLine(optionsPath, "resourcePacks"));
        Assert.Equal("incompatibleResourcePacks:[]", OptionsLine(optionsPath, "incompatibleResourcePacks"));
        Assert.True(Directory.Exists(Path.Combine(packsDirectory, "BetaPack")));
    }

    [Fact]
    public async Task DeleteAsync_DeletesFolderRecursivelyAndRemovesOptionsEntry()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        var folder = CreateFolderPack(packsDirectory, "BetaPack");
        CreateZip(Path.Combine(packsDirectory, "AlphaPack.zip"), ("pack.mcmeta", PackMeta));
        var optionsPath = Path.Combine(versionDirectory, "options.txt");
        File.WriteAllText(optionsPath, "resourcePacks:[\"vanilla\",\"file/BetaPack\"]\n");
        var service = Create();

        var result = await service.DeleteAsync(game, VersionId, "BetaPack");

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.False(Directory.Exists(folder));
        Assert.True(File.Exists(Path.Combine(packsDirectory, "AlphaPack.zip")));
        Assert.Equal("resourcePacks:[\"vanilla\"]", OptionsLine(optionsPath, "resourcePacks"));
    }

    [Fact]
    public async Task DeleteAsync_WhenOptionsMalformed_StillDeletesPack()
    {
        using var temp = new TempDirectory();
        var (game, versionDirectory, packsDirectory) = CreateVersion(temp);
        var zip = CreateZip(Path.Combine(packsDirectory, "AlphaPack.zip"), ("pack.mcmeta", PackMeta));
        var optionsPath = Path.Combine(versionDirectory, "options.txt");
        File.WriteAllText(optionsPath, "resourcePacks:[broken\n");
        var service = Create();

        var result = await service.DeleteAsync(game, VersionId, "AlphaPack.zip");

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.False(File.Exists(zip));
        Assert.Equal("resourcePacks:[broken\n", await File.ReadAllTextAsync(optionsPath));
    }

    [Fact]
    public async Task DeleteAsync_WhenMissingOrInvalidName_Fails()
    {
        using var temp = new TempDirectory();
        var (game, _, packsDirectory) = CreateVersion(temp);
        File.WriteAllText(Path.Combine(packsDirectory, "readme.txt"), "keep");
        var service = Create();

        var missing = await service.DeleteAsync(game, VersionId, "Nope.zip");
        Assert.False(missing.Succeeded);
        Assert.Contains("未找到资源包", missing.ErrorMessage, StringComparison.Ordinal);

        var nonZip = await service.DeleteAsync(game, VersionId, "readme.txt");
        Assert.False(nonZip.Succeeded);
        Assert.Contains("未找到资源包", nonZip.ErrorMessage, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(packsDirectory, "readme.txt")));

        foreach (var bad in new[] { "../outside.zip", "a/b.zip", ".." })
        {
            var rejected = await service.DeleteAsync(game, VersionId, bad);
            Assert.False(rejected.Succeeded);
            Assert.Contains("名称无效", rejected.ErrorMessage, StringComparison.Ordinal);
        }
    }
}