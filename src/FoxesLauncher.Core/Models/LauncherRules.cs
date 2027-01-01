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

    /// <summary>离线玩家名需为 3–16 位字母、数字或下划线。</summary>
    public static bool IsValidPlayerName(string? playerName) =>
        !string.IsNullOrEmpty(playerName) && PlayerNameRegex().IsMatch(playerName);

    [GeneratedRegex(@"^[A-Za-z0-9_]{3,16}$", RegexOptions.CultureInvariant)]
    private static partial Regex PlayerNameRegex();
}
