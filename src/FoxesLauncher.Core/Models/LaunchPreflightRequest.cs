namespace FoxesLauncher.Core.Models;

/// <summary>不实际启动游戏、只检查启动环境是否就绪的请求。</summary>
public sealed record LaunchPreflightRequest
{
    public string GameDirectory { get; init; } = string.Empty;

    public string VersionId { get; init; } = string.Empty;

    public VersionIsolationMode VersionIsolationMode { get; init; } = VersionIsolationMode.Auto;
}
