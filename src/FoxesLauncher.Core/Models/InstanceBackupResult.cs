namespace FoxesLauncher.Core.Models;

/// <summary>实例备份结果。</summary>
public sealed record InstanceBackupResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    /// <summary>备份 zip 的完整路径（位于 &lt;游戏目录&gt;/backups/）。</summary>
    public string BackupFilePath { get; init; } = string.Empty;

    public int FileCount { get; init; }

    /// <summary>备份前文件总字节数（未压缩）。</summary>
    public long SourceBytes { get; init; }

    /// <summary>备份 zip 文件字节数。</summary>
    public long ArchiveBytes { get; init; }

    public static InstanceBackupResult Success(string backupFilePath, int fileCount, long sourceBytes, long archiveBytes) => new()
    {
        Succeeded = true,
        BackupFilePath = backupFilePath,
        FileCount = fileCount,
        SourceBytes = sourceBytes,
        ArchiveBytes = archiveBytes
    };

    public static InstanceBackupResult Failure(string errorMessage) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage
    };
}
