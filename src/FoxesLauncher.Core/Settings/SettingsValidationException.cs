namespace FoxesLauncher.Core.Settings;

/// <summary>
/// 设置校验失败时抛出，包含所有面向用户的校验错误。
/// </summary>
public sealed class SettingsValidationException : Exception
{
    public SettingsValidationException(IReadOnlyList<string> errors)
        : base("设置校验失败：" + string.Join("；", errors))
    {
        Errors = errors;
    }

    public IReadOnlyList<string> Errors { get; }
}
