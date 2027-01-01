using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Tests.Models;

public sealed class LauncherRulesTests
{
    [Theory]
    [InlineData(8, true)]
    [InlineData(17, true)]
    [InlineData(21, true)]
    [InlineData(25, true)]
    [InlineData(11, false)]
    [InlineData(0, false)]
    public void IsSupportedJavaDownloadMajor_AllowsOnlyKnownMajors(int major, bool expected)
    {
        Assert.Equal(expected, LauncherRules.IsSupportedJavaDownloadMajor(major));
    }

    [Fact]
    public void JavaInstallResult_FactoriesPreserveFields()
    {
        var success = JavaInstallResult.Success("/tmp/java", 21, "Eclipse Adoptium 21 (x64)", 1024, 3);
        Assert.True(success.Succeeded);
        Assert.Equal("/tmp/java", success.ExecutablePath);
        Assert.Equal(21, success.MajorVersion);
        Assert.Equal("Eclipse Adoptium 21 (x64)", success.DisplayName);
        Assert.Equal(1024, success.DownloadedBytes);
        Assert.Equal(3, success.FileCount);
        Assert.Null(success.ErrorMessage);

        var failure = JavaInstallResult.Failure("boom");
        Assert.False(failure.Succeeded);
        Assert.Equal("boom", failure.ErrorMessage);
        Assert.Null(failure.ExecutablePath);
    }
}
