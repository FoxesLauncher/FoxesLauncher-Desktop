using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// 实例备份与恢复：备份 versions/&lt;版本名&gt; 为 &lt;游戏目录&gt;/backups/ 下的 zip；恢复从 zip 新建
/// versions/&lt;目标版本名&gt;（版本 JSON 的 id 改写为目标版本名），不覆盖已有版本，不修改其它版本或 launcher_profiles.json。
/// 只复制文件、不跟随链接；归档条目路径与上限在解压前校验。
/// </summary>
public sealed class InstanceBackupService : IInstanceBackupService
{
    private const int MaxFiles = 20000;
    private const long MaxSingleFileBytes = 2L * 1024 * 1024 * 1024;
    private const long MaxTotalBytes = 8L * 1024 * 1024 * 1024;
    private const long MaxArchiveBytes = 4L * 1024 * 1024 * 1024;
    private const long MaxVersionJsonBytes = 8L * 1024 * 1024;
    private const int MaxBackupNameAttempts = 100;

    private readonly ILogger<InstanceBackupService> _logger;

    public InstanceBackupService(ILogger<InstanceBackupService> logger)
    {
        _logger = logger;
    }

    public async Task<InstanceBackupResult> BackupAsync(InstanceBackupRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryResolveVersionDirectory(request.GameDirectory, request.VersionId, out var root, out _, out var versionDirectory))
            return InstanceBackupResult.Failure("游戏目录或版本 ID 无效，无法备份。");
        if (!Directory.Exists(versionDirectory))
            return InstanceBackupResult.Failure($"未找到版本目录 versions/{request.VersionId}，无法备份。");
        if (IsReparsePoint(versionDirectory))
            return InstanceBackupResult.Failure("版本目录是链接（junction/符号链接），为避免备份链接指向的外部文件，已取消备份。");

