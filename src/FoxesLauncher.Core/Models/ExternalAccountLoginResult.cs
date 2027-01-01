namespace FoxesLauncher.Core.Models;

/// <summary>外置登录（Yggdrasil）与 authlib-injector 准备结果。</summary>
public sealed record ExternalAccountLoginResult
{
    public bool Succeeded { get; init; }

    /// <summary>失败时的中文原因（可安全展示，不含密码或访问令牌）。</summary>
    public string? ErrorMessage { get; init; }

    public string PlayerName { get; init; } = string.Empty;

    public string Uuid { get; init; } = string.Empty;

    public string AuthlibInjectorVersion { get; init; } = string.Empty;

    public static ExternalAccountLoginResult Success(string playerName, string uuid, string authlibInjectorVersion) => new()
    {
        Succeeded = true,
        PlayerName = playerName,
        Uuid = uuid,
        AuthlibInjectorVersion = authlibInjectorVersion
    };

    public static ExternalAccountLoginResult Failure(string errorMessage) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage
    };
}
