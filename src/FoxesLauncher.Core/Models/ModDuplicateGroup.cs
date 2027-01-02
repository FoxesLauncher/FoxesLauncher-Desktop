namespace FoxesLauncher.Core.Models;

/// <summary>属于同一 Modrinth 项目、同时启用的多个 mod 文件（同一 mod 的多版本冲突）。</summary>
public sealed record ModDuplicateGroup
{
    public required string ProjectId { get; init; }

    public required string ProjectTitle { get; init; }

    /// <summary>组内文件：按发布时间从新到旧排序（无法解析日期的排在最后），第一个为最新文件。</summary>
    public required IReadOnlyList<ModDuplicateFile> Files { get; init; }
}
