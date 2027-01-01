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

    /// <summary>本次启动使用的账号类型，默认离线；外置登录由后端读取内存会话并使用 authlib-injector。</summary>
    public AccountMode AccountMode { get; init; } = AccountMode.Offline;

    /// <summary>外置登录的认证服务器 API 根地址（用于与内存会话匹配；不含密码）。</summary>
    public string ExternalAuthServer { get; init; } = string.Empty;

    /// <summary>外置登录的邮箱/用户名（用于与内存会话匹配；不含密码）。</summary>
    public string ExternalEmail { get; init; } = string.Empty;

    public int MinMemoryMb { get; init; } = LauncherRules.DefaultMinMemoryMb;

    public int MaxMemoryMb { get; init; } = LauncherRules.DefaultMaxMemoryMb;

    /// <summary>版本隔离策略。决定使用版本目录还是共享 .minecraft 根目录作为游戏目录。</summary>
    public VersionIsolationMode VersionIsolationMode { get; init; } = FoxesLauncher.Core.Models.VersionIsolationMode.Auto;

    /// <summary>游戏窗口宽度；0 且高度为 0 时使用游戏默认窗口尺寸。</summary>
    public int WindowWidth { get; init; }

    /// <summary>游戏窗口高度；0 且宽度为 0 时使用游戏默认窗口尺寸。</summary>
    public int WindowHeight { get; init; }

    /// <summary>垃圾回收器偏好，默认 G1。</summary>
    public GameGcMode GcMode { get; init; } = GameGcMode.G1;

    /// <summary>额外 JVM 参数（空格分隔）；默认空。</summary>
    public string AdditionalJvmArguments { get; init; } = string.Empty;

    /// <summary>是否以全屏启动游戏（向游戏参数追加 --fullscreen）；默认关闭。全屏时忽略窗口宽高。</summary>
    public bool LaunchFullscreen { get; init; }
}
