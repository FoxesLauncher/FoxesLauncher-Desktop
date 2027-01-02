using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// 本地实例管理：统计/列出版本目录 mods 中的文件、启用禁用与删除单个 mod、删除/重命名版本目录与版本回收站。
/// 只操作所选游戏目录的 versions/&lt;versionId&gt;；不会跟随链接，也不会触碰其它版本或 launcher_profiles.json。
/// </summary>
public sealed class GameInstanceService : IGameInstanceService
{
    private readonly ILogger<GameInstanceService> _logger;

    public GameInstanceService(ILogger<GameInstanceService> logger)
    {
        _logger = logger;
    }

    public async Task<int> CountModsAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default)
    {
        if (!TryResolveVersionDirectory(gameDirectory, versionId, out var versionDirectory))
            return 0;

        return await Task.Run(
            () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var modsDirectory = Path.Combine(versionDirectory, "mods");
                    if (!Directory.Exists(modsDirectory))
                        return 0;

                    return Directory.EnumerateFiles(modsDirectory, "*.jar", SearchOption.TopDirectoryOnly).Count();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
                {
                    _logger.LogDebug("统计 mods 数量失败：{VersionDirectory}：{ErrorType}", versionDirectory, exception.GetType().Name);
                    return 0;
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ModFileInfo>> ListModsAsync(
        string gameDirectory,
        string versionId,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveVersionDirectory(gameDirectory, versionId, out var versionDirectory))
            return [];

        return await Task.Run(
            () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var modsDirectory = Path.Combine(versionDirectory, "mods");
                    if (!Directory.Exists(modsDirectory))
                        return [];

                    var mods = new List<ModFileInfo>();
                    foreach (var path in Directory.EnumerateFiles(modsDirectory, "*", SearchOption.TopDirectoryOnly))
                    {
                        var fileName = Path.GetFileName(path);
                        if (!TryGetModBaseName(fileName, out var baseName))
                            continue;

                        var info = new FileInfo(path);
                        var enabled = fileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);
                        mods.Add(new ModFileInfo
                        {
                            FileName = fileName,
                            DisplayName = baseName,
                            IsEnabled = enabled,
                            SizeBytes = info.Length,
                            LastModified = info.LastWriteTimeUtc
                        });
                    }

                    return mods
                        .OrderBy(mod => mod.DisplayName, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(mod => mod.FileName, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
                {
                    _logger.LogDebug("列出 mods 失败：{VersionDirectory}：{ErrorType}", versionDirectory, exception.GetType().Name);
                    return [];
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<ModFileOperationResult> SetModEnabledAsync(
        string gameDirectory,
        string versionId,
        string fileName,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryGetModBaseName(fileName, out var baseName))
            return ModFileOperationResult.Failure("mod 文件名无效（只支持 mods 目录下的 .jar 与 .jar.disabled 文件）。", fileName);

        if (!TryResolveVersionDirectory(gameDirectory, versionId, out var versionDirectory))
            return ModFileOperationResult.Failure("版本 ID 或游戏目录无效，无法修改 mod。", fileName);

        var modsDirectory = Path.Combine(versionDirectory, "mods");
        if (!Directory.Exists(modsDirectory))
            return ModFileOperationResult.Failure($"该版本没有 mods 目录（versions/{versionId}/mods）。", fileName);

        if (IsReparsePoint(versionDirectory) || IsReparsePoint(modsDirectory))
        {
            _logger.LogWarning("拒绝修改链接形式的 mods 目录：{ModsDirectory}", modsDirectory);
            return ModFileOperationResult.Failure("mods 目录是链接（junction/符号链接），为避免修改链接指向的外部文件，已取消操作。", fileName);
        }

        var sourceName = enabled ? baseName + ".jar.disabled" : baseName + ".jar";
        var targetName = enabled ? baseName + ".jar" : baseName + ".jar.disabled";
        var sourcePath = Path.Combine(modsDirectory, sourceName);
        var targetPath = Path.Combine(modsDirectory, targetName);

        try
        {
            if (!File.Exists(sourcePath))
                return ModFileOperationResult.Failure($"mod 文件不存在：{sourceName}（可能已被其它程序重命名或删除）。", fileName);
            if (File.Exists(targetPath))
                return ModFileOperationResult.Failure($"目标文件已存在：{targetName}。请先手动处理重复的 mod 文件。", fileName);

            await Task.Run(() => File.Move(sourcePath, targetPath), cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("已{Action} mod：{Source} → {Target}", enabled ? "启用" : "禁用", sourceName, targetName);
            return ModFileOperationResult.Success(targetName);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "修改 mod 状态失败：{ModFile}", sourcePath);
            return ModFileOperationResult.Failure(
                "重命名 mod 文件失败（可能正被游戏占用或没有权限）：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300),
                fileName);
        }
    }

    public async Task<ModFileOperationResult> DeleteModAsync(
        string gameDirectory,
        string versionId,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryGetModBaseName(fileName, out _))
            return ModFileOperationResult.Failure("mod 文件名无效（只支持 mods 目录下的 .jar 与 .jar.disabled 文件）。", fileName);

        if (!TryResolveVersionDirectory(gameDirectory, versionId, out var versionDirectory))
            return ModFileOperationResult.Failure("版本 ID 或游戏目录无效，无法删除 mod。", fileName);

        var modsDirectory = Path.Combine(versionDirectory, "mods");
        if (!Directory.Exists(modsDirectory))
            return ModFileOperationResult.Failure($"该版本没有 mods 目录（versions/{versionId}/mods）。", fileName);

        if (IsReparsePoint(versionDirectory) || IsReparsePoint(modsDirectory))
        {
            _logger.LogWarning("拒绝删除链接形式的 mods 目录中的文件：{ModsDirectory}", modsDirectory);
            return ModFileOperationResult.Failure("mods 目录是链接（junction/符号链接），为避免修改链接指向的外部文件，已取消删除。", fileName);
        }

        var targetPath = Path.Combine(modsDirectory, fileName);
        try
        {
            if (!File.Exists(targetPath))
                return ModFileOperationResult.Failure($"mod 文件不存在：{fileName}（可能已被其它程序删除）。", fileName);

            await Task.Run(() => File.Delete(targetPath), cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("已删除 mod 文件：{ModFile}", targetPath);
            return ModFileOperationResult.Success(fileName);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "删除 mod 文件失败：{ModFile}", targetPath);
            return ModFileOperationResult.Failure(
                "删除 mod 文件失败（可能正被游戏占用或没有权限）：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300),
                fileName);
        }
    }

    public async Task<InstanceDeleteResult> DeleteVersionAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryResolveVersionDirectory(gameDirectory, versionId, out var versionDirectory))
            return InstanceDeleteResult.Failure("版本 ID 或游戏目录无效，无法删除版本。");

        if (!Directory.Exists(versionDirectory))
            return InstanceDeleteResult.Failure($"未找到版本目录 versions/{versionId}。");

        try
        {
            if (File.GetAttributes(versionDirectory).HasFlag(FileAttributes.ReparsePoint))
            {
                _logger.LogWarning("拒绝删除链接形式的版本目录：{VersionDirectory}", versionDirectory);
                return InstanceDeleteResult.Failure("版本目录是链接（junction/符号链接），为避免误删其它位置的文件，已取消删除。");
            }

            await Task.Run(() => Directory.Delete(versionDirectory, recursive: true), cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("已删除版本目录：{VersionDirectory}", versionDirectory);
            return InstanceDeleteResult.Success(versionDirectory);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "删除版本目录失败：{VersionDirectory}", versionDirectory);
            return InstanceDeleteResult.Failure(
                "删除版本目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300) + "。若游戏仍在运行，请先关闭游戏后重试。");
        }
    }

    public async Task<InstanceTrashResult> TrashVersionAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryResolveVersionDirectory(gameDirectory, versionId, out var versionDirectory) ||
            !TryResolveGameRoot(gameDirectory, out var root))
            return InstanceTrashResult.Failure("版本 ID 或游戏目录无效，无法删除版本。");

        if (!Directory.Exists(versionDirectory))
            return InstanceTrashResult.Failure($"未找到版本目录 versions/{versionId}。");

        var trashRoot = Path.Combine(root, "trash");
        if (File.Exists(trashRoot))
            return InstanceTrashResult.Failure("trash 路径不是目录，无法移入回收站。");
        if (Directory.Exists(trashRoot) && IsReparsePoint(trashRoot))
        {
            _logger.LogWarning("拒绝使用链接形式的回收站目录：{TrashRoot}", trashRoot);
            return InstanceTrashResult.Failure("回收站目录 trash 是链接（junction/符号链接），为避免误操作其它位置，已取消删除。");
        }

        if (IsReparsePoint(versionDirectory))
        {
            _logger.LogWarning("拒绝移动链接形式的版本目录：{VersionDirectory}", versionDirectory);
            return InstanceTrashResult.Failure("版本目录是链接（junction/符号链接），为避免误删其它位置的文件，已取消删除。");
        }

        return await Task.Run(
            () => TrashVersionCore(root, trashRoot, versionDirectory, versionId, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TrashEntryInfo>> ListTrashAsync(string gameDirectory, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryResolveGameRoot(gameDirectory, out var root))
            return [];

        return await Task.Run(() => ListTrashCore(root, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public async Task<InstanceRestoreResult> RestoreTrashAsync(string gameDirectory, string entryName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryResolveGameRoot(gameDirectory, out var root))
            return InstanceRestoreResult.Failure("游戏目录或回收站条目无效，无法恢复版本。");
        if (!IsSafeTrashEntryName(entryName))
            return InstanceRestoreResult.Failure("回收站条目名称无效，无法恢复版本。");

        return await Task.Run(() => RestoreTrashCore(root, entryName, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public async Task<InstanceDeleteResult> DeleteTrashEntryAsync(string gameDirectory, string entryName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryResolveGameRoot(gameDirectory, out var root))
            return InstanceDeleteResult.Failure("游戏目录或回收站条目无效，无法永久删除。");
        if (!IsSafeTrashEntryName(entryName))
            return InstanceDeleteResult.Failure("回收站条目名称无效，无法永久删除。");

        var trashRoot = Path.Combine(root, "trash");
        var entryDirectory = Path.Combine(trashRoot, entryName);
        if (!Directory.Exists(trashRoot) || IsReparsePoint(trashRoot) ||
            !Directory.Exists(entryDirectory) || IsReparsePoint(entryDirectory))
            return InstanceDeleteResult.Failure($"未找到回收站条目：{entryName}。");

        try
        {
            await Task.Run(() => Directory.Delete(entryDirectory, recursive: true), cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("已永久删除回收站条目：trash/{EntryName}", entryName);
            return InstanceDeleteResult.Success(entryDirectory);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "永久删除回收站条目失败：{EntryDirectory}", entryDirectory);
            return InstanceDeleteResult.Failure(
                "永久删除回收站条目失败（可能正被占用或没有权限）：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300) + "。");
        }
    }

    private InstanceTrashResult TrashVersionCore(
        string root,
        string trashRoot,
        string versionDirectory,
        string versionId,
        CancellationToken cancellationToken)
    {
        int fileCount;
        long totalBytes;
        try
        {
            MeasureDirectory(versionDirectory, out fileCount, out totalBytes, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return InstanceTrashResult.Failure(
                "统计版本文件失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) + "。");
        }

        string entryName;
        string entryDirectory;
        try
        {
            Directory.CreateDirectory(trashRoot);
            entryName = CreateUniqueTrashEntryName(trashRoot, versionId);
            entryDirectory = Path.Combine(trashRoot, entryName);
            Directory.CreateDirectory(entryDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "创建回收站目录失败：{TrashRoot}", trashRoot);
            return InstanceTrashResult.Failure(
                "创建回收站目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) + "。");
        }

        var targetDirectory = Path.Combine(entryDirectory, versionId);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(versionDirectory, targetDirectory);
        }
        catch (OperationCanceledException)
        {
            TryDeleteEmptyDirectory(entryDirectory);
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDeleteEmptyDirectory(entryDirectory);
            _logger.LogWarning(exception, "移到回收站失败：{Source} → {Target}", versionDirectory, targetDirectory);
            return InstanceTrashResult.Failure(
                "删除版本失败（可能正被游戏占用或没有权限）：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300) +
                "。若游戏仍在运行，请先关闭游戏后重试。");
        }

        _logger.LogInformation(
            "已将版本移到回收站：versions/{VersionId} → trash/{EntryName}（{FileCount} 个文件，{TotalBytes} 字节）",
            versionId,
            entryName,
            fileCount,
            totalBytes);
        return InstanceTrashResult.Success(entryName, versionId, entryDirectory, fileCount, totalBytes);
    }

    private List<TrashEntryInfo> ListTrashCore(string root, CancellationToken cancellationToken)
    {
        var entries = new List<TrashEntryInfo>();
        var trashRoot = Path.Combine(root, "trash");
        try
        {
            if (!Directory.Exists(trashRoot) || IsReparsePoint(trashRoot))
                return entries;

            foreach (var entryDirectory in Directory.EnumerateDirectories(trashRoot))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var entryName = Path.GetFileName(entryDirectory);
                    if (string.IsNullOrEmpty(entryName) || !IsSafeTrashEntryName(entryName) || IsReparsePoint(entryDirectory))
                        continue;

                    var versionDirectories = Directory.EnumerateDirectories(entryDirectory)
                        .Where(candidate => !IsReparsePoint(candidate) && InstallRequestValidator.IsSafeVersionId(Path.GetFileName(candidate)))
                        .ToList();
                    if (versionDirectories.Count != 1)
                        continue;

                    var versionDirectory = versionDirectories[0];
                    var versionId = Path.GetFileName(versionDirectory);
                    MeasureDirectory(versionDirectory, out var fileCount, out var sizeBytes, cancellationToken);
                    var trashedAt = new DateTimeOffset(Directory.GetLastWriteTimeUtc(entryDirectory), TimeSpan.Zero);
                    entries.Add(new TrashEntryInfo
                    {
                        EntryName = entryName,
                        VersionId = versionId,
                        TrashDirectory = entryDirectory,
                        FileCount = fileCount,
                        SizeBytes = sizeBytes,
                        TrashedAt = trashedAt
                    });
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _logger.LogDebug("读取回收站条目失败：{EntryDirectory}：{ErrorType}", entryDirectory, exception.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug("读取回收站失败：{TrashRoot}：{ErrorType}", trashRoot, exception.GetType().Name);
            return [];
        }

        return entries
            .OrderByDescending(entry => entry.TrashedAt)
            .ThenByDescending(entry => entry.EntryName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private InstanceRestoreResult RestoreTrashCore(string root, string entryName, CancellationToken cancellationToken)
    {
        var trashRoot = Path.Combine(root, "trash");
        var entryDirectory = Path.Combine(trashRoot, entryName);
        if (!Directory.Exists(trashRoot) || IsReparsePoint(trashRoot) ||
            !Directory.Exists(entryDirectory) || IsReparsePoint(entryDirectory))
            return InstanceRestoreResult.Failure($"未找到回收站条目：{entryName}。");

        List<string> versionDirectories;
        try
        {
            versionDirectories = Directory.EnumerateDirectories(entryDirectory)
                .Where(candidate => !IsReparsePoint(candidate) && InstallRequestValidator.IsSafeVersionId(Path.GetFileName(candidate)))
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return InstanceRestoreResult.Failure(
                "读取回收站条目失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) + "。");
        }

        if (versionDirectories.Count == 0)
            return InstanceRestoreResult.Failure("回收站条目无效：未找到版本目录，无法恢复。");
        if (versionDirectories.Count > 1)
            return InstanceRestoreResult.Failure("回收站条目包含多个版本目录，无法自动恢复。");

        var sourceDirectory = versionDirectories[0];
        var versionId = Path.GetFileName(sourceDirectory);
        if (!InstallRequestValidator.IsSafeVersionId(versionId) || IsReparsePoint(sourceDirectory))
            return InstanceRestoreResult.Failure("回收站条目中的版本目录无效，无法恢复。");

        var versionsRoot = Path.Combine(root, "versions");
        if (Directory.Exists(versionsRoot) && IsReparsePoint(versionsRoot))
            return InstanceRestoreResult.Failure("versions 目录是链接（junction/符号链接），无法恢复版本。");
        if (!TryResolveVersionDirectory(root, versionId, out var targetDirectory))
            return InstanceRestoreResult.Failure("版本 ID 无效，无法恢复版本。");
        if (Directory.Exists(targetDirectory) || File.Exists(targetDirectory))
            return InstanceRestoreResult.Failure($"无法恢复版本“{versionId}”：versions/{versionId} 已存在，请先重命名或删除现有版本。");

        int fileCount;
        long totalBytes;
        try
        {
            MeasureDirectory(sourceDirectory, out fileCount, out totalBytes, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return InstanceRestoreResult.Failure(
                "统计回收站版本文件失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) + "。");
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(sourceDirectory, targetDirectory);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "从回收站恢复版本失败：{Source} → {Target}", sourceDirectory, targetDirectory);
            return InstanceRestoreResult.Failure(
                "从回收站恢复版本失败（可能正被占用或没有权限）：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300) + "。");
        }

        TryDeleteEmptyDirectory(entryDirectory);
        _logger.LogInformation(
            "已从回收站恢复版本：trash/{EntryName} → versions/{VersionId}（{FileCount} 个文件，{TotalBytes} 字节）",
            entryName,
            versionId,
            fileCount,
            totalBytes);
        return InstanceRestoreResult.Success(versionId, fileCount, totalBytes);
    }

    private static bool TryResolveGameRoot(string gameDirectory, out string root)
    {
        root = string.Empty;
        if (string.IsNullOrWhiteSpace(gameDirectory) || !Path.IsPathFullyQualified(gameDirectory))
            return false;

        try
        {
            root = ProjBobcatGameLauncher.NormalizeDirectory(gameDirectory);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static string CreateUniqueTrashEntryName(string trashRoot, string versionId)
    {
        var baseName = $"{versionId}-{DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
        for (var attempt = 1; attempt <= 200; attempt++)
        {
            var candidate = attempt == 1 ? baseName : $"{baseName}-{attempt}";
            if (!Directory.Exists(Path.Combine(trashRoot, candidate)))
                return candidate;
        }

        throw new IOException("无法生成唯一的回收站条目名。");
    }

    private static bool IsSafeTrashEntryName(string? entryName)
    {
        if (string.IsNullOrWhiteSpace(entryName) || entryName.Length > 200 || entryName != entryName.Trim())
            return false;
        if (entryName.Contains('/') || entryName.Contains('\\'))
            return false;
        if (entryName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return false;
        return ModrinthModpackImportService.TryNormalizeRelativePath(entryName, out _);
    }

    private static void MeasureDirectory(string directory, out int fileCount, out long totalBytes, CancellationToken cancellationToken)
    {
        fileCount = 0;
        totalBytes = 0;
        var pending = new Stack<string>();
        pending.Push(directory);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = pending.Pop();
            foreach (var entry in Directory.EnumerateFileSystemEntries(current))
            {
                if (IsReparsePoint(entry))
                    continue;
                if (Directory.Exists(entry))
                {
                    pending.Push(entry);
                }
                else
                {
                    fileCount++;
                    totalBytes += new FileInfo(entry).Length;
                }
            }
        }
    }

    private static void TryDeleteEmptyDirectory(string directory)
    {
        try
        {
            if (!Directory.Exists(directory))
                return;
            if (Directory.EnumerateFileSystemEntries(directory).Any())
                return;
            Directory.Delete(directory, recursive: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    public async Task<InstanceRenameResult> RenameVersionAsync(
        string gameDirectory,
        string versionId,
        string newVersionId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryResolveVersionDirectory(gameDirectory, versionId, out var sourceDirectory))
            return InstanceRenameResult.Failure("版本 ID 或游戏目录无效，无法重命名版本。");

        var targetId = (newVersionId ?? string.Empty).Trim();
        if (!InstallRequestValidator.IsSafeVersionId(targetId) ||
            !ModrinthModpackImportService.TryNormalizeRelativePath(targetId, out _))
            return InstanceRenameResult.Failure("新版本名无效：不能包含路径分隔符、Windows 保留名，也不能以空格或点结尾。");

        if (!Directory.Exists(sourceDirectory))
            return InstanceRenameResult.Failure($"未找到版本目录 versions/{versionId}。");

        if (string.Equals(targetId, versionId, StringComparison.OrdinalIgnoreCase))
            return InstanceRenameResult.Failure("新版本名与原版本名相同，无需重命名。");

        if (!TryResolveVersionDirectory(gameDirectory, targetId, out var targetDirectory))
            return InstanceRenameResult.Failure("新版本名或游戏目录无效，无法重命名版本。");

        if (Directory.Exists(targetDirectory) || File.Exists(targetDirectory))
            return InstanceRenameResult.Failure($"目标版本“{targetId}”已存在，请更换版本名或先移除该版本。");

        if (IsReparsePoint(sourceDirectory))
        {
            _logger.LogWarning("拒绝重命名链接形式的版本目录：{VersionDirectory}", sourceDirectory);
            return InstanceRenameResult.Failure("版本目录是链接（junction/符号链接），为避免误操作其它位置，已取消重命名。");
        }

        var result = await Task.Run(
            () => RenameVersionCore(sourceDirectory, targetDirectory, versionId, targetId, cancellationToken),
            cancellationToken).ConfigureAwait(false);
        if (result.Succeeded)
            _logger.LogInformation(
                "已重命名版本：versions/{OldVersionId} → versions/{NewVersionId}（版本 JSON 已改名并改写 id）",
                versionId,
                targetId);
        return result;
    }

    /// <summary>
    /// 同步执行重命名文件操作：读取并校验版本 JSON、确认没有其它版本 inheritsFrom 引用、移动目录、
    /// 改名并改写版本 JSON；改写失败时尝试回滚。调用方已校验路径与链接。
    /// </summary>
    private static InstanceRenameResult RenameVersionCore(
        string sourceDirectory,
        string targetDirectory,
        string versionId,
        string targetId,
        CancellationToken cancellationToken)
    {
        var oldJsonName = versionId + ".json";
        var newJsonName = targetId + ".json";
        var sourceJsonPath = Path.Combine(sourceDirectory, oldJsonName);
        if (!File.Exists(sourceJsonPath))
            return InstanceRenameResult.Failure($"未找到版本 JSON（versions/{versionId}/{oldJsonName}），无法重命名。");
        if (IsReparsePoint(sourceJsonPath))
            return InstanceRenameResult.Failure("版本 JSON 是链接（符号链接），为避免改写链接指向的文件，已取消重命名。");

        string originalJson;
        JsonObject versionJson;
        try
        {
            originalJson = File.ReadAllText(sourceJsonPath);
            if (JsonNode.Parse(originalJson) is not JsonObject parsed)
                return InstanceRenameResult.Failure("版本 JSON 格式不正确，无法重命名。");
            versionJson = parsed;
        }
        catch (JsonException)
        {
            return InstanceRenameResult.Failure("版本 JSON 无法解析，无法重命名。");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return InstanceRenameResult.Failure(
                "读取版本 JSON 失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) + "。");
        }

        var versionsRoot = Path.GetDirectoryName(sourceDirectory);
        if (string.IsNullOrEmpty(versionsRoot))
            return InstanceRenameResult.Failure("版本目录路径无效，无法重命名。");

        List<string> dependents;
        try
        {
            dependents = FindDependentVersions(versionsRoot, versionId);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return InstanceRenameResult.Failure(
                "扫描其它版本失败，无法确认继承关系：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) + "。");
        }

        if (dependents.Count > 0)
        {
            var listed = string.Join("、", dependents.Take(3));
            if (dependents.Count > 3)
                listed += $" 等 {dependents.Count} 个";
            return InstanceRenameResult.Failure(
                $"有其它版本继承自该版本（{listed}），重命名会破坏它们的继承关系；请先重命名或移除这些版本。");
        }

        versionJson["id"] = targetId;
        var rewrittenJson = versionJson.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        var targetJsonPath = Path.Combine(targetDirectory, newJsonName);
        var oldJsonInTarget = Path.Combine(targetDirectory, oldJsonName);
        var tempJsonPath = targetJsonPath + ".tmp";

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            Directory.Move(sourceDirectory, targetDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return InstanceRenameResult.Failure(
                "重命名版本目录失败（可能正被游戏占用或没有权限）：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300) +
                "。若游戏仍在运行，请先关闭游戏后重试。");
        }

        try
        {
            File.Move(oldJsonInTarget, targetJsonPath);
            File.WriteAllText(tempJsonPath, rewrittenJson, new UTF8Encoding(false));
            File.Move(tempJsonPath, targetJsonPath, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            var rolledBack = TryRollbackRename(targetDirectory, sourceDirectory, oldJsonName, newJsonName, originalJson);
            var detail = SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300);
            return InstanceRenameResult.Failure(
                "重命名版本目录后改写版本 JSON 失败：" + detail +
                (rolledBack ? "。已回滚，原版本保持不变。" : "。回滚未完成，请检查 versions 目录。"));
        }

        return InstanceRenameResult.Success(versionId, targetId, targetDirectory);
    }

    /// <summary>列出 versions/ 下以 inheritsFrom 直接引用 versionId 的其它版本目录名（忽略链接、坏 JSON 与无法读取的条目）。</summary>
    private static List<string> FindDependentVersions(string versionsRoot, string versionId)
    {
        var dependents = new List<string>();
        foreach (var directory in Directory.EnumerateDirectories(versionsRoot))
        {
            var name = Path.GetFileName(directory);
            if (string.Equals(name, versionId, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!InstallRequestValidator.IsSafeVersionId(name) || IsReparsePoint(directory))
                continue;

            var jsonPath = Path.Combine(directory, name + ".json");
            if (!File.Exists(jsonPath) || IsReparsePoint(jsonPath))
                continue;

            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(jsonPath));
                if (document.RootElement.ValueKind == JsonValueKind.Object &&
                    document.RootElement.TryGetProperty("inheritsFrom", out var inheritsFrom) &&
                    inheritsFrom.ValueKind == JsonValueKind.String &&
                    string.Equals(inheritsFrom.GetString()?.Trim(), versionId, StringComparison.OrdinalIgnoreCase))
                {
                    dependents.Add(name);
                }
            }
            catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
            {
            }
        }

        dependents.Sort(StringComparer.OrdinalIgnoreCase);
        return dependents;
    }

    /// <summary>目录已移动后改写 JSON 失败时尽力回滚：清理临时文件、恢复原 JSON 文件名与内容、把目录移回原位。</summary>
    private static bool TryRollbackRename(
        string targetDirectory,
        string sourceDirectory,
        string oldJsonName,
        string newJsonName,
        string originalJson)
    {
        try
        {
            var oldPath = Path.Combine(targetDirectory, oldJsonName);
            var newPath = Path.Combine(targetDirectory, newJsonName);
            var tempPath = newPath + ".tmp";
            if (File.Exists(tempPath))
                File.Delete(tempPath);

            if (!File.Exists(oldPath))
            {
                if (File.Exists(newPath))
                    File.Move(newPath, oldPath);
                else
                    File.WriteAllText(oldPath, originalJson, new UTF8Encoding(false));
            }

            if (!Directory.Exists(sourceDirectory))
                Directory.Move(targetDirectory, sourceDirectory);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// 解析 mod 展示名：去掉 .jar 或 .jar.disabled 后缀。只接受 mods 目录下的纯文件名；
    /// 含路径分隔符、首尾空白或不以 .jar/.jar.disabled 结尾的名称一律拒绝。
    /// </summary>
    internal static bool TryGetModBaseName(string? fileName, out string baseName)
    {
        baseName = string.Empty;
        if (string.IsNullOrWhiteSpace(fileName) || fileName != fileName.Trim())
            return false;

        if (fileName.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, '/', '\\']) >= 0)
            return false;

        string name;
        if (fileName.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase))
            name = fileName[..^ ".jar.disabled".Length];
        else if (fileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
            name = fileName[..^ ".jar".Length];
        else
            return false;

        if (string.IsNullOrWhiteSpace(name))
            return false;

        baseName = name;
        return true;
    }

    internal static bool IsReparsePoint(string path)
    {
        try
        {
            return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static bool TryResolveVersionDirectory(string gameDirectory, string versionId, out string versionDirectory)
    {
        versionDirectory = string.Empty;
        if (string.IsNullOrWhiteSpace(gameDirectory) ||
            !Path.IsPathFullyQualified(gameDirectory) ||
            !InstallRequestValidator.IsSafeVersionId(versionId))
        {
            return false;
        }

        try
        {
            var root = ProjBobcatGameLauncher.NormalizeDirectory(gameDirectory);
            var versionsRoot = Path.Combine(root, "versions");
            var target = SafePath.ResolveUnder(versionsRoot, versionId);
            if (target is null)
                return false;

            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!string.Equals(
                    Path.GetDirectoryName(target),
                    Path.TrimEndingDirectorySeparator(versionsRoot),
                    comparison))
            {
                return false;
            }

            versionDirectory = target;
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
