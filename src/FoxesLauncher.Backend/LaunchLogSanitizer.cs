using FoxesLauncher.Core.Security;
using ProjBobcat.Class.Model;

namespace FoxesLauncher.Backend;

/// <summary>
/// 把 ProjBobcat 的事件/错误转换成可安全展示和记录的文本：隐藏完整启动命令行中的凭据，
/// 并对错误文本统一脱敏与限长。独立成静态类以便做回归测试。
/// </summary>
internal static class LaunchLogSanitizer
{
    private const int MaxErrorLength = 1000;
    private const int MaxExceptionLength = 400;
    private const int MaxGameLogLength = 4000;

    /// <summary>处理 ProjBobcat 的启动阶段日志条目；返回 null 表示忽略。</summary>
    public static string? FormatProgress(string item, TimeSpan elapsed)
    {
        var trimmed = item.Trim();
        if (trimmed.Length == 0)
            return null;

        // ProjBobcat 会把完整的启动命令行作为一条日志发出，其中包含访问令牌和玩家名。
        // 这条日志整体隐藏，而不是逐字段替换，避免任何格式变体意外泄露。
        if (trimmed.Contains("--accessToken", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("--username", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("auth_access_token", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains('\n') ||
            trimmed.Contains('\r'))
        {
            return "启动参数已生成（敏感内容已隐藏）。";
        }

        var message = elapsed > TimeSpan.Zero
            ? $"{trimmed}（{elapsed.TotalMilliseconds:F0} ms）"
            : trimmed;

        return SensitiveDataRedactor.RedactAndTruncate(message);
    }

    /// <summary>把 ProjBobcat 的 ErrorModel 字段组合为一条安全、面向用户的错误消息。</summary>
    public static string FormatError(
        LaunchErrorType errorType,
        string? error,
        string? errorMessage,
        string? cause,
        Exception? exception,
        bool externalAccount = false)
    {
        var prefix = errorType switch
        {
            LaunchErrorType.NoJava => "未找到可用的 Java 运行时",
            LaunchErrorType.AuthFailed => externalAccount ? "外置账号认证失败" : "账号认证失败",
            LaunchErrorType.DecompressFailed => "解压游戏运行库失败",
            LaunchErrorType.UnsupportedOperatingSystem => "当前操作系统不受支持",
            LaunchErrorType.IncompleteArguments => "启动参数不完整",
            _ => "游戏启动失败"
        };

        var details = new List<string>();

        if (!string.IsNullOrWhiteSpace(error))
            details.Add(error.Trim());
        if (!string.IsNullOrWhiteSpace(errorMessage))
            details.Add(errorMessage.Trim());
        if (!string.IsNullOrWhiteSpace(cause))
            details.Add(cause.Trim());
        if (exception is not null && !string.IsNullOrWhiteSpace(exception.Message))
            details.Add(exception.Message.Trim());

        var message = details.Count == 0 ? prefix + "。" : $"{prefix}：{string.Join("；", details)}";
        return SensitiveDataRedactor.RedactAndTruncate(message, MaxErrorLength);
    }

    /// <summary>异常消息可能来自第三方库，同样需要脱敏与限长。</summary>
    public static string FormatExceptionMessage(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return SensitiveDataRedactor.RedactAndTruncate(exception.Message, MaxExceptionLength);
    }

    /// <summary>游戏 stdout/stderr 或退出信息也可能意外包含凭据，统一脱敏与限长。</summary>
    public static string FormatGameLogLine(string rawLine) =>
        SensitiveDataRedactor.RedactAndTruncate(rawLine, MaxGameLogLength);

    public static string FormatExitMessage(Exception? exception, int exitCode)
    {
        var message = exception is null
            ? $"游戏进程已退出（退出码 {exitCode}）。"
            : $"游戏进程异常退出（退出码 {exitCode}）：{exception.Message}";

        return SensitiveDataRedactor.RedactAndTruncate(message);
    }
}
