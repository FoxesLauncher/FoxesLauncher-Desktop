namespace FoxesLauncher.Core.Models;

/// <summary>启动日志来源。</summary>
public enum LaunchLogKind
{
    /// <summary>启动器/启动核心自身的进度日志。</summary>
    Launcher,

    /// <summary>游戏标准输出或标准错误。</summary>
    Game,

    /// <summary>游戏进程已退出。</summary>
    GameExited
}

/// <summary>
/// 启动过程中产生的一条日志。
/// </summary>
/// <param name="Timestamp">产生时间。</param>
/// <param name="Kind">日志来源。</param>
/// <param name="Message">日志正文。</param>
/// <param name="ExitCode">仅当 <see cref="Kind"/> 为 <see cref="LaunchLogKind.GameExited"/> 时有效。</param>
public sealed record LaunchLogEntry(
    DateTimeOffset Timestamp,
    LaunchLogKind Kind,
    string Message,
    int? ExitCode = null);
