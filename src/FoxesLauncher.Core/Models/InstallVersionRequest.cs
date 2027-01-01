namespace FoxesLauncher.Core.Models;

/// <summary>从版本清单安装某个 Minecraft 版本的请求。</summary>
public sealed record InstallVersionRequest
{
    public string GameDirectory { get; init; } = string.Empty;

    public string VersionId { get; init; } = string.Empty;

    public DownloadSource DownloadSource { get; init; } = DownloadSource.Official;
}
