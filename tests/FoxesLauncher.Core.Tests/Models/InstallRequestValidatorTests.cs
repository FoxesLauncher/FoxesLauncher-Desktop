using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Tests.Models;

public sealed class InstallRequestValidatorTests
{
    [Theory]
    [InlineData("1.21.8")]
    [InlineData("26w01a")]
    [InlineData("1.14.3 - Combat Test")]
    [InlineData("1.20.1-forge-47.2.0")]
    [InlineData("1.20.1_fabric")]
    public void IsSafeVersionId_AllowsCommonManifestIds(string versionId) =>
        Assert.True(InstallRequestValidator.IsSafeVersionId(versionId));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../outside")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("a:b")]
    [InlineData("a*b")]
    [InlineData(" leading")]
    [InlineData("trailing ")]
    [InlineData("tab\tinside")]
    public void IsSafeVersionId_RejectsUnsafeIds(string? versionId) =>
        Assert.False(InstallRequestValidator.IsSafeVersionId(versionId));

    [Fact]
    public void ValidateInstall_WithAbsoluteDirectoryAndSafeId_HasNoErrors()
    {
        var request = new InstallVersionRequest
        {
            GameDirectory = Path.Combine(Path.GetTempPath(), ".minecraft"),
            VersionId = "1.21.8",
            DownloadSource = DownloadSource.Bmclapi
        };

        Assert.Empty(InstallRequestValidator.Validate(request));
    }

