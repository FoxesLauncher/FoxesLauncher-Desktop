namespace FoxesLauncher.Core.Models;

/// <summary>检查某个实例中属于同一 Modrinth 项目的重复（多版本）已启用 mod。</summary>
public sealed record ModDuplicateCheckRequest
{
    public required string GameDirectory { get; init; }

    /// <summary>目标实例版本目录名；只扫描 versions/&lt;VersionId&gt;/mods 顶层的已启用 .jar。</summary>
    public required string VersionId { get; init; }
}
