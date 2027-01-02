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

    /// <summary>下载托管 Java 运行时使用的来源，默认 Mojang 官方运行时；Adoptium 使用 Eclipse Temurin。</summary>
    public JavaDownloadSource JavaDownloadSource { get; init; } = JavaDownloadSource.Mojang;

    /// <summary>离线模式玩家名。</summary>
    public string PlayerName { get; init; } = LauncherRules.DefaultPlayerName;

    /// <summary>启动账号类型，默认离线；外置登录的密码与访问令牌不会写入设置文件。</summary>
    public AccountMode AccountMode { get; init; } = AccountMode.Offline;

    /// <summary>外置 Yggdrasil 认证服务器的 API 根地址（仅账号类型为外置登录时使用）。</summary>
    public string ExternalAuthServer { get; init; } = string.Empty;

    /// <summary>外置登录的邮箱/用户名（仅账号类型为外置登录时使用；密码不保存）。</summary>
    public string ExternalEmail { get; init; } = string.Empty;

    public int MinMemoryMb { get; init; } = LauncherRules.DefaultMinMemoryMb;

    public int MaxMemoryMb { get; init; } = LauncherRules.DefaultMaxMemoryMb;

    /// <summary>版本隔离策略，默认自动：含实例数据的版本目录会被隔离。</summary>
    public VersionIsolationMode VersionIsolationMode { get; init; } = FoxesLauncher.Core.Models.VersionIsolationMode.Auto;

    /// <summary>安装版本与补全资源时使用的下载源，默认 Mojang 官方源。</summary>
    public DownloadSource DownloadSource { get; init; } = DownloadSource.Official;

    /// <summary>游戏窗口宽度；0 且高度为 0 时使用游戏默认窗口尺寸。</summary>
    public int WindowWidth { get; init; }

    /// <summary>游戏窗口高度；0 且宽度为 0 时使用游戏默认窗口尺寸。</summary>
    public int WindowHeight { get; init; }

    /// <summary>垃圾回收器偏好，默认 G1（保持既有行为）。</summary>
    public GameGcMode GcMode { get; init; } = GameGcMode.G1;

    /// <summary>额外 JVM 参数（空格分隔），默认空。</summary>
    public string AdditionalJvmArguments { get; init; } = string.Empty;

    /// <summary>是否以全屏启动游戏（向游戏参数追加 --fullscreen）；默认关闭。全屏时忽略窗口宽高。</summary>
    public bool LaunchFullscreen { get; init; }

    /// <summary>启动前检查发现可补全的缺失/损坏文件时，点击启动会先自动补全再启动；默认关闭。</summary>
    public bool AutoRepairBeforeLaunch { get; init; }

    public static LauncherSettings CreateDefault(string gameDirectory) => new()
    {
        GameDirectory = gameDirectory
    };
}
