namespace FoxesLauncher.Core.Models;

/// <summary>为已安装的 Minecraft 版本安装加载器（当前支持 Fabric）的请求。</summary>
public sealed record LoaderInstallRequest
{
    public string GameDirectory { get; init; } = string.Empty;

    /// <summary>要继承的 Minecraft 原版版本（必须已安装在游戏目录中）。</summary>
    public string MinecraftVersion { get; init; } = string.Empty;

    public GameLoaderKind Loader { get; init; } = GameLoaderKind.Fabric;

    public string LoaderVersion { get; init; } = string.Empty;

    /// <summary>目标版本 ID；为空时使用 “{Minecraft 版本}-fabric-{加载器版本}”。</summary>
    public string? VersionId { get; init; }

    public DownloadSource DownloadSource { get; init; } = DownloadSource.Official;

    /// <summary>解析最终写入的版本目录名。</summary>
    public string ResolveVersionId()
    {
        if (!string.IsNullOrWhiteSpace(VersionId))
            return VersionId.Trim();

        var suffix = Loader switch
        {
            GameLoaderKind.Fabric => "fabric",
            GameLoaderKind.Quilt => "quilt",
            _ => "loader"
        };

        return $"{MinecraftVersion.Trim()}-{suffix}-{LoaderVersion.Trim()}";
    }
}