        List<(string FullPath, string RelativePath)> files;
        long totalBytes = 0;
        try
        {
            var collected = new List<(string FullPath, string RelativePath)>();
            var pending = new Stack<string>();
            pending.Push(versionDirectory);
            while (pending.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var directory = pending.Pop();
                if (IsReparsePoint(directory))
                    return InstanceBackupResult.Failure("实例目录中包含链接目录，为避免备份链接指向的外部文件，已取消备份。");

                foreach (var subDirectory in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
                    pending.Push(subDirectory);

                foreach (var path in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
                {
                    if (IsReparsePoint(path))
                        return InstanceBackupResult.Failure("实例目录中包含链接文件，为避免备份链接指向的外部文件，已取消备份。");

                    var relative = Path.GetRelativePath(versionDirectory, path).Replace('\\', '/');
                    if (!ModrinthModpackImportService.TryNormalizeRelativePath(relative, out var normalized))
                        return InstanceBackupResult.Failure($"实例中包含无法安全打包的文件名：{relative}。");

                    var size = new FileInfo(path).Length;
                    if (size > MaxSingleFileBytes)
                        return InstanceBackupResult.Failure($"实例中的文件过大（单个文件上限 2 GB）：{normalized}。");
                    if (collected.Count >= MaxFiles)
                        return InstanceBackupResult.Failure($"实例文件过多（上限 {MaxFiles} 个），无法备份。");
                    totalBytes += size;
                    if (totalBytes > MaxTotalBytes)
                        return InstanceBackupResult.Failure("实例总大小超过备份上限（8 GB），无法备份。");
                    collected.Add((path, normalized));
                }
            }

            files = collected
                .OrderBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return InstanceBackupResult.Failure(
                "读取实例目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        var backupsDirectory = Path.Combine(root, "backups");
        try
        {
            if (File.Exists(backupsDirectory))
                return InstanceBackupResult.Failure("游戏目录中的 backups 路径是一个文件，无法创建备份目录。");
            if (Directory.Exists(backupsDirectory) && IsReparsePoint(backupsDirectory))
                return InstanceBackupResult.Failure("backups 目录是链接（junction/符号链接），为避免写入链接指向的外部位置，已取消备份。");
            Directory.CreateDirectory(backupsDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return InstanceBackupResult.Failure(
                "创建备份目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        var backupBaseName = SanitizeBackupName(request.VersionId);
        var now = DateTime.Now;
        string? finalPath = null;
        for (var attempt = 0; attempt < MaxBackupNameAttempts; attempt++)
        {
            var suffix = attempt == 0 ? string.Empty : $"-{attempt + 1}";
            var candidate = Path.Combine(backupsDirectory, $"{backupBaseName}-{now:yyyyMMdd-HHmmss}{suffix}.zip");
            if (!File.Exists(candidate))
            {
                finalPath = candidate;
                break;
            }
        }

        if (finalPath is null)
            return InstanceBackupResult.Failure("无法生成不重复的备份文件名，请删除部分旧备份后重试。");

        var tempPath = finalPath + ".part";
        try
        {
            await Task.Run(
                async () =>
                {
                    await using var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                    using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
                    foreach (var file in files)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var entry = archive.CreateEntry($"{request.VersionId}/{file.RelativePath}", CompressionLevel.Optimal);
                        try
                        {
                            entry.LastWriteTime = new DateTimeOffset(File.GetLastWriteTimeUtc(file.FullPath), TimeSpan.Zero);
                        }
                        catch (Exception exception) when (exception is ArgumentOutOfRangeException or IOException or UnauthorizedAccessException)
                        {
                            // 文件时间超出 zip 可表示范围时保持默认时间，不影响内容。
                        }

                        await using var input = new FileStream(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
                        await using var output = entry.Open();
                        await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                    }
                },
                cancellationToken).ConfigureAwait(false);
            File.Move(tempPath, finalPath, overwrite: false);
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(tempPath);
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDeleteFile(tempPath);
            _logger.LogWarning(exception, "备份实例失败：{VersionId}", request.VersionId);
            return InstanceBackupResult.Failure(
                "备份实例失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 250));
        }

        long archiveBytes;
        try
        {
            archiveBytes = new FileInfo(finalPath).Length;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            archiveBytes = 0;
        }

        _logger.LogInformation(
            "已备份实例 {VersionId}：{BackupPath}（{Files} 个文件，{SourceBytes} 字节，压缩包 {ArchiveBytes} 字节）",
            request.VersionId,
            finalPath,
            files.Count,
            totalBytes,
            archiveBytes);
        return InstanceBackupResult.Success(finalPath, files.Count, totalBytes, archiveBytes);
    }

    public async Task<InstanceRestoreResult> RestoreAsync(InstanceRestoreRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryResolveRoot(request.GameDirectory, out var root))
            return InstanceRestoreResult.Failure("游戏目录必须是绝对路径，无法恢复备份。");

        var rawBackupPath = request.BackupFilePath ?? string.Empty;
        var backupPath = rawBackupPath.Trim();
        if (backupPath.Length == 0 || backupPath != rawBackupPath || !Path.IsPathFullyQualified(backupPath))
            return InstanceRestoreResult.Failure("备份文件必须是绝对路径（.zip）。");
        if (!backupPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return InstanceRestoreResult.Failure("备份文件必须是 .zip 压缩包。");

        try
        {
            var archiveInfo = new FileInfo(backupPath);
            if (!archiveInfo.Exists)
                return InstanceRestoreResult.Failure("备份文件不存在：" + backupPath);
            if (archiveInfo.Length > MaxArchiveBytes)
                return InstanceRestoreResult.Failure("备份文件过大（上限 4 GB），无法恢复。");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PathTooLongException)
        {
            return InstanceRestoreResult.Failure(
                "读取备份文件失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        try
        {
            using var archive = ZipFile.OpenRead(backupPath);
            var planned = new List<(ZipArchiveEntry Entry, string RelativePath)>();
            string? rootId = null;
            ZipArchiveEntry? versionJsonEntry = null;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long totalBytes = 0;

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                    return InstanceRestoreResult.Failure($"备份包中包含符号链接，无法恢复：{entry.FullName}。");

                var raw = entry.FullName;
                if (raw.Length == 0 || raw.Contains('\\') || raw.StartsWith('/'))
                    return InstanceRestoreResult.Failure($"备份包中包含无效路径：{raw}。");

                var isDirectory = raw.EndsWith('/');
                var trimmed = raw.TrimEnd('/');
                var slash = trimmed.IndexOf('/');
                if (slash <= 0)
                    return InstanceRestoreResult.Failure($"备份包中的条目必须位于版本目录下：{raw}。");

                var entryRoot = trimmed[..slash];
                if (!InstallRequestValidator.IsSafeVersionId(entryRoot) ||
                    !ModrinthModpackImportService.TryNormalizeRelativePath(entryRoot, out _))
                    return InstanceRestoreResult.Failure($"备份包中的版本目录名无效：{entryRoot}。");
                if (rootId is null)
                    rootId = entryRoot;
                else if (!string.Equals(rootId, entryRoot, StringComparison.OrdinalIgnoreCase))
                    return InstanceRestoreResult.Failure("备份包必须只包含一个版本目录，无法恢复。");

                var relative = trimmed[(slash + 1)..];
                if (relative.Length == 0)
                {
                    if (!isDirectory)
                        return InstanceRestoreResult.Failure($"备份包中包含无效路径：{raw}。");
                    continue;
                }

                if (!ModrinthModpackImportService.TryNormalizeRelativePath(relative, out var normalized))
                    return InstanceRestoreResult.Failure($"备份包中包含不安全的路径：{raw}。");
                if (isDirectory)
                    continue;
                if (!seen.Add(normalized))
                    return InstanceRestoreResult.Failure($"备份包中包含重复路径：{normalized}。");
                if (entry.Length < 0 || entry.Length > MaxSingleFileBytes)
                    return InstanceRestoreResult.Failure($"备份包中的文件过大（单个文件上限 2 GB）：{normalized}。");
                if (planned.Count >= MaxFiles)
                    return InstanceRestoreResult.Failure($"备份包包含的文件过多（上限 {MaxFiles} 个），无法恢复。");
                totalBytes += entry.Length;
                if (totalBytes > MaxTotalBytes)
                    return InstanceRestoreResult.Failure("备份包解压后总大小超过上限（8 GB），无法恢复。");

                if (string.Equals(normalized, rootId + ".json", StringComparison.OrdinalIgnoreCase))
                {
                    if (versionJsonEntry is not null)
                        return InstanceRestoreResult.Failure("备份包中包含多个版本 JSON，无法恢复。");
                    versionJsonEntry = entry;
                }

                planned.Add((entry, normalized));
            }

            if (rootId is null)
                return InstanceRestoreResult.Failure("备份包为空，无法恢复。");
            if (versionJsonEntry is null)
                return InstanceRestoreResult.Failure($"备份包中缺少版本 JSON（{rootId}/{rootId}.json），无法恢复。");
            if (versionJsonEntry.Length < 0 || versionJsonEntry.Length > MaxVersionJsonBytes)
                return InstanceRestoreResult.Failure("备份包中的版本 JSON 过大，无法恢复。");

            string jsonText;
            await using (var jsonStream = versionJsonEntry.Open())
            using (var reader = new StreamReader(jsonStream, Encoding.UTF8))
            {
                jsonText = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            }

            JsonObject versionJson;
            try
            {
                if (JsonNode.Parse(jsonText) is not JsonObject parsed)
                    return InstanceRestoreResult.Failure("备份包中的版本 JSON 格式不正确，无法恢复。");
                versionJson = parsed;
            }
            catch (JsonException)
            {
                return InstanceRestoreResult.Failure("备份包中的版本 JSON 无法解析，无法恢复。");
            }

            var requestedTarget = (request.TargetVersionId ?? string.Empty).Trim();
            var targetId = requestedTarget.Length == 0 ? $"{rootId}-restored" : requestedTarget;
            if (!InstallRequestValidator.IsSafeVersionId(targetId) ||
                !ModrinthModpackImportService.TryNormalizeRelativePath(targetId, out _))
                return InstanceRestoreResult.Failure("恢复目标版本名无效（不能包含路径分隔符或 Windows 保留名）。");

            var versionsRoot = Path.Combine(root, "versions");
            var targetDirectory = SafePath.ResolveUnder(versionsRoot, targetId);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (targetDirectory is null ||
                !string.Equals(
                    Path.GetDirectoryName(targetDirectory),
                    Path.TrimEndingDirectorySeparator(versionsRoot),
                    comparison))
                return InstanceRestoreResult.Failure("恢复目标版本路径无效。");
            if (Directory.Exists(targetDirectory) || File.Exists(targetDirectory))
                return InstanceRestoreResult.Failure($"恢复目标版本“{targetId}”已存在，请填写新的版本名或先删除该版本。");

            versionJson["id"] = targetId;
            var rewrittenJson = versionJson.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

            Directory.CreateDirectory(targetDirectory);
            try
            {
                foreach (var (entry, relative) in planned)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var isVersionJson = string.Equals(relative, rootId + ".json", StringComparison.OrdinalIgnoreCase);
                    // 恢复为新版本名时，版本 JSON 必须同时改名为 <目标版本名>.json（启动核心按目录同名 JSON 识别版本）。
                    var destinationRelative = isVersionJson ? targetId + ".json" : relative;
                    var destination = SafePath.ResolveUnder(targetDirectory, destinationRelative.Replace('/', Path.DirectorySeparatorChar));
                    if (destination is null)
                        throw new InvalidOperationException("恢复路径越界。");

                    var parent = Path.GetDirectoryName(destination);
                    if (!string.IsNullOrEmpty(parent))
                        Directory.CreateDirectory(parent);

                    if (isVersionJson)
                    {
                        await File.WriteAllTextAsync(destination, rewrittenJson, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        await using var input = entry.Open();
                        await using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                        await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                TryDeleteDirectory(targetDirectory);
                throw;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                TryDeleteDirectory(targetDirectory);
                _logger.LogWarning(exception, "解压备份失败：{BackupPath} → {TargetId}", backupPath, targetId);
                return InstanceRestoreResult.Failure(
                    "恢复备份失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 250));
            }

            _logger.LogInformation(
                "已从备份恢复实例：{BackupPath} → versions/{TargetId}（{Files} 个文件，{TotalBytes} 字节）",
                backupPath,
                targetId,
                planned.Count,
                totalBytes);
            return InstanceRestoreResult.Success(targetId, planned.Count, totalBytes);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (InvalidDataException)
        {
            return InstanceRestoreResult.Failure("备份文件不是有效的 zip 压缩包，或压缩包已损坏。");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "读取备份文件失败：{BackupPath}", backupPath);
            return InstanceRestoreResult.Failure(
                "读取备份文件失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 250));
        }
    }

    public async Task<IReadOnlyList<InstanceBackupInfo>> ListBackupsAsync(string gameDirectory, CancellationToken cancellationToken = default)
    {
        if (!TryResolveRoot(gameDirectory, out var root))
            return [];

        var backupsDirectory = Path.Combine(root, "backups");
        return await Task.Run(
            () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if (!Directory.Exists(backupsDirectory) || IsReparsePoint(backupsDirectory))
                        return (IReadOnlyList<InstanceBackupInfo>)[];

                    var backups = new List<InstanceBackupInfo>();
                    foreach (var path in Directory.EnumerateFiles(backupsDirectory, "*.zip", SearchOption.TopDirectoryOnly))
                    {
                        try
                        {
                            var info = new FileInfo(path);
                            backups.Add(new InstanceBackupInfo
                            {
                                FilePath = info.FullName,
                                FileName = info.Name,
                                SizeBytes = info.Length,
                                CreatedAt = new DateTimeOffset(info.LastWriteTime)
                            });
                        }
                        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                        {
                            _logger.LogDebug("跳过无法读取的备份文件：{FileName}：{ErrorType}", Path.GetFileName(path), exception.GetType().Name);
                        }
                    }

                    return (IReadOnlyList<InstanceBackupInfo>)backups
                        .OrderByDescending(item => item.CreatedAt)
                        .ThenBy(item => item.FileName, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _logger.LogDebug("读取备份列表失败：{ErrorType}", exception.GetType().Name);
                    return (IReadOnlyList<InstanceBackupInfo>)[];
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static bool TryResolveRoot(string gameDirectory, out string root)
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

    private static bool TryResolveVersionDirectory(
        string gameDirectory,
        string versionId,
        out string root,
        out string versionsRoot,
        out string versionDirectory)
    {
        root = string.Empty;
        versionsRoot = string.Empty;
        versionDirectory = string.Empty;
        if (!TryResolveRoot(gameDirectory, out root))
            return false;
        if (!InstallRequestValidator.IsSafeVersionId(versionId))
            return false;

        try
        {
            versionsRoot = Path.Combine(root, "versions");
            var target = SafePath.ResolveUnder(versionsRoot, versionId);
            if (target is null)
                return false;
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!string.Equals(
                    Path.GetDirectoryName(target),
                    Path.TrimEndingDirectorySeparator(versionsRoot),
                    comparison))
                return false;

            versionDirectory = target;
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static bool IsReparsePoint(string path)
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

    private static string SanitizeBackupName(string versionId)
    {
        var chars = versionId
            .Select(character => character is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' || char.IsControl(character)
                ? '-'
                : character)
            .ToArray();
        var name = new string(chars).Trim().TrimEnd('.', ' ');
        return name.Length == 0 ? "instance" : name;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
