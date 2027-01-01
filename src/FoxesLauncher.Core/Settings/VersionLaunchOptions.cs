using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Settings;

/// <summary>
/// 某个游戏版本专属的启动选项覆盖。存在覆盖时，整组启动选项（内存、窗口、GC 与额外 JVM 参数）替代全局设置；
/// Java、下载源、版本隔离与玩家名仍来自全局设置。
/// </summary>
public sealed record VersionLaunchOptions
{
    public int MinMemoryMb { get; init; } = LauncherRules.DefaultMinMemoryMb;

    public int MaxMemoryMb { get; init; } = LauncherRules.DefaultMaxMemoryMb;

    /// <summary>游戏窗口宽度；0 且高度为 0 时使用游戏默认窗口尺寸。</summary>
    public int WindowWidth { get; init; }

    /// <summary>游戏窗口高度；0 且宽度为 0 时使用游戏默认窗口尺寸。</summary>
    public int WindowHeight { get; init; }

    public GameGcMode GcMode { get; init; } = GameGcMode.G1;

    /// <summary>额外 JVM 参数（空格分隔），默认空。</summary>
    public string AdditionalJvmArguments { get; init; } = string.Empty;

    /// <summary>是否以全屏启动该版本（向游戏参数追加 --fullscreen）；默认关闭。全屏时忽略窗口宽高。</summary>
    public bool LaunchFullscreen { get; init; }

    /// <summary>取全局设置中的启动选项，作为新建按版本覆盖时的初始值。</summary>
    public static VersionLaunchOptions FromSettings(LauncherSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return new VersionLaunchOptions
        {
            MinMemoryMb = settings.MinMemoryMb,
            MaxMemoryMb = settings.MaxMemoryMb,
            WindowWidth = settings.WindowWidth,
            WindowHeight = settings.WindowHeight,
            GcMode = settings.GcMode,
            AdditionalJvmArguments = settings.AdditionalJvmArguments ?? string.Empty,
            LaunchFullscreen = settings.LaunchFullscreen
        };
    }
}
