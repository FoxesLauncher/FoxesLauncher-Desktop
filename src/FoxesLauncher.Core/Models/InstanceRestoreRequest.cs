namespace FoxesLauncher.Core.Models;

/// <summary>从备份 zip 恢复实例：解压到 versions/&lt;TargetVersionId&gt;，不覆盖已有版本。</summary>
public sealed record InstanceRestoreRequest
{
    public required string GameDirectory { get; init; }

    /// <summary>备份 zip 的绝对路径。</summary>
    public required string BackupFilePath { get; init; }

    /// <summary>恢复后的版本名；留空时自动使用“&lt;备份内版本名&gt;-restored”。目标已存在时拒绝，不覆盖。</summary>
    public string? TargetVersionId { get; init; }
}
