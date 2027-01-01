namespace FoxesLauncher.Core.Models;

/// <summary>
/// 启动请求的即时结果。它只表示游戏进程是否成功启动，不表示游戏进程已退出。
/// </summary>
public sealed record LaunchResult
{
    public bool Succeeded { get; init; }

    /// <summary>成功启动时的进程 ID。</summary>
    public int? ProcessId { get; init; }

    /// <summary>启动失败时面向用户的错误信息。</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>启动核心报告的耗时。</summary>
    public TimeSpan Elapsed { get; init; }

    public static LaunchResult Success(int processId, TimeSpan elapsed) => new()
    {
        Succeeded = true,
        ProcessId = processId,
        Elapsed = elapsed
    };

    public static LaunchResult Failure(string errorMessage, TimeSpan elapsed = default) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage,
        Elapsed = elapsed
    };
}
