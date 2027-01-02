namespace FoxesLauncher.Core.Models;

/// <summary>检查某个实例中已启用 mod 的缺失必需依赖（按 Modrinth 版本声明的 required 依赖）。</summary>
public sealed record ModDependencyCheckRequest
{
    public required string GameDirectory { get; init; }

    /// <summary>目标实例版本目录名；只扫描 versions/&lt;VersionId&gt;/mods 顶层的已启用 .jar。</summary>
    public required string VersionId { get; init; }

    public required string MinecraftVersion { get; init; }

    public GameLoaderKind Loader { get; init; }
}
