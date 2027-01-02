using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Settings;

/// <summary>
/// 设置路径的规范化与校验。界面与持久化层使用同一套规则。
/// </summary>
public static class LauncherSettingsValidator
{
    /// <summary>
    /// 展开环境变量并整理路径格式；无法解析为绝对路径的值保持原样，交由 <see cref="Validate"/> 报告。
    /// </summary>
    public static LauncherSettings Normalize(LauncherSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var javaPath = string.IsNullOrWhiteSpace(settings.JavaExecutablePath)
            ? null
            : NormalizePath(settings.JavaExecutablePath);

        return settings with
        {
            GameDirectory = NormalizePath(settings.GameDirectory),
            JavaExecutablePath = javaPath,
            PlayerName = settings.PlayerName.Trim(),
            ExternalAuthServer = ExternalAccountRules.NormalizeAuthServer(settings.ExternalAuthServer),
            ExternalEmail = ExternalAccountRules.NormalizeEmail(settings.ExternalEmail),
            AdditionalJvmArguments = (settings.AdditionalJvmArguments ?? string.Empty).Trim()
        };
    }

    /// <summary>
    /// 返回所有校验错误；空列表表示设置有效。
    /// </summary>
    public static IReadOnlyList<string> Validate(LauncherSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var normalized = Normalize(settings);
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(normalized.GameDirectory))
        {
            errors.Add("游戏目录不能为空。");
        }
        else if (!Path.IsPathFullyQualified(normalized.GameDirectory))
        {
            errors.Add("游戏目录必须是绝对路径。");
        }

        if (normalized.AccountMode == AccountMode.Offline && !LauncherRules.IsValidPlayerName(normalized.PlayerName))
            errors.Add("离线玩家名需为 3–16 位字母、数字或下划线。");

        if (!Enum.IsDefined(normalized.AccountMode))
            errors.Add("账号类型无效。");

        if (normalized.AccountMode == AccountMode.ExternalYggdrasil)
        {
            if (ExternalAccountRules.ValidateAuthServer(normalized.ExternalAuthServer) is { } authServerError)
                errors.Add(authServerError);
            if (ExternalAccountRules.ValidateEmail(normalized.ExternalEmail) is { } externalEmailError)
                errors.Add(externalEmailError);
        }

        if (normalized.MaxMemoryMb is < LauncherRules.MinAllowedMemoryMb or > LauncherRules.MaxAllowedMemoryMb)
        {
            errors.Add(
                $"最大内存必须在 {LauncherRules.MinAllowedMemoryMb} MB 到 {LauncherRules.MaxAllowedMemoryMb} MB 之间。");
        }

        if (normalized.MinMemoryMb is < LauncherRules.MinAllowedMemoryMb or > LauncherRules.MaxAllowedMemoryMb)
        {
            errors.Add(
                $"最小内存必须在 {LauncherRules.MinAllowedMemoryMb} MB 到 {LauncherRules.MaxAllowedMemoryMb} MB 之间。");
        }

        if (normalized.MinMemoryMb > normalized.MaxMemoryMb)
            errors.Add("最小内存不能大于最大内存。");

        if (normalized.JavaExecutablePath is not null)
        {
            if (!Path.IsPathFullyQualified(normalized.JavaExecutablePath))
                errors.Add("Java 路径必须是绝对路径，或留空以自动检测。");
            else if (!File.Exists(normalized.JavaExecutablePath))
                errors.Add($"指定的 Java 可执行文件不存在：{normalized.JavaExecutablePath}");
        }

        if (!Enum.IsDefined(normalized.JavaDownloadSource))
            errors.Add("Java 下载来源无效。");

        var resolutionError = LauncherRules.ValidateResolution(normalized.WindowWidth, normalized.WindowHeight);
        if (resolutionError is not null)
            errors.Add(resolutionError);

        var gcError = LauncherRules.ValidateGcMode(normalized.GcMode);
        if (gcError is not null)
            errors.Add(gcError);

        var jvmArgumentsError = LauncherRules.ValidateAdditionalJvmArguments(normalized.AdditionalJvmArguments);
        if (jvmArgumentsError is not null)
            errors.Add(jvmArgumentsError);

        return errors;
    }

    private static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;

        var trimmed = path.Trim();
        string expanded;

        try
        {
            expanded = Environment.ExpandEnvironmentVariables(trimmed);
        }
        catch (ArgumentException)
        {
            return trimmed;
        }

        if (!Path.IsPathFullyQualified(expanded))
            return expanded;

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(expanded));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return expanded;
        }
    }
}
