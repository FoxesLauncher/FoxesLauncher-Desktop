namespace FoxesLauncher.Core.Models;

/// <summary>为已安装版本补全缺失或损坏的客户端 jar、运行库、本地库与资源的请求。</summary>
public sealed record CompleteResourcesRequest
{
    public string GameDirectory { get; init; } = string.Empty;

    public string VersionId { get; init; } = string.Empty;

    public DownloadSource DownloadSource { get; init; } = DownloadSource.Official;
}
