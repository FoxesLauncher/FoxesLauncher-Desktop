using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Settings;

/// <summary>按版本启动选项的规范化与校验；取值范围与全局启动选项一致。</summary>
public static class VersionLaunchOptionsValidator
{
    public static VersionLaunchOptions Normalize(VersionLaunchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return options with
        {
            AdditionalJvmArguments = (options.AdditionalJvmArguments ?? string.Empty).Trim()
        };
    }

    /// <summary>返回所有校验错误；空列表表示有效。</summary>
    public static IReadOnlyList<string> Validate(VersionLaunchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var normalized = Normalize(options);
        var errors = new List<string>();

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
}
