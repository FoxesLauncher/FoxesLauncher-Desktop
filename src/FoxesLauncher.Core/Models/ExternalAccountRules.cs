namespace FoxesLauncher.Core.Models;

/// <summary>外置 Yggdrasil 账号的地址、邮箱/用户名与密码约束；设置页、登录服务与启动请求共用。</summary>
public static class ExternalAccountRules
{
    public const int MaxAuthServerLength = 300;
    public const int MaxEmailLength = 254;
    public const int MaxPasswordLength = 512;

    /// <summary>去除首尾空白与末尾斜杠，得到可拼接 /authserver 与可用作 authlib-injector API 根的地址。</summary>
    public static string NormalizeAuthServer(string? value) => (value ?? string.Empty).Trim().TrimEnd('/');

    public static string NormalizeEmail(string? value) => (value ?? string.Empty).Trim();

    /// <summary>返回中文错误；<see langword="null"/> 表示有效。允许 HTTPS，或仅本机回环地址的 HTTP。</summary>
    public static string? ValidateAuthServer(string? value)
    {
        var normalized = NormalizeAuthServer(value);
        if (normalized.Length == 0)
            return "外置认证服务器地址不能为空。";
        if (normalized.Length > MaxAuthServerLength)
            return $"外置认证服务器地址过长（最多 {MaxAuthServerLength} 个字符）。";
        if (normalized.Any(char.IsWhiteSpace) || normalized.Any(char.IsControl))
            return "外置认证服务器地址不能包含空白、换行或控制字符。";

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host))
            return "外置认证服务器地址不是有效的 URL（例如 https://littleskin.cn/api/yggdrasil）。";

        if (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback)
            return "外置认证服务器必须使用 HTTPS；只有本机回环地址（localhost / 127.0.0.1 / ::1）可以使用 HTTP。";
        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            return "外置认证服务器地址必须以 https:// 开头（本机回环地址可使用 http://）。";
        if (!string.IsNullOrEmpty(uri.UserInfo))
            return "外置认证服务器地址不能包含用户名或密码。";
        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            return "外置认证服务器地址不能包含查询参数（?）或锚点（#）。";

        var path = uri.AbsolutePath.TrimEnd('/');
        if (path.EndsWith("/authserver", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith("/sessionserver", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith("/minecraftservices", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith("/authserver/authenticate", StringComparison.OrdinalIgnoreCase))
        {
            return "请填写 Yggdrasil API 根地址（例如 https://example.com/api/yggdrasil），不要包含 /authserver 或 /sessionserver 等接口路径。";
        }

        return null;
    }

    public static string? ValidateEmail(string? value)
    {
        var normalized = NormalizeEmail(value);
        if (normalized.Length == 0)
            return "外置登录的邮箱/用户名不能为空。";
        if (normalized.Length > MaxEmailLength)
            return $"外置登录的邮箱/用户名过长（最多 {MaxEmailLength} 个字符）。";
        if (normalized.Any(char.IsWhiteSpace) || normalized.Any(char.IsControl))
            return "外置登录的邮箱/用户名不能包含空白、换行或控制字符。";
        return null;
    }

    public static string? ValidatePassword(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return "外置登录密码不能为空。";
        if (value.Length > MaxPasswordLength)
            return $"外置登录密码过长（最多 {MaxPasswordLength} 个字符）。";
        if (value.Any(char.IsControl))
            return "外置登录密码不能包含换行或控制字符。";
        return null;
    }

    public static IReadOnlyList<string> ValidateLogin(string? authServer, string? email, string? password)
    {
        var errors = new List<string>();
        if (ValidateAuthServer(authServer) is { } serverError)
            errors.Add(serverError);
        if (ValidateEmail(email) is { } emailError)
            errors.Add(emailError);
        if (ValidatePassword(password) is { } passwordError)
            errors.Add(passwordError);
        return errors;
    }
}
