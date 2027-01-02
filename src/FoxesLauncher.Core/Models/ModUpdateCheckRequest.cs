namespace FoxesLauncher.Core.Models;

/// <summary>检查某个实例已启用 mod 的 Modrinth 更新。</summary>
public sealed record ModUpdateCheckRequest
{
    public required string GameDirectory { get; init; }

    /// <summary>目标实例版本目录名；只扫描 versions/&lt;VersionId&gt;/mods 顶层的 .jar。</summary>
    public required string VersionId { get; init; }

    public required string MinecraftVersion { get; init; }

    public GameLoaderKind Loader { get; init; }
}
