using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;

namespace FoxesLauncher.Core.Tests.Settings;

public sealed class VersionLaunchOptionsValidatorTests
{
    private static VersionLaunchOptions Valid() => new()
    {
        MinMemoryMb = 1536,
        MaxMemoryMb = 2560,
        WindowWidth = 1024,
        WindowHeight = 576,
        GcMode = GameGcMode.Parallel,
        AdditionalJvmArguments = "-Dfoxes.test=1 -Xss4M"
    };

    [Fact]
    public void Validate_WithValidOptions_ReturnsNoErrors()
    {
        Assert.Empty(VersionLaunchOptionsValidator.Validate(Valid()));
    }

    [Fact]
    public void Validate_WithDefaults_ReturnsNoErrors()
    {
        Assert.Empty(VersionLaunchOptionsValidator.Validate(new VersionLaunchOptions()));
    }

    [Theory]
    [InlineData(1536, 1024)]
    [InlineData(500, 2048)]
    [InlineData(1024, 70000)]
    [InlineData(0, 2048)]
    public void Validate_WithInvalidMemory_ReturnsErrors(int minMemoryMb, int maxMemoryMb)
    {
        var options = Valid() with { MinMemoryMb = minMemoryMb, MaxMemoryMb = maxMemoryMb };

        var errors = VersionLaunchOptionsValidator.Validate(options);

        Assert.NotEmpty(errors);
        Assert.Contains(errors, error => error.Contains("内存", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_WithMinGreaterThanMax_ReportsSpecificError()
    {
        var errors = VersionLaunchOptionsValidator.Validate(Valid() with { MinMemoryMb = 4096, MaxMemoryMb = 2048 });

        Assert.Contains(errors, error => error.Contains("最小内存不能大于最大内存", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(1024, 0)]
    [InlineData(0, 576)]
    [InlineData(639, 576)]
    [InlineData(1024, 359)]
    [InlineData(7681, 576)]
    [InlineData(1024, 4321)]
    public void Validate_WithInvalidResolution_ReturnsResolutionError(int width, int height)
    {
        var options = Valid() with { WindowWidth = width, WindowHeight = height };

        var errors = VersionLaunchOptionsValidator.Validate(options);

        Assert.Contains(errors, error => error.Contains("窗口", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_WithZeroResolution_IsValid()
    {
        var options = Valid() with { WindowWidth = 0, WindowHeight = 0 };

        Assert.Empty(VersionLaunchOptionsValidator.Validate(options));
    }

    [Fact]
    public void Validate_WithUndefinedGcMode_ReturnsError()
    {
        var errors = VersionLaunchOptionsValidator.Validate(Valid() with { GcMode = (GameGcMode)99 });

        Assert.Contains(errors, error => error.Contains("GC", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("-Xmx2G")]
    [InlineData("-Xms1G")]
    [InlineData("-cp")]
    [InlineData("-jar")]
    [InlineData("file.encoding=UTF-8")]
    [InlineData("-Dfoxes.test=\"quoted\"")]
    public void Validate_WithInvalidJvmArguments_ReturnsError(string arguments)
    {
        var errors = VersionLaunchOptionsValidator.Validate(Valid() with { AdditionalJvmArguments = arguments });

        Assert.Contains(errors, error => error.Contains("JVM", StringComparison.Ordinal));
    }

    [Fact]
    public void Normalize_TrimsArgumentsAndNullBecomesEmpty()
    {
        var normalized = VersionLaunchOptionsValidator.Normalize(Valid() with { AdditionalJvmArguments = "  -Dfoxes.test=1  " });
        Assert.Equal("-Dfoxes.test=1", normalized.AdditionalJvmArguments);

        var withNull = VersionLaunchOptionsValidator.Normalize(Valid() with { AdditionalJvmArguments = null! });
        Assert.Equal(string.Empty, withNull.AdditionalJvmArguments);
    }

    [Fact]
    public void FromSettings_CopiesAllLaunchOptionFields()
    {
        var settings = new LauncherSettings
        {
            GameDirectory = Path.Combine(Path.GetTempPath(), "game"),
            MinMemoryMb = 1536,
            MaxMemoryMb = 3072,
            WindowWidth = 1280,
            WindowHeight = 720,
            GcMode = GameGcMode.Zgc,
            AdditionalJvmArguments = "-Dfoxes.test=1",
            LaunchFullscreen = true
        };

        var options = VersionLaunchOptions.FromSettings(settings);

        Assert.Equal(1536, options.MinMemoryMb);
        Assert.Equal(3072, options.MaxMemoryMb);
        Assert.Equal(1280, options.WindowWidth);
        Assert.Equal(720, options.WindowHeight);
        Assert.Equal(GameGcMode.Zgc, options.GcMode);
        Assert.Equal("-Dfoxes.test=1", options.AdditionalJvmArguments);
        Assert.True(options.LaunchFullscreen);
        Assert.Empty(VersionLaunchOptionsValidator.Validate(options));
    }
}
