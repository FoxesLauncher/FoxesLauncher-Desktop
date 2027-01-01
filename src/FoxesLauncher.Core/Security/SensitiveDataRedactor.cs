using System.Text.RegularExpressions;

namespace FoxesLauncher.Core.Security;

/// <summary>
/// 在日志、错误消息与界面展示之前统一移除可能的凭据。覆盖命令行参数、JSON、键值对与 Bearer 令牌。
/// 这是一个纵深防御工具：新增认证方式时仍应避免把敏感数据传入错误文本。
/// </summary>
public static partial class SensitiveDataRedactor
{
    public const string Mask = "***";
    public const int DefaultMaxLength = 1200;

    /// <summary>移除文本中可识别为凭据的内容。</summary>
    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var result = text;

        // 1. JSON 字段："access_token": "..." / "refreshToken": "..." 等。
        result = JsonSecretRegex().Replace(
            result,
            match => "\"" + match.Groups["key"].Value + "\":\"" + Mask + "\"");

        // 2. Authorization 头/键值：Authorization: Bearer <token>、authorization=... 等。
        result = AuthorizationSecretRegex().Replace(
            result,
            match =>
            {
                var prefix = match.Groups["prefix"].Value;
                var scheme = match.Groups["scheme"].Value;
                return string.IsNullOrEmpty(scheme) ? prefix + Mask : prefix + scheme + " " + Mask;
            });

        // 3. 命令行参数：--accessToken xxx / --accessToken=xxx / --username xxx 等。
        result = FlagSecretRegex().Replace(
            result,
            match => match.Groups["prefix"].Value + Mask);

        // 4. 裸 Bearer 令牌：Bearer <token>。
        result = BearerRegex().Replace(result, $"Bearer {Mask}");

        // 5. 一般键值对：access_token=xxx / refresh_token: xxx 等。
        result = AssignmentSecretRegex().Replace(
            result,
            match => match.Groups["prefix"].Value + Mask);

        return result;
    }

    /// <summary>脱敏、去除首尾空白，并在超过长度上限时截断（附省略号）。</summary>
    public static string RedactAndTruncate(string? text, int maxLength = DefaultMaxLength)
    {
        if (maxLength < 8)
            maxLength = 8;

        var redacted = Redact(text).Trim();
        if (redacted.Length <= maxLength)
            return redacted;

        return string.Concat(redacted.AsSpan(0, maxLength - 1), "…");
    }

    [GeneratedRegex("\"(?<key>access_token|refresh_token|accessToken|refreshToken|clientSecret|password|authorization)\"\\s*:\\s*\"[^\"]*\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JsonSecretRegex();

    [GeneratedRegex(@"(?<prefix>\bauthorization\b\s*[=:]\s*)(?:(?<scheme>Bearer|Basic|Digest|Token)\s+)?(?<value>[^\s,;""'&；，。、)]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AuthorizationSecretRegex();

    [GeneratedRegex(@"\bBearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerRegex();

    [GeneratedRegex(@"(?<prefix>--(?:accessToken|access_token|refreshToken|refresh_token|clientSecret|password|username)(?:\s+|=))(?<value>\S+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FlagSecretRegex();

    [GeneratedRegex(@"(?<prefix>\b(?:access_token|refresh_token|accessToken|refreshToken|clientSecret|password)\b\s*[=:]\s*)(?<value>[^\s,;""'&；，。、)]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AssignmentSecretRegex();
}