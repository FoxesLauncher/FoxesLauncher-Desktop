namespace FoxesLauncher.Core.Models;

/// <summary>
/// 在进入启动后端之前校验启动请求，避免把明显无效的数据交给 ProjBobcat。
/// </summary>
public static class LaunchRequestValidator
{
    public static IReadOnlyList<string> Validate(LaunchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(request.VersionId))
            errors.Add("未选择要启动的游戏版本。");
        else if (request.VersionId is "." or ".." || request.VersionId.Contains('/') || request.VersionId.Contains('\\'))
            errors.Add("版本 ID 包含无效字符。");

        if (string.IsNullOrWhiteSpace(request.GameDirectory) ||
            !Path.IsPathFullyQualified(request.GameDirectory))
            errors.Add("游戏目录必须是绝对路径。");

        if (!LauncherRules.IsValidPlayerName(request.PlayerName))
            errors.Add("离线玩家名需为 3–16 位字母、数字或下划线。");

        if (request.MaxMemoryMb is < LauncherRules.MinAllowedMemoryMb or > LauncherRules.MaxAllowedMemoryMb)
            errors.Add($"最大内存必须在 {LauncherRules.MinAllowedMemoryMb} MB 到 {LauncherRules.MaxAllowedMemoryMb} MB 之间。");

        if (request.MinMemoryMb is < LauncherRules.MinAllowedMemoryMb or > LauncherRules.MaxAllowedMemoryMb)
            errors.Add($"最小内存必须在 {LauncherRules.MinAllowedMemoryMb} MB 到 {LauncherRules.MaxAllowedMemoryMb} MB 之间。");

        if (request.MinMemoryMb > request.MaxMemoryMb)
            errors.Add("最小内存不能大于最大内存。");

        var resolutionError = LauncherRules.ValidateResolution(request.WindowWidth, request.WindowHeight);
        if (resolutionError is not null)
            errors.Add(resolutionError);

        var gcError = LauncherRules.ValidateGcMode(request.GcMode);
        if (gcError is not null)
            errors.Add(gcError);

        var jvmArgumentsError = LauncherRules.ValidateAdditionalJvmArguments(request.AdditionalJvmArguments);
        if (jvmArgumentsError is not null)
            errors.Add(jvmArgumentsError);

        return errors;
    }
}
