using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;
using ProjBobcat.Class.Model;

namespace FoxesLauncher.Backend.Tests;

public sealed class ExternalAuthLaunchArgumentsTests
{
    [Fact]
    public void Build_QuotesAgentPathAndIncludesNoLogFile()
    {
        var agentPath = Path.Combine(Path.GetTempPath(), "foxes agent", "authlib-injector-1.2.8.jar");

        var arguments = ExternalAuthLaunchArguments.Build(agentPath, "https://example.com/api/yggdrasil/");

        Assert.Equal(2, arguments.Count);
        Assert.Equal("-Dauthlibinjector.noLogFile", arguments[0]);
        Assert.Equal($"-javaagent:\"{agentPath}\"=https://example.com/api/yggdrasil", arguments[1]);
    }

    [Fact]
    public void Build_RejectsRelativePath()
    {
        Assert.Throws<ArgumentException>(() => ExternalAuthLaunchArguments.Build("authlib-injector.jar", "https://example.com/api/yggdrasil"));
    }

    [Theory]
    [InlineData("quote\"in-path")]
    [InlineData("equals=in-path")]
    public void Build_RejectsUnsafePathCharacters(string suffix)
    {
        var agentPath = Path.Combine(Path.GetTempPath(), suffix, "authlib-injector.jar");

        Assert.Throws<ArgumentException>(() => ExternalAuthLaunchArguments.Build(agentPath, "https://example.com/api/yggdrasil"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://example.com/api/yggdrasil")]
    [InlineData("https://example.com/api/yggdrasil/authserver")]
    public void Build_RejectsInvalidAuthServer(string authServer)
    {
        var agentPath = Path.Combine(Path.GetTempPath(), "authlib-injector.jar");

        Assert.Throws<ArgumentException>(() => ExternalAuthLaunchArguments.Build(agentPath, authServer));
    }
}

public sealed class ExternalAccountLaunchTests
{
    [Fact]
    public async Task LaunchAsync_ExternalAccountWithoutLogin_FailsBeforeVersionLookup()
    {
        using var temp = new TempDirectory();
        var handler = new StubHttpMessageHandler();
        var factory = new StubHttpClientFactory(handler);
        var external = new ExternalAccountService(
            factory,
            new TestAppPaths(temp.Path),
            NullLogger<ExternalAccountService>.Instance);
        using var launcher = new ProjBobcatGameLauncher(
            new FakeJavaRuntimeProvider(),
            factory,
            external,
            NullLogger<ProjBobcatGameLauncher>.Instance);
        var request = new LaunchRequest
        {
            GameDirectory = temp.Path,
            VersionId = "1.21.8",
            PlayerName = "Foxes",
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "https://example.com/api/yggdrasil",
            ExternalEmail = "player@example.com"
        };

        var result = await launcher.LaunchAsync(request);

        Assert.False(result.Succeeded);
        Assert.Contains("外置账号尚未登录", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "versions")));
    }

    [Fact]
    public void FormatError_ForExternalAuthFailure_UsesExternalAccountPrefix()
    {
        var message = LaunchLogSanitizer.FormatError(
            LaunchErrorType.AuthFailed,
            "验证失败",
            "无法验证凭据的有效性",
            "可能是因为用户名或密码错误",
            null,
            externalAccount: true);

        Assert.StartsWith("外置账号认证失败：", message, StringComparison.Ordinal);
        Assert.DoesNotContain("离线", message, StringComparison.Ordinal);
    }
}
