using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Tests.Models;

public sealed class ExternalAccountRulesTests
{
    [Theory]
    [InlineData("https://example.com/api/yggdrasil/", "https://example.com/api/yggdrasil")]
    [InlineData("  https://example.com/  ", "https://example.com")]
    [InlineData("http://127.0.0.1:18766///", "http://127.0.0.1:18766")]
    [InlineData("", "")]
    public void NormalizeAuthServer_TrimsWhitespaceAndTrailingSlashes(string input, string expected)
    {
        Assert.Equal(expected, ExternalAccountRules.NormalizeAuthServer(input));
    }

    [Theory]
    [InlineData("https://littleskin.cn/api/yggdrasil")]
    [InlineData("https://example.com/")]
    [InlineData("http://localhost:18766")]
    [InlineData("http://127.0.0.1:18766/api/yggdrasil")]
    [InlineData("http://[::1]:18766")]
    public void ValidateAuthServer_AllowsHttpsAndLoopbackHttp(string authServer)
    {
        Assert.Null(ExternalAccountRules.ValidateAuthServer(authServer));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-url")]
    [InlineData("ftp://example.com/api")]
    [InlineData("http://example.com/api")]
    [InlineData("https://user:secret@example.com/api")]
    [InlineData("https://example.com/api?x=1")]
    [InlineData("https://example.com/api#frag")]
    [InlineData("https://example.com/api/yggdrasil/authserver")]
    [InlineData("https://example.com/api/sessionserver")]
    [InlineData("https://example.com/api/minecraftservices")]
    [InlineData("https://example.com/has space")]
    public void ValidateAuthServer_RejectsUnsafeOrIncompleteAddresses(string authServer)
    {
        Assert.NotNull(ExternalAccountRules.ValidateAuthServer(authServer));
    }

    [Fact]
    public void ValidateAuthServer_TooLong_IsRejected()
    {
        var server = "https://example.com/" + new string('a', ExternalAccountRules.MaxAuthServerLength);

        var error = ExternalAccountRules.ValidateAuthServer(server);

        Assert.NotNull(error);
        Assert.Contains("过长", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("player@example.com")]
    [InlineData("Foxes_Player")]
    [InlineData("  player@example.com  ")]
    public void ValidateEmail_AllowsEmailOrUsername(string email)
    {
        Assert.Null(ExternalAccountRules.ValidateEmail(email));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad name")]
    [InlineData("line\nbreak")]
    public void ValidateEmail_RejectsEmptyOrWhitespace(string email)
    {
        Assert.NotNull(ExternalAccountRules.ValidateEmail(email));
    }

    [Fact]
    public void ValidateEmail_TooLong_IsRejected()
    {
        Assert.NotNull(ExternalAccountRules.ValidateEmail(new string('a', ExternalAccountRules.MaxEmailLength + 1)));
    }

    [Theory]
    [InlineData("secret")]
    [InlineData("pass word with spaces")]
    [InlineData("密码")]
    public void ValidatePassword_AllowsNonEmpty(string password)
    {
        Assert.Null(ExternalAccountRules.ValidatePassword(password));
    }

    [Theory]
    [InlineData("")]
    [InlineData("line\nbreak")]
    [InlineData("tab\tbreak")]
    public void ValidatePassword_RejectsEmptyOrControlCharacters(string password)
    {
        Assert.NotNull(ExternalAccountRules.ValidatePassword(password));
    }

    [Fact]
    public void ValidatePassword_TooLong_IsRejected()
    {
        Assert.NotNull(ExternalAccountRules.ValidatePassword(new string('a', ExternalAccountRules.MaxPasswordLength + 1)));
    }

    [Fact]
    public void ValidateLogin_AggregatesErrors()
    {
        var errors = ExternalAccountRules.ValidateLogin("", "", "");

        Assert.Equal(3, errors.Count);
        Assert.Contains(errors, error => error.Contains("认证服务器", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("邮箱/用户名", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("密码", StringComparison.Ordinal));
    }
}
