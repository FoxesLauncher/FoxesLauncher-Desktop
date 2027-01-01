namespace FoxesLauncher.Core.Models;

/// <summary>为已安装的 Minecraft 版本安装加载器（当前支持 Fabric、Quilt 与 Forge）的请求。</summary>
public sealed record LoaderInstallRequest
{
    public string GameDirectory { get; init; } = string.Empty;

    /// <summary>要继承的 Minecraft 原版版本（必须已安装在游戏目录中）。</summary>
    public string MinecraftVersion { get; init; } = string.Empty;

    public GameLoaderKind Loader { get; init; } = GameLoaderKind.Fabric;

    public string LoaderVersion { get; init; } = string.Empty;

    /// <summary>目标版本 ID；为空时使用默认版本名（Fabric：{mc}-fabric-{loader}；Quilt：{mc}-quilt-{loader}；Forge：{mc}-forge-{loader}）。</summary>
    public string? VersionId { get; init; }

    public DownloadSource DownloadSource { get; init; } = DownloadSource.Official;

    /// <summary>可选的 Java 可执行文件；Forge 官方安装器需要 Java，留空时自动选择。</summary>
    public string? JavaExecutablePath { get; init; }

    /// <summary>默认版本目录名（未指定 VersionId 时使用）。</summary>
    public string DefaultVersionId => $"{MinecraftVersion.Trim()}-{LoaderSuffix}-{LoaderVersion.Trim()}";

    /// <summary>解析最终写入/期望的版本目录名。</summary>
    public string ResolveVersionId() =>
        string.IsNullOrWhiteSpace(VersionId) ? DefaultVersionId : VersionId.Trim();

    private string LoaderSuffix => Loader switch
    {
        GameLoaderKind.Fabric => "fabric",
        GameLoaderKind.Quilt => "quilt",
        GameLoaderKind.Forge => "forge",
        _ => "loader"
    };
}
