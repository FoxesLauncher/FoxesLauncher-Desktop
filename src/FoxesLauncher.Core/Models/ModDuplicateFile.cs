namespace FoxesLauncher.Core.Models;

/// <summary>同一 Modrinth 项目重复组中的一个已启用 jar 文件及其版本信息。</summary>
public sealed record ModDuplicateFile
{
    /// <summary>mods 目录中的文件名。</summary>
    public required string FileName { get; init; }

    /// <summary>Modrinth 版本号，例如 mc1.21.8-0.7.2-fabric；接口未提供时为空字符串。</summary>
    public required string VersionNumber { get; init; }

    public string VersionId { get; init; } = string.Empty;

    /// <summary>版本类型：release / beta / alpha。</summary>
    public string VersionType { get; init; } = string.Empty;

    /// <summary>发布时间（Modrinth date_published；无法解析时为 null）。</summary>
    public DateTimeOffset? PublishedAt { get; init; }
}
