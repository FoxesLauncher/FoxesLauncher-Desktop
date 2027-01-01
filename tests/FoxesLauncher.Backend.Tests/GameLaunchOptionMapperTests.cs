using FoxesLauncher.Core.Models;
using ProjBobcat.Class.Model;

namespace FoxesLauncher.Backend.Tests;

public sealed class GameLaunchOptionMapperTests
{
    [Theory]
    [InlineData(GameGcMode.G1, GcType.G1Gc)]
    [InlineData(GameGcMode.Zgc, GcType.ZGc)]
    [InlineData(GameGcMode.Parallel, GcType.ParallelGc)]
    [InlineData(GameGcMode.Serial, GcType.SerialGc)]
    [InlineData(GameGcMode.JvmDefault, GcType.Disable)]
    public void MapGc_MapsEveryMode(GameGcMode mode, GcType expected)
    {
        Assert.Equal(expected, GameLaunchOptionMapper.MapGc(mode));
    }

    [Fact]
    public void MapGc_UndefinedMode_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameLaunchOptionMapper.MapGc((GameGcMode)123));
    }

    [Fact]
    public void Map_DefaultRequest_MapsMemoryGcAndNoExtraArguments()
    {
        var options = GameLaunchOptionMapper.Map(CreateRequest());

        Assert.Equal(1024u, options.MinMemoryMb);
        Assert.Equal(4096u, options.MaxMemoryMb);
        Assert.Equal(GcType.G1Gc, options.GcType);
        Assert.Null(options.Resolution);
        Assert.Empty(options.AdditionalJvmArguments);
        Assert.Null(options.AdvanceArguments);
    }

    [Fact]
    public void Map_WithCustomResolution_MapsWindowSizeWithoutFullScreen()
    {
        var options = GameLaunchOptionMapper.Map(CreateRequest() with { WindowWidth = 960, WindowHeight = 540 });

        Assert.NotNull(options.Resolution);
        Assert.Equal(960u, options.Resolution!.Width);
        Assert.Equal(540u, options.Resolution.Height);
        Assert.False(options.Resolution.FullScreen);
        Assert.Null(options.AdvanceArguments);
    }

    [Fact]
    public void Map_WithFullscreen_OmitsResolutionAndAppendsFullscreenArgument()
    {
        var options = GameLaunchOptionMapper.Map(CreateRequest() with
        {
            WindowWidth = 960,
            WindowHeight = 540,
            LaunchFullscreen = true
        });

        Assert.Null(options.Resolution);
        Assert.Equal("--fullscreen", options.AdvanceArguments);
        Assert.Equal(GameLaunchOptionMapper.FullscreenArgument, options.AdvanceArguments);
    }

    [Fact]
    public void Map_WithFullscreenAndNoWindow_StillAppendsFullscreenArgument()
    {
        var options = GameLaunchOptionMapper.Map(CreateRequest() with { LaunchFullscreen = true });

        Assert.Null(options.Resolution);
        Assert.Equal("--fullscreen", options.AdvanceArguments);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(960, 0)]
    [InlineData(0, 540)]
    public void Map_WithoutCompleteResolution_LeavesResolutionNull(int width, int height)
    {
        var options = GameLaunchOptionMapper.Map(CreateRequest() with { WindowWidth = width, WindowHeight = height });

        Assert.Null(options.Resolution);
    }

    [Fact]
    public void Map_ParsesAdditionalJvmArguments()
    {
        var options = GameLaunchOptionMapper.Map(CreateRequest() with
        {
            AdditionalJvmArguments = "  -Dfile.encoding=UTF-8   -Xss4M\t-Dfoo=bar  "
        });

        Assert.Equal(["-Dfile.encoding=UTF-8", "-Xss4M", "-Dfoo=bar"], options.AdditionalJvmArguments);
    }

    [Fact]
    public void Map_UsesSelectedGcMode()
    {
        var options = GameLaunchOptionMapper.Map(CreateRequest() with { GcMode = GameGcMode.Zgc });

        Assert.Equal(GcType.ZGc, options.GcType);
    }

    [Fact]
    public void DescribeGc_ReturnsReadableNames()
    {
        Assert.Equal("G1", GameLaunchOptionMapper.DescribeGc(GameGcMode.G1));
        Assert.Equal("ZGC", GameLaunchOptionMapper.DescribeGc(GameGcMode.Zgc));
        Assert.Equal("Parallel", GameLaunchOptionMapper.DescribeGc(GameGcMode.Parallel));
        Assert.Equal("Serial", GameLaunchOptionMapper.DescribeGc(GameGcMode.Serial));
        Assert.Equal("JVM 默认", GameLaunchOptionMapper.DescribeGc(GameGcMode.JvmDefault));
    }

    private static LaunchRequest CreateRequest() => new()
    {
        GameDirectory = Path.Combine(Path.GetTempPath(), "foxes-game"),
        VersionId = "1.21.8",
        PlayerName = "Foxes",
        MinMemoryMb = 1024,
        MaxMemoryMb = 4096
    };
}
