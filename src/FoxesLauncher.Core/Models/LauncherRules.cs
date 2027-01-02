using System.Text.RegularExpressions;

namespace FoxesLauncher.Core.Models;

/// <summary>
/// 设置与启动请求共用的取值约束。
/// </summary>
public static partial class LauncherRules
{
    public const int MinAllowedMemoryMb = 512;
    public const int MaxAllowedMemoryMb = 65_536;
    public const int DefaultMinMemoryMb = 512;
    public const int DefaultMaxMemoryMb = 4096;
    public const string DefaultPlayerName = "Foxes";
    public const string ManagedJavaDirectoryName = "java";

    /// <summary>可自动下载的托管 Java 运行时主版本（Mojang 官方与 Adoptium 两种来源共用）。</summary>
    public static IReadOnlyList<int> SupportedJavaDownloadMajors { get; } = [8, 17, 21, 25];

    public static bool IsSupportedJavaDownloadMajor(int majorVersion) => majorVersion is 8 or 17 or 21 or 25;
    public const int MinWindowWidth = 640;
    public const int MaxWindowWidth = 7680;
    public const int MinWindowHeight = 360;
    public const int MaxWindowHeight = 4320;
    public const int MaxAdditionalJvmArgumentsLength = 512;
    public const int MaxAdditionalJvmArgumentCount = 32;
    public const int MaxAdditionalJvmArgumentLength = 160;

    /// <summary>
    /// 校验窗口分辨率。0×0 表示使用游戏默认窗口尺寸；宽高必须同时设置。
    /// </summary>
    public static string? ValidateResolution(int width, int height)
    {
        if (width == 0 && height == 0)
            return null;

        if (width == 0 || height == 0)
            return "窗口宽度和高度需要同时设置，或都填 0 使用游戏默认值。";

        if (width is < MinWindowWidth or > MaxWindowWidth)
            return $"窗口宽度必须在 {MinWindowWidth} 到 {MaxWindowWidth} 之间（0 表示使用游戏默认值）。";

        if (height is < MinWindowHeight or > MaxWindowHeight)
            return $"窗口高度必须在 {MinWindowHeight} 到 {MaxWindowHeight} 之间（0 表示使用游戏默认值）。";

        return null;
    }

    public static string? ValidateGcMode(GameGcMode mode) =>
        Enum.IsDefined(mode) ? null : "GC 选项无效。";

    /// <summary>解析额外 JVM 参数：按空白分隔为多个令牌，不支持引号。</summary>
    public static IReadOnlyList<string> ParseAdditionalJvmArguments(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
            return [];

        return arguments.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>校验额外 JVM 参数；返回 <see langword="null"/> 表示有效。</summary>
    public static string? ValidateAdditionalJvmArguments(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
            return null;

        if (arguments.Length > MaxAdditionalJvmArgumentsLength)
            return $"额外 JVM 参数过长（最多 {MaxAdditionalJvmArgumentsLength} 个字符）。";

        if (arguments.Any(char.IsControl))
            return "额外 JVM 参数不能包含换行或控制字符。";

        if (arguments.Contains('"') || arguments.Contains('\''))
            return "额外 JVM 参数不支持引号；多个参数请用空格分隔。";

        var tokens = ParseAdditionalJvmArguments(arguments);
        if (tokens.Count > MaxAdditionalJvmArgumentCount)
            return $"额外 JVM 参数最多 {MaxAdditionalJvmArgumentCount} 项。";

        foreach (var token in tokens)
        {
            if (token.Length > MaxAdditionalJvmArgumentLength)
                return $"额外 JVM 参数单项过长（最多 {MaxAdditionalJvmArgumentLength} 个字符）。";

            if (!token.StartsWith('-'))
                return $"额外 JVM 参数必须以 - 开头：{token}";

            if (token.StartsWith("-Xms", StringComparison.Ordinal) ||
                token.StartsWith("-Xmx", StringComparison.Ordinal))
                return "内存请在内存设置中调整，不要在额外 JVM 参数中填写 -Xms 或 -Xmx。";

            if (token is "-cp" or "-classpath" or "-jar")
                return "请不要在额外 JVM 参数中指定 -cp、-classpath 或 -jar。";
        }

        return null;
    }

    /// <summary>离线玩家名需为 3–16 位字母、数字或下划线。</summary>
    public static bool IsValidPlayerName(string? playerName) =>
        !string.IsNullOrEmpty(playerName) && PlayerNameRegex().IsMatch(playerName);

    [GeneratedRegex(@"^[A-Za-z0-9_]{3,16}$", RegexOptions.CultureInvariant)]
    private static partial Regex PlayerNameRegex();
}
