namespace FoxesLauncher.Core.Models;

/// <summary>&lt;游戏目录&gt;/backups/ 中的一个备份文件。</summary>
public sealed record InstanceBackupInfo
{
    /// <summary>备份 zip 的完整路径。</summary>
    public required string FilePath { get; init; }

    public required string FileName { get; init; }

    public long SizeBytes { get; init; }

    /// <summary>备份文件写入时间（取文件最后写入时间）。</summary>
    public DateTimeOffset CreatedAt { get; init; }
}
