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