    [Fact]
    public void ValidateInstall_WithRelativeDirectory_ReturnsError()
    {
        var request = new InstallVersionRequest
        {
            GameDirectory = "relative/game",
            VersionId = "1.21.8"
        };

        var errors = InstallRequestValidator.Validate(request);

        Assert.Contains(errors, error => error.Contains("绝对路径", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateComplete_WithUnsafeId_ReturnsError()
    {
        var request = new CompleteResourcesRequest
        {
            GameDirectory = Path.Combine(Path.GetTempPath(), ".minecraft"),
            VersionId = "../outside"
        };

        var errors = InstallRequestValidator.Validate(request);

        Assert.Contains(errors, error => error.Contains("版本 ID", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateLoader_WithFabricRequest_HasNoErrorsAndResolvesDefaultVersionId()
    {
        var request = new LoaderInstallRequest
        {
            GameDirectory = Path.Combine(Path.GetTempPath(), ".minecraft"),
            MinecraftVersion = "1.21.8",
            Loader = GameLoaderKind.Fabric,
            LoaderVersion = "0.20.1"
        };

        Assert.Empty(InstallRequestValidator.Validate(request));
        Assert.Equal("1.21.8-fabric-0.20.1", request.ResolveVersionId());
    }

    [Fact]
    public void ResolveVersionId_WithCustomId_UsesTrimmedCustomId()
    {
        var request = new LoaderInstallRequest
        {
            MinecraftVersion = "1.21.8",
            LoaderVersion = "0.20.1",
            VersionId = "  MyFabric  "
        };

        Assert.Equal("MyFabric", request.ResolveVersionId());
    }

    [Fact]
    public void ValidateLoader_WithQuiltRequest_HasNoErrorsAndResolvesDefaultVersionId()
    {
        var request = new LoaderInstallRequest
        {
            GameDirectory = Path.Combine(Path.GetTempPath(), ".minecraft"),
            MinecraftVersion = "1.21.8",
            Loader = GameLoaderKind.Quilt,
            LoaderVersion = "0.30.2"
        };

        Assert.Empty(InstallRequestValidator.Validate(request));
        Assert.Equal("1.21.8-quilt-0.30.2", request.ResolveVersionId());
        Assert.Equal("1.21.8-quilt-0.30.2", request.DefaultVersionId);
    }

    [Fact]
    public void ValidateLoader_WithUnsupportedLoader_ReturnsError()
    {
        var request = new LoaderInstallRequest
        {
            GameDirectory = Path.Combine(Path.GetTempPath(), ".minecraft"),
            MinecraftVersion = "1.21.8",
            Loader = GameLoaderKind.OptiFine,
            LoaderVersion = "1.8"
        };

        var errors = InstallRequestValidator.Validate(request);

        Assert.Contains(errors, error => error.Contains("NeoForge", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateLoader_WithNeoForgeRequest_HasNoErrorsAndUsesFixedInstallerVersionName()
    {
        var request = new LoaderInstallRequest
        {
            GameDirectory = Path.Combine(Path.GetTempPath(), ".minecraft"),
            MinecraftVersion = "1.21.8",
            Loader = GameLoaderKind.NeoForge,
            LoaderVersion = "21.8.57"
        };

        Assert.Empty(InstallRequestValidator.Validate(request));
        Assert.Equal("neoforge-21.8.57", request.DefaultVersionId);
        Assert.Equal("neoforge-21.8.57", request.ResolveVersionId());
    }

    [Fact]
    public void ValidateLoader_WithNeoForgeCustomVersionId_ReturnsError()
    {
        var request = new LoaderInstallRequest
        {
            GameDirectory = Path.Combine(Path.GetTempPath(), ".minecraft"),
            MinecraftVersion = "1.21.8",
            Loader = GameLoaderKind.NeoForge,
            LoaderVersion = "21.8.57",
            VersionId = "MyNeoForge"
        };

        var errors = InstallRequestValidator.Validate(request);

        Assert.Contains(errors, error => error.Contains("固定的版本名", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("NeoForge", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateLoader_WithForgeRequest_HasNoErrorsAndResolvesDefaultVersionId()
    {
        var request = new LoaderInstallRequest
        {
            GameDirectory = Path.Combine(Path.GetTempPath(), ".minecraft"),
            MinecraftVersion = "1.21.8",
            Loader = GameLoaderKind.Forge,
            LoaderVersion = "58.1.26"
        };

        Assert.Empty(InstallRequestValidator.Validate(request));
        Assert.Equal("1.21.8-forge-58.1.26", request.ResolveVersionId());
        Assert.Equal("1.21.8-forge-58.1.26", request.DefaultVersionId);
    }

    [Fact]
    public void ValidateLoader_WithForgeCustomVersionId_ReturnsError()
    {
        var request = new LoaderInstallRequest
        {
            GameDirectory = Path.Combine(Path.GetTempPath(), ".minecraft"),
            MinecraftVersion = "1.21.8",
            Loader = GameLoaderKind.Forge,
            LoaderVersion = "58.1.26",
            VersionId = "MyForge"
        };

        var errors = InstallRequestValidator.Validate(request);

        Assert.Contains(errors, error => error.Contains("固定的版本名", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("../outside")]
    [InlineData("a/b")]
    [InlineData("0.20.1:bad")]
    public void ValidateLoader_WithUnsafeLoaderVersion_ReturnsError(string loaderVersion)
    {
        var request = new LoaderInstallRequest
        {
            GameDirectory = Path.Combine(Path.GetTempPath(), ".minecraft"),
            MinecraftVersion = "1.21.8",
            Loader = GameLoaderKind.Fabric,
            LoaderVersion = loaderVersion
        };

        Assert.NotEmpty(InstallRequestValidator.Validate(request));
    }

    [Fact]
    public void ValidateLoader_WithRelativeGameDirectory_ReturnsError()
    {
        var request = new LoaderInstallRequest
        {
            GameDirectory = "relative/game",
            MinecraftVersion = "1.21.8",
            LoaderVersion = "0.20.1"
        };

        var errors = InstallRequestValidator.Validate(request);

        Assert.Contains(errors, error => error.Contains("绝对路径", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateComplete_WithUndefinedSource_ReturnsError()
    {
        var request = new CompleteResourcesRequest
        {
            GameDirectory = Path.Combine(Path.GetTempPath(), ".minecraft"),
            VersionId = "1.21.8",
            DownloadSource = (DownloadSource)99
        };

        var errors = InstallRequestValidator.Validate(request);

        Assert.Contains(errors, error => error.Contains("下载源", StringComparison.Ordinal));
    }
}
