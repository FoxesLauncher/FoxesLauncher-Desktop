namespace FoxesLauncher.Core.Models;

/// <summary>
/// 一次游戏启动请求。
/// </summary>
public sealed record LaunchRequest
{
    public required string GameDirectory { get; init; }

    /// <summary>要启动的版本目录名。</summary>
    public required string VersionId { get; init; }

    /// <summary>手动指定的 Java 可执行文件；为 <see langword="null"/> 时自动选择。</summary>
    public string? JavaExecutablePath { get; init; }

    /// <summary>离线模式使用的玩家名。</summary>
    public required string PlayerName { get; init; }

    public int MinMemoryMb { get; init; } = LauncherRules.DefaultMinMemoryMb;

    public int MaxMemoryMb { get; init; } = LauncherRules.DefaultMaxMemoryMb;

    /// <summary>版本隔离策略。决定使用版本目录还是共享 .minecraft 根目录作为游戏目录。</summary>
    public VersionIsolationMode VersionIsolationMode { get; init; } = FoxesLauncher.Core.Models.VersionIsolationMode.Auto;
}