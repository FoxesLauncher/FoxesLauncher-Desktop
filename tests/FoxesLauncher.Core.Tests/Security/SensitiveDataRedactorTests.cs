using FoxesLauncher.Core.Security;

namespace FoxesLauncher.Core.Tests.Security;

public sealed class SensitiveDataRedactorTests
{
    [Fact]
    public void Redact_Flags_MasksAccessTokenAndUsername()
    {
        const string input = "args: --accessToken abc123 --username Foxes --gameDir C:\\game";

        var result = SensitiveDataRedactor.Redact(input);

        Assert.DoesNotContain("abc123", result, StringComparison.Ordinal);
        Assert.DoesNotContain("Foxes", result, StringComparison.Ordinal);
        Assert.Contains("--accessToken ***", result, StringComparison.Ordinal);
        Assert.Contains("--username ***", result, StringComparison.Ordinal);
        Assert.Contains("--gameDir C:\\game", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Redact_FlagsWithEquals_MasksValue()
    {
        var result = SensitiveDataRedactor.Redact("--accessToken=secret-token --refresh_token=abc");

        Assert.DoesNotContain("secret-token", result, StringComparison.Ordinal);
        Assert.DoesNotContain("abc", result, StringComparison.Ordinal);
        Assert.Contains("--accessToken=***", result, StringComparison.Ordinal);
        Assert.Contains("--refresh_token=***", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Redact_Json_MasksSecretFieldsButKeepsOthers()
    {
        const string input = "{\"access_token\":\"secret-a\", \"refreshToken\": \"secret-b\", \"player\":\"Foxes\"}";

        var result = SensitiveDataRedactor.Redact(input);

        Assert.DoesNotContain("secret-a", result, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-b", result, StringComparison.Ordinal);
        Assert.Contains("\"access_token\":\"***\"", result, StringComparison.Ordinal);
        Assert.Contains("\"refreshToken\":\"***\"", result, StringComparison.Ordinal);
        Assert.Contains("\"player\":\"Foxes\"", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("access_token=secret", "secret")]
    [InlineData("refresh_token: secret", "secret")]
    [InlineData("password=secret", "secret")]
    [InlineData("clientSecret: secret", "secret")]
    [InlineData("authorization=secret", "secret")]
    public void Redact_Assignments_MaskValues(string input, string secret)
    {
        var result = SensitiveDataRedactor.Redact(input);

        Assert.DoesNotContain(secret, result, StringComparison.Ordinal);
        Assert.Contains("***", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Redact_BearerToken_IsMasked()
    {
        var result = SensitiveDataRedactor.Redact("Authorization: Bearer eyJhbGciOiJIUzI1NiJ9.payload.signature");

        Assert.DoesNotContain("eyJhbGciOiJIUzI1NiJ9", result, StringComparison.Ordinal);
        Assert.Contains("Bearer ***", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Redact_NormalErrorMessage_IsUnchanged()
    {
        const string input = "未找到版本“1.20.1”。请确认游戏目录正确，并在「游戏版本」页刷新。";

        Assert.Equal(input, SensitiveDataRedactor.Redact(input));
    }

    [Fact]
    public void Redact_NullOrEmpty_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, SensitiveDataRedactor.Redact(null));
        Assert.Equal(string.Empty, SensitiveDataRedactor.Redact(string.Empty));
    }

    [Fact]
    public void RedactAndTruncate_LongSecretText_IsMaskedAndBounded()
    {
        var input = "prefix access_token=super-secret-value " + new string('x', 300);

        var result = SensitiveDataRedactor.RedactAndTruncate(input, maxLength: 40);

        Assert.True(result.Length <= 40);
        Assert.EndsWith("…", result, StringComparison.Ordinal);
        Assert.DoesNotContain("super-secret-value", result, StringComparison.Ordinal);
    }

    [Fact]
    public void RedactAndTruncate_TrimsButDoesNotTruncateShortText()
    {
        Assert.Equal("hello", SensitiveDataRedactor.RedactAndTruncate("  hello  ", maxLength: 40));
    }
}
