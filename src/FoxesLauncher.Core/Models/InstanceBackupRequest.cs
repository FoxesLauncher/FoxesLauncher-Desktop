namespace FoxesLauncher.Core.Models;

/// <summary>把某个实例的 versions/&lt;VersionId&gt; 目录打包为 zip 备份。</summary>
public sealed record InstanceBackupRequest
{
    public required string GameDirectory { get; init; }

    /// <summary>要备份的实例版本目录名；只备份 versions/&lt;VersionId&gt; 目录。</summary>
    public required string VersionId { get; init; }
}
