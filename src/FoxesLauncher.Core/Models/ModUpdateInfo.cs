namespace FoxesLauncher.Core.Models;

/// <summary>一个已安装 mod 文件在 Modrinth 上存在更新。</summary>
public sealed record ModUpdateInfo
{
    public required string ProjectId { get; init; }

    public required string ProjectTitle { get; init; }

    /// <summary>mods 目录中当前文件的文件名（已启用状态）。</summary>
    public required string CurrentFileName { get; init; }

    public required string CurrentSha1 { get; init; }

    public required string LatestVersionNumber { get; init; }

    public string LatestVersionType { get; init; } = string.Empty;

    public required string LatestFileName { get; init; }

    public required string LatestFileSha1 { get; init; }
}
