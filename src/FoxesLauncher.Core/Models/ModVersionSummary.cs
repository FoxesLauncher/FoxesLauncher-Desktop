namespace FoxesLauncher.Core.Models;

/// <summary>Modrinth 项目的一个兼容版本摘要，用于让用户选择历史版本安装。</summary>
public sealed record ModVersionSummary
{
    /// <summary>Modrinth 版本 ID（安装指定版本时使用）。</summary>
    public required string VersionId { get; init; }

    /// <summary>版本号，例如 mc1.21.8-0.7.2-fabric。</summary>
    public required string VersionNumber { get; init; }

    /// <summary>版本类型：release / beta / alpha。</summary>
    public string VersionType { get; init; } = string.Empty;

    /// <summary>主文件名。</summary>
    public required string FileName { get; init; }

    /// <summary>主文件 SHA1（安装时由服务端校验）。</summary>
    public required string FileSha1 { get; init; }

    public long FileSizeBytes { get; init; }

    /// <summary>发布时间（Modrinth date_published；无法解析时为 null）。</summary>
    public DateTimeOffset? PublishedAt { get; init; }
}
