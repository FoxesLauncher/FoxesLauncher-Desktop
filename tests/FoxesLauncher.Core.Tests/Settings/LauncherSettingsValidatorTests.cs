using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;

namespace FoxesLauncher.Core.Tests.Settings;

public sealed class LauncherSettingsValidatorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "foxes-launcher-core-tests", Guid.NewGuid().ToString("N"));

    public LauncherSettingsValidatorTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public void Validate_DefaultSettings_AreValid()
    {
        var settings = LauncherSettings.CreateDefault(Path.Combine(_root, "game"));

        Assert.Empty(LauncherSettingsValidator.Validate(settings));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EmptyGameDirectory_IsRejected(string gameDirectory)
    {
        var settings = LauncherSettings.CreateDefault(gameDirectory);

        var errors = LauncherSettingsValidator.Validate(settings);

        Assert.Contains(errors, error => error.Contains("游戏目录不能为空", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RelativeGameDirectory_IsRejected()
    {
        var settings = LauncherSettings.CreateDefault("relative/game");

        var errors = LauncherSettingsValidator.Validate(settings);

        Assert.Contains(errors, error => error.Contains("游戏目录必须是绝对路径", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Foxes", true)]
    [InlineData("Alex_01", true)]
    [InlineData("ABC", true)]
    [InlineData("Fox", true)]
    [InlineData("A", false)]
    [InlineData("Foxes-Player", false)]
    [InlineData("Foxes Player", false)]
    [InlineData("狐狸玩家", false)]
    [InlineData("ThisNameIsWayTooLongForMinecraft", false)]
    public void Validate_PlayerName_FollowsMinecraftRules(string playerName, bool expectedValid)
    {
        var settings = LauncherSettings.CreateDefault(Path.Combine(_root, "game")) with { PlayerName = playerName };

        var errors = LauncherSettingsValidator.Validate(settings);

        Assert.Equal(expectedValid, errors.All(error => !error.Contains("离线玩家名", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(512, 65536, true)]
    [InlineData(1024, 4096, true)]
    [InlineData(511, 4096, false)]
    [InlineData(512, 65537, false)]
    [InlineData(4096, 2048, false)]
    public void Validate_MemoryBounds(int minMemoryMb, int maxMemoryMb, bool expectedValid)
    {
        var settings = LauncherSettings.CreateDefault(Path.Combine(_root, "game")) with
        {
            MinMemoryMb = minMemoryMb,
            MaxMemoryMb = maxMemoryMb
        };

        var errors = LauncherSettingsValidator.Validate(settings);

        Assert.Equal(expectedValid, errors.Count == 0);
    }

    [Fact]
    public void Validate_JavaPath_WhenEmptyOrExisting_IsValid_AndWhenMissingOrRelative_IsRejected()
    {
        var baseSettings = LauncherSettings.CreateDefault(Path.Combine(_root, "game"));
        var existingJava = Path.Combine(_root, "java.exe");
        File.WriteAllText(existingJava, "stub");

        Assert.Empty(LauncherSettingsValidator.Validate(baseSettings with { JavaExecutablePath = null }));
        Assert.Empty(LauncherSettingsValidator.Validate(baseSettings with { JavaExecutablePath = "   " }));
        Assert.Empty(LauncherSettingsValidator.Validate(baseSettings with { JavaExecutablePath = existingJava }));

        var relativeErrors = LauncherSettingsValidator.Validate(baseSettings with { JavaExecutablePath = "jdk/bin/java" });
        Assert.Contains(relativeErrors, error => error.Contains("Java 路径必须是绝对路径", StringComparison.Ordinal));

        var missingPath = Path.Combine(_root, "missing-java.exe");
        var missingErrors = LauncherSettingsValidator.Validate(baseSettings with { JavaExecutablePath = missingPath });
        Assert.Contains(missingErrors, error => error.Contains("Java 可执行文件不存在", StringComparison.Ordinal));
    }

    [Fact]
    public void Normalize_TrimsAndRemovesTrailingSeparator()
    {
        var gameDirectory = Path.Combine(_root, "game");
        var javaPath = Path.Combine(_root, "jdk", "bin", "java.exe");
        var settings = new LauncherSettings
        {
            GameDirectory = "  " + gameDirectory + Path.DirectorySeparatorChar + "  ",
            JavaExecutablePath = "  " + javaPath + "  ",
            PlayerName = "  Alex_01  ",
            AdditionalJvmArguments = "  -Dfile.encoding=UTF-8 -Xss4M  "
        };

        var normalized = LauncherSettingsValidator.Normalize(settings);

        Assert.Equal(gameDirectory, normalized.GameDirectory);
        Assert.Equal(javaPath, normalized.JavaExecutablePath);
        Assert.Equal("Alex_01", normalized.PlayerName);
        Assert.Equal("-Dfile.encoding=UTF-8 -Xss4M", normalized.AdditionalJvmArguments);
    }

    [Fact]
    public void Normalize_ExpandsEnvironmentVariables_InGameDirectory()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var variableName = "FOXES_TEST_GAME_" + Guid.NewGuid().ToString("N");
        var target = Path.Combine(_root, "game");
        Environment.SetEnvironmentVariable(variableName, target);
        try
        {
            var normalized = LauncherSettingsValidator.Normalize(
                LauncherSettings.CreateDefault($"%{variableName}%{Path.DirectorySeparatorChar}"));

            Assert.Equal(target, normalized.GameDirectory);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variableName, null);
        }
    }

    [Fact]
    public void Validate_LaunchOptionDefaults_AreSafe()
    {
        var settings = LauncherSettings.CreateDefault(Path.Combine(_root, "game"));

        Assert.Empty(LauncherSettingsValidator.Validate(settings));
        Assert.Equal(GameGcMode.G1, settings.GcMode);
        Assert.Equal(0, settings.WindowWidth);
        Assert.Equal(0, settings.WindowHeight);
        Assert.Equal(string.Empty, settings.AdditionalJvmArguments);
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(960, 540, true)]
    [InlineData(640, 360, true)]
    [InlineData(7680, 4320, true)]
    [InlineData(960, 0, false)]
    [InlineData(0, 540, false)]
    [InlineData(639, 360, false)]
    [InlineData(960, 359, false)]
    [InlineData(7681, 540, false)]
    [InlineData(960, 4321, false)]
    public void Validate_WindowResolution_RequiresBothDimensionsInRange(int width, int height, bool expectedValid)
    {
        var settings = LauncherSettings.CreateDefault(Path.Combine(_root, "game")) with
        {
            WindowWidth = width,
            WindowHeight = height
        };

        var errors = LauncherSettingsValidator.Validate(settings);

        Assert.Equal(expectedValid, errors.Count == 0);
    }

    [Fact]
    public void Validate_UndefinedGcMode_IsRejected()
    {
        var settings = LauncherSettings.CreateDefault(Path.Combine(_root, "game")) with { GcMode = (GameGcMode)999 };

        var errors = LauncherSettingsValidator.Validate(settings);

        Assert.Contains(errors, error => error.Contains("GC 选项无效", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("-Dfile.encoding=UTF-8", true)]
    [InlineData("-Dfile.encoding=UTF-8  -XX:+UseG1GC -Xss4M", true)]
    [InlineData("-XX:MaxGCPauseMillis=50", true)]
    [InlineData("-Xmx2G", false)]
    [InlineData("-Xms512m", false)]
    [InlineData("-cp foo.jar", false)]
    [InlineData("-jar game.jar", false)]
    [InlineData("foo", false)]
    [InlineData("-Dname=\"a b\"", false)]
    [InlineData("line1\nline2", false)]
    public void Validate_AdditionalJvmArguments(string arguments, bool expectedValid)
    {
        var settings = LauncherSettings.CreateDefault(Path.Combine(_root, "game")) with { AdditionalJvmArguments = arguments };

        var errors = LauncherSettingsValidator.Validate(settings);

        Assert.Equal(expectedValid, errors.Count == 0);
    }

    [Fact]
    public void Validate_AdditionalJvmArguments_RejectsTooManyTokensAndOverlongValues()
    {
        var baseSettings = LauncherSettings.CreateDefault(Path.Combine(_root, "game"));
        var manyTokens = string.Join(' ', Enumerable.Repeat("-Dfoo=bar", LauncherRules.MaxAdditionalJvmArgumentCount + 1));
        var manyErrors = LauncherSettingsValidator.Validate(baseSettings with { AdditionalJvmArguments = manyTokens });
        Assert.Contains(manyErrors, error => error.Contains($"最多 {LauncherRules.MaxAdditionalJvmArgumentCount} 项", StringComparison.Ordinal));

        var longToken = "-D" + new string('a', LauncherRules.MaxAdditionalJvmArgumentLength);
        var longTokenErrors = LauncherSettingsValidator.Validate(baseSettings with { AdditionalJvmArguments = longToken });
        Assert.Contains(longTokenErrors, error => error.Contains("单项过长", StringComparison.Ordinal));

        var longInput = string.Join(' ', Enumerable.Repeat("-Dfoo=bar", 60));
        var longInputErrors = LauncherSettingsValidator.Validate(baseSettings with { AdditionalJvmArguments = longInput });
        Assert.Contains(longInputErrors, error => error.Contains("过长", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_JavaDownloadSource_AllowsKnownSourcesAndRejectsUnknownValue()
    {
        var settings = LauncherSettings.CreateDefault(Path.Combine(_root, "game"));

        Assert.Empty(LauncherSettingsValidator.Validate(settings));
        Assert.Empty(LauncherSettingsValidator.Validate(settings with { JavaDownloadSource = JavaDownloadSource.Mojang }));
        Assert.Empty(LauncherSettingsValidator.Validate(settings with { JavaDownloadSource = JavaDownloadSource.Adoptium }));

        var errors = LauncherSettingsValidator.Validate(settings with { JavaDownloadSource = (JavaDownloadSource)99 });

        Assert.Contains(errors, error => error.Contains("Java 下载来源无效", StringComparison.Ordinal));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
