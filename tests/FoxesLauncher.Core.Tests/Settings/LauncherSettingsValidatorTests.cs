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
            PlayerName = "  Alex_01  "
        };

        var normalized = LauncherSettingsValidator.Normalize(settings);

        Assert.Equal(gameDirectory, normalized.GameDirectory);
        Assert.Equal(javaPath, normalized.JavaExecutablePath);
        Assert.Equal("Alex_01", normalized.PlayerName);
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
