namespace FoxesLauncher.Core.Models;

/// <summary>Modrinth 搜索命中的 mod 摘要（只读展示用）。</summary>
public sealed record ModProjectSummary
{
    /// <summary>Modrinth 项目 ID（用于后续查询版本与安装）。</summary>
    public required string ProjectId { get; init; }

    public string Slug { get; init; } = string.Empty;

    public required string Title { get; init; }

    public string Description { get; init; } = string.Empty;

    public string Author { get; init; } = string.Empty;

    public long Downloads { get; init; }
}
