using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Settings;

/// <summary>
/// 可持久化的启动器设置。实例是不可变快照，通过 <c>with</c> 表达式生成修改后的副本。
/// </summary>
public sealed record LauncherSettings
{
    /// <summary>Minecraft 游戏目录（.minecraft）的绝对路径。</summary>
    public string GameDirectory { get; init; } = string.Empty;

    /// <summary>手动指定的 Java 可执行文件；为 <see langword="null"/> 时自动检测。</summary>
    public string? JavaExecutablePath { get; init; }

    /// <summary>离线模式玩家名。</summary>
    public string PlayerName { get; init; } = LauncherRules.DefaultPlayerName;

    public int MinMemoryMb { get; init; } = LauncherRules.DefaultMinMemoryMb;

    public int MaxMemoryMb { get; init; } = LauncherRules.DefaultMaxMemoryMb;

    /// <summary>版本隔离策略，默认自动：含实例数据的版本目录会被隔离。</summary>
    public VersionIsolationMode VersionIsolationMode { get; init; } = FoxesLauncher.Core.Models.VersionIsolationMode.Auto;

    /// <summary>安装版本与补全资源时使用的下载源，默认 Mojang 官方源。</summary>
    public DownloadSource DownloadSource { get; init; } = DownloadSource.Official;

    public static LauncherSettings CreateDefault(string gameDirectory) => new()
    {
        GameDirectory = gameDirectory
    };
}
