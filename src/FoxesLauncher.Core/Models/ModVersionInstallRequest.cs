namespace FoxesLauncher.Core.Models;

/// <summary>从 Modrinth 为指定实例安装某个 mod 的指定兼容版本（并安装该版本声明的必需依赖）。</summary>
public sealed record ModVersionInstallRequest
{
    public required string GameDirectory { get; init; }

    /// <summary>要安装到的实例版本目录名；文件写入 versions/&lt;VersionId&gt;/mods。</summary>
    public required string VersionId { get; init; }

    public required string MinecraftVersion { get; init; }

    public GameLoaderKind Loader { get; init; }

    public required string ProjectId { get; init; }

    public string ProjectTitle { get; init; } = string.Empty;

    /// <summary>要安装的 mod 版本 ID（来自 <see cref="ModVersionSummary.VersionId"/>）。</summary>
    public required string ModVersionId { get; init; }
}
