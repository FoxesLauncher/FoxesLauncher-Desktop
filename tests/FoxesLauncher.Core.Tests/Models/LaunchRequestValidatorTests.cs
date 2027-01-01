using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Tests.Models;

public sealed class LaunchRequestValidatorTests
{
    [Fact]
    public void Validate_ValidRequest_HasNoErrors()
    {
        var request = CreateRequest();

        Assert.Empty(LaunchRequestValidator.Validate(request));
    }

    [Fact]
    public void Validate_MissingVersion_IsRejected()
    {
        var errors = LaunchRequestValidator.Validate(CreateRequest() with { VersionId = "" });

        Assert.Contains(errors, error => error.Contains("未选择要启动的游戏版本", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("1.20.1/../other")]
    [InlineData("1.20.1/child")]
    [InlineData("1.20.1\\child")]
    public void Validate_VersionIdWithPathCharacters_IsRejected(string versionId)
    {
        var errors = LaunchRequestValidator.Validate(CreateRequest() with { VersionId = versionId });

        Assert.Contains(errors, error => error.Contains("版本 ID 包含无效字符", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RelativeGameDirectory_IsRejected()
    {
        var errors = LaunchRequestValidator.Validate(CreateRequest() with { GameDirectory = "relative/game" });

        Assert.Contains(errors, error => error.Contains("游戏目录必须是绝对路径", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_InvalidPlayerName_IsRejected()
    {
        var errors = LaunchRequestValidator.Validate(CreateRequest() with { PlayerName = "bad name" });

        Assert.Contains(errors, error => error.Contains("离线玩家名", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(511, 4096)]
    [InlineData(512, 65537)]
    [InlineData(4096, 2048)]
    public void Validate_InvalidMemory_IsRejected(int minMemoryMb, int maxMemoryMb)
    {
        var errors = LaunchRequestValidator.Validate(CreateRequest() with
        {
            MinMemoryMb = minMemoryMb,
            MaxMemoryMb = maxMemoryMb
        });

        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Validate_LaunchOptionDefaults_AreSafe()
    {
        var request = CreateRequest();

        Assert.Empty(LaunchRequestValidator.Validate(request));
        Assert.Equal(GameGcMode.G1, request.GcMode);
        Assert.Equal(0, request.WindowWidth);
        Assert.Equal(0, request.WindowHeight);
        Assert.Equal(string.Empty, request.AdditionalJvmArguments);
    }

    [Theory]
    [InlineData(960, 0)]
    [InlineData(0, 540)]
    [InlineData(639, 360)]
    [InlineData(7681, 540)]
    [InlineData(960, 359)]
    [InlineData(960, 4321)]
    public void Validate_InvalidWindowResolution_IsRejected(int width, int height)
    {
        var errors = LaunchRequestValidator.Validate(CreateRequest() with
        {
            WindowWidth = width,
            WindowHeight = height
        });

        Assert.Contains(errors, error => error.Contains("窗口", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_UndefinedGcMode_IsRejected()
    {
        var errors = LaunchRequestValidator.Validate(CreateRequest() with { GcMode = (GameGcMode)999 });

        Assert.Contains(errors, error => error.Contains("GC 选项无效", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("-Xmx2G")]
    [InlineData("-Xms512m")]
    [InlineData("-cp foo.jar")]
    [InlineData("foo")]
    [InlineData("-Dname=\"a b\"")]
    [InlineData("line1\nline2")]
    public void Validate_InvalidAdditionalJvmArguments_IsRejected(string arguments)
    {
        var errors = LaunchRequestValidator.Validate(CreateRequest() with { AdditionalJvmArguments = arguments });

        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Validate_ValidLaunchOptions_AreAccepted()
    {
        var errors = LaunchRequestValidator.Validate(CreateRequest() with
        {
            WindowWidth = 960,
            WindowHeight = 540,
            GcMode = GameGcMode.Zgc,
            AdditionalJvmArguments = "-Dfile.encoding=UTF-8 -Xss4M"
        });

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_ExternalAccountRequest_DoesNotRequireOfflinePlayerName()
    {
        var request = CreateRequest() with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            PlayerName = "bad name",
            ExternalAuthServer = "https://example.com/api/yggdrasil",
            ExternalEmail = "player@example.com"
        };

        Assert.Empty(LaunchRequestValidator.Validate(request));
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://example.com/api/yggdrasil")]
    [InlineData("https://example.com/api/yggdrasil/authserver")]
    public void Validate_ExternalAccountRequest_WithInvalidServer_IsRejected(string authServer)
    {
        var request = CreateRequest() with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = authServer,
            ExternalEmail = "player@example.com"
        };

        Assert.NotEmpty(LaunchRequestValidator.Validate(request));
    }

    [Fact]
    public void Validate_ExternalAccountRequest_WithInvalidEmail_IsRejected()
    {
        var request = CreateRequest() with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "https://example.com/api/yggdrasil",
            ExternalEmail = "bad name"
        };

        var errors = LaunchRequestValidator.Validate(request);

        Assert.Contains(errors, error => error.Contains("邮箱/用户名", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_UnknownAccountMode_IsRejected()
    {
        var errors = LaunchRequestValidator.Validate(CreateRequest() with { AccountMode = (AccountMode)99 });

        Assert.Contains(errors, error => error.Contains("账号类型无效", StringComparison.Ordinal));
    }

    private static LaunchRequest CreateRequest() => new()
    {
        GameDirectory = Path.Combine(Path.GetTempPath(), "foxes-game"),
        VersionId = "1.20.1",
        JavaExecutablePath = null,
        PlayerName = "Foxes",
        MinMemoryMb = 512,
        MaxMemoryMb = 4096
    };
}
