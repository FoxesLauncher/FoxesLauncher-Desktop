using ProjBobcat.Class.Model;

namespace FoxesLauncher.Backend.Tests;

public sealed class LaunchLogSanitizerTests
{
    [Fact]
    public void FormatProgress_NormalStep_KeepsTextAndElapsed()
    {
        var result = LaunchLogSanitizer.FormatProgress("解析启动参数", TimeSpan.FromMilliseconds(28));

        Assert.Equal("解析启动参数（28 ms）", result);
    }

    [Fact]
    public void FormatProgress_EmptyItem_IsIgnored()
    {
        Assert.Null(LaunchLogSanitizer.FormatProgress("   ", TimeSpan.Zero));
    }

    [Theory]
    [InlineData("--username Foxes --accessToken secret-token --gameDir C:\\game")]
    [InlineData("Command line:\n-Xms512m --accessToken secret-token")]
    [InlineData("auth_access_token=secret-token")]
    public void FormatProgress_ArgumentLists_AreReplacedEntirely(string item)
    {
        var result = LaunchLogSanitizer.FormatProgress(item, TimeSpan.Zero);

        Assert.Equal("启动参数已生成（敏感内容已隐藏）。", result);
        Assert.DoesNotContain("secret-token", result, StringComparison.Ordinal);
        Assert.DoesNotContain("Foxes", result, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatProgress_OtherLogLineWithSecret_IsStillRedacted()
    {
        var result = LaunchLogSanitizer.FormatProgress("notification: access_token=secret-value", TimeSpan.Zero);

        Assert.DoesNotContain("secret-value", result, StringComparison.Ordinal);
        Assert.Contains("access_token=***", result, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatError_RedactsSecretsInAllFields()
    {
        var result = LaunchLogSanitizer.FormatError(
            LaunchErrorType.OperationFailed,
            "启动异常 access_token=error-secret",
            "refresh_token: message-secret",
            "Authorization: Bearer cause-secret",
            new InvalidOperationException("--accessToken exception-secret"));

        Assert.StartsWith("游戏启动失败：", result, StringComparison.Ordinal);
        Assert.DoesNotContain("error-secret", result, StringComparison.Ordinal);
        Assert.DoesNotContain("message-secret", result, StringComparison.Ordinal);
        Assert.DoesNotContain("cause-secret", result, StringComparison.Ordinal);
        Assert.DoesNotContain("exception-secret", result, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatError_WithNoDetails_UsesErrorTypePrefix()
    {
        Assert.Equal("离线认证失败。", LaunchLogSanitizer.FormatError(LaunchErrorType.AuthFailed, null, null, null, null));
        Assert.Equal("未找到可用的 Java 运行时。", LaunchLogSanitizer.FormatError(LaunchErrorType.NoJava, null, null, null, null));
    }

    [Fact]
    public void FormatExceptionMessage_RedactsAndTruncates()
    {
        var result = LaunchLogSanitizer.FormatExceptionMessage(
            new InvalidOperationException("request failed, Authorization: Bearer abc.def.ghi " + new string('x', 1000)));

        Assert.DoesNotContain("abc.def.ghi", result, StringComparison.Ordinal);
        Assert.True(result.Length <= 400);
    }

    [Fact]
    public void FormatExitMessage_RedactsSecretsInException()
    {
        var result = LaunchLogSanitizer.FormatExitMessage(
            new InvalidOperationException("password=exit-secret"),
            exitCode: 1);

        Assert.DoesNotContain("exit-secret", result, StringComparison.Ordinal);
        Assert.Contains("退出码 1", result, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatGameLogLine_RedactsAndLimitsLength()
    {
        var result = LaunchLogSanitizer.FormatGameLogLine("token access_token=log-secret " + new string('y', 5000));

        Assert.DoesNotContain("log-secret", result, StringComparison.Ordinal);
        Assert.True(result.Length <= 4000);
    }
}
