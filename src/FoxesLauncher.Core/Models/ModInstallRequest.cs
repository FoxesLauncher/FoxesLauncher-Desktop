namespace FoxesLauncher.Core.Models;

/// <summary>从 Modrinth 为指定实例安装 mod 最新兼容版本的请求。</summary>
public sealed record ModInstallRequest
{
    public required string GameDirectory { get; init; }

    /// <summary>要安装到的实例版本目录名；文件写入 versions/&lt;VersionId&gt;/mods。</summary>
    public required string VersionId { get; init; }

    /// <summary>实例对应的原版 Minecraft 版本号，用于筛选兼容的 mod 版本。</summary>
    public required string MinecraftVersion { get; init; }

    /// <summary>实例的加载器，用于筛选兼容版本；仅 Fabric / Quilt / Forge / NeoForge 支持。</summary>
    public GameLoaderKind Loader { get; init; }

    /// <summary>Modrinth 项目 ID 或 slug。</summary>
    public required string ProjectId { get; init; }

    /// <summary>项目标题（用于日志/错误文案，可空）。</summary>
    public string ProjectTitle { get; init; } = string.Empty;
}
