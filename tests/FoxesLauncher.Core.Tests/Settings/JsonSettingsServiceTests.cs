using System.Text.Json;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Core.Tests.Settings;

public sealed class JsonSettingsServiceTests
{
    [Fact]
    public async Task LoadAsync_WhenFileMissing_ReturnsDefaultsWithoutCreatingFile()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);

        var settings = await service.LoadAsync();

        Assert.Equal(paths.DefaultGameDirectory, settings.GameDirectory);
        Assert.Equal(LauncherRules.DefaultPlayerName, settings.PlayerName);
        Assert.Equal(LauncherRules.DefaultMinMemoryMb, settings.MinMemoryMb);
        Assert.Equal(LauncherRules.DefaultMaxMemoryMb, settings.MaxMemoryMb);
        Assert.Null(settings.JavaExecutablePath);
        Assert.Equal(JavaDownloadSource.Mojang, settings.JavaDownloadSource);
        Assert.Equal(VersionIsolationMode.Auto, settings.VersionIsolationMode);
        Assert.Equal(GameGcMode.G1, settings.GcMode);
        Assert.Equal(0, settings.WindowWidth);
        Assert.Equal(0, settings.WindowHeight);
        Assert.Equal(string.Empty, settings.AdditionalJvmArguments);
        Assert.False(settings.LaunchFullscreen);
        Assert.False(settings.AutoRepairBeforeLaunch);
        Assert.False(File.Exists(paths.SettingsFilePath));
        Assert.Same(settings, service.Current);
    }

    [Fact]
    public async Task SaveAsync_ThenNewServiceLoads_RoundTripsAllValues()
    {
        using var paths = new TestAppPaths();
        var javaFile = Path.Combine(paths.Root, "jdk", "bin", "java.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(javaFile)!);
        await File.WriteAllTextAsync(javaFile, "stub");

        var settings = new LauncherSettings
        {
            GameDirectory = Path.Combine(paths.Root, "custom-game"),
            JavaExecutablePath = javaFile,
            JavaDownloadSource = JavaDownloadSource.Adoptium,
            PlayerName = "Alex_01",
            MinMemoryMb = 1024,
            MaxMemoryMb = 6144,
            VersionIsolationMode = VersionIsolationMode.Always,
            WindowWidth = 1280,
            WindowHeight = 720,
            GcMode = GameGcMode.Zgc,
            AdditionalJvmArguments = "-Dfile.encoding=UTF-8 -Xss4M",
            LaunchFullscreen = true,
            AutoRepairBeforeLaunch = true
        };

        using (var service = CreateService(paths))
        {
            await service.SaveAsync(settings);
            Assert.Equal(settings, service.Current);
        }

        Assert.True(File.Exists(paths.SettingsFilePath));
        var json = await File.ReadAllTextAsync(paths.SettingsFilePath);
        Assert.Contains("\"gameDirectory\"", json);
        Assert.Contains("\"minMemoryMb\"", json);
        Assert.Contains("\"versionIsolationMode\": \"always\"", json);
        Assert.Contains("\"windowWidth\": 1280", json);
        Assert.Contains("\"windowHeight\": 720", json);
        Assert.Contains("\"gcMode\": \"zgc\"", json);
        Assert.Contains("\"additionalJvmArguments\": \"-Dfile.encoding=UTF-8 -Xss4M\"", json);
        Assert.Contains("\"launchFullscreen\": true", json);
        Assert.Contains("\"autoRepairBeforeLaunch\": true", json);
        Assert.Contains("\"javaDownloadSource\": \"adoptium\"", json);

        using var reloadedService = CreateService(paths);
        var reloaded = await reloadedService.LoadAsync();
        Assert.Equal(settings, reloaded);
    }

    [Fact]
    public async Task SaveAsync_WithInvalidSettings_ThrowsAndDoesNotWriteFile()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);

        var invalid = LauncherSettings.CreateDefault(paths.DefaultGameDirectory) with
        {
            PlayerName = "bad name!",
            MinMemoryMb = 4096,
            MaxMemoryMb = 2048
        };

        var exception = await Assert.ThrowsAsync<SettingsValidationException>(() => service.SaveAsync(invalid));

        Assert.Contains(exception.Errors, error => error.Contains("离线玩家名", StringComparison.Ordinal));
        Assert.Contains(exception.Errors, error => error.Contains("最小内存不能大于最大内存", StringComparison.Ordinal));
        Assert.False(File.Exists(paths.SettingsFilePath));

        using var reloadedService = CreateService(paths);
        var reloaded = await reloadedService.LoadAsync();
        Assert.Equal(paths.DefaultGameDirectory, reloaded.GameDirectory);
    }

    [Fact]
    public async Task LoadAsync_WhenFileCorrupt_ReturnsDefaultsAndKeepsFileForInspection()
    {
        using var paths = new TestAppPaths();
        Directory.CreateDirectory(paths.ConfigDirectory);
        await File.WriteAllTextAsync(paths.SettingsFilePath, "{ this is not valid json");

        using var service = CreateService(paths);
        var settings = await service.LoadAsync();

        Assert.Equal(paths.DefaultGameDirectory, settings.GameDirectory);
        Assert.Equal(LauncherRules.DefaultPlayerName, settings.PlayerName);
        Assert.True(File.Exists(paths.SettingsFilePath));
    }

    [Fact]
    public async Task LoadAsync_WhenFieldsAreMissing_FillsDefaults()
    {
        using var paths = new TestAppPaths();
        Directory.CreateDirectory(paths.ConfigDirectory);
        await File.WriteAllTextAsync(
            paths.SettingsFilePath,
            "{\"playerName\": \"Alex\", \"maxMemoryMb\": 2048}");

        using var service = CreateService(paths);
        var settings = await service.LoadAsync();

        Assert.Equal(paths.DefaultGameDirectory, settings.GameDirectory);
        Assert.Equal("Alex", settings.PlayerName);
        Assert.Equal(LauncherRules.DefaultMinMemoryMb, settings.MinMemoryMb);
        Assert.Equal(2048, settings.MaxMemoryMb);
        Assert.Equal(GameGcMode.G1, settings.GcMode);
        Assert.Equal(0, settings.WindowWidth);
        Assert.Equal(0, settings.WindowHeight);
        Assert.Equal(string.Empty, settings.AdditionalJvmArguments);
    }

    [Fact]
    public async Task SaveAsync_NormalizesWhitespaceAndTrailingSeparators()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);
        var gameDirectory = Path.Combine(paths.Root, "game folder");
        var settings = LauncherSettings.CreateDefault("  " + gameDirectory + Path.DirectorySeparatorChar + "  ");

        await service.SaveAsync(settings);
        var loaded = await CreateService(paths).LoadAsync();

        Assert.Equal(gameDirectory, loaded.GameDirectory);
        Assert.Equal(settings with { GameDirectory = gameDirectory }, loaded);
    }

    [Fact]
    public async Task SaveAsync_ThenOverwrite_LeavesNoTemporaryFiles()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);
        var settings = LauncherSettings.CreateDefault(Path.Combine(paths.Root, "game"));

        await service.SaveAsync(settings);
        await service.SaveAsync(settings with { PlayerName = "Alex" });

        var files = Directory.GetFiles(paths.ConfigDirectory);
        Assert.Single(files);
        Assert.Equal(paths.SettingsFilePath, files[0]);
        var loaded = await service.LoadAsync();
        Assert.Equal("Alex", loaded.PlayerName);
    }

    [Theory]
    [InlineData("true", VersionIsolationMode.Always)]
    [InlineData("false", VersionIsolationMode.Auto)]
    public async Task LoadAsync_WhenLegacyIsolationFieldExists_MigratesToNewMode(string legacyValue, VersionIsolationMode expected)
    {
        using var paths = new TestAppPaths();
        Directory.CreateDirectory(paths.ConfigDirectory);
        await File.WriteAllTextAsync(
            paths.SettingsFilePath,
            "{\"gameDirectory\": \"" + paths.DefaultGameDirectory.Replace("\\", "\\\\") + "\", \"enableVersionIsolation\": " + legacyValue + "}");

        using var service = CreateService(paths);
        var settings = await service.LoadAsync();

        Assert.Equal(expected, settings.VersionIsolationMode);
    }

    [Fact]
    public async Task LoadAsync_WhenBothIsolationFieldsExist_PrefersNewField()
    {
        using var paths = new TestAppPaths();
        Directory.CreateDirectory(paths.ConfigDirectory);
        var gameDirectory = paths.DefaultGameDirectory.Replace("\\", "\\\\");
        await File.WriteAllTextAsync(
            paths.SettingsFilePath,
            "{\"gameDirectory\": \"" + gameDirectory + "\", \"enableVersionIsolation\": true, \"versionIsolationMode\": \"never\"}");

        using var service = CreateService(paths);
        var settings = await service.LoadAsync();

        Assert.Equal(VersionIsolationMode.Never, settings.VersionIsolationMode);
    }

    [Fact]
    public async Task SaveAsync_DefaultIsolationMode_WritesAuto()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);

        await service.SaveAsync(LauncherSettings.CreateDefault(paths.DefaultGameDirectory));

        var json = await File.ReadAllTextAsync(paths.SettingsFilePath);
        Assert.Contains("\"versionIsolationMode\": \"auto\"", json);
        Assert.DoesNotContain("enableVersionIsolation", json);
    }

    [Fact]
    public async Task LoadAsync_WhenFileMissing_AccountDefaultsToOffline()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);

        var settings = await service.LoadAsync();

        Assert.Equal(AccountMode.Offline, settings.AccountMode);
        Assert.Equal(string.Empty, settings.ExternalAuthServer);
        Assert.Equal(string.Empty, settings.ExternalEmail);
    }

    [Fact]
    public async Task SaveAsync_ExternalAccount_RoundTripsWithoutPersistingPassword()
    {
        using var paths = new TestAppPaths();
        var settings = LauncherSettings.CreateDefault(paths.DefaultGameDirectory) with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "https://example.com/api/yggdrasil",
            ExternalEmail = "player@example.com"
        };

        using (var service = CreateService(paths))
            await service.SaveAsync(settings);

        var json = await File.ReadAllTextAsync(paths.SettingsFilePath);
        Assert.Contains("\"accountMode\": \"externalYggdrasil\"", json);
        Assert.Contains("\"externalAuthServer\": \"https://example.com/api/yggdrasil\"", json);
        Assert.Contains("\"externalEmail\": \"player@example.com\"", json);
        Assert.DoesNotContain("password", json, StringComparison.OrdinalIgnoreCase);

        using var reloadedService = CreateService(paths);
        var reloaded = await reloadedService.LoadAsync();
        Assert.Equal(settings, reloaded);
    }

    [Fact]
    public async Task SaveAsync_ExternalAccountWithInvalidServer_ThrowsAndDoesNotWriteFile()
    {
        using var paths = new TestAppPaths();
        using var service = CreateService(paths);
        var settings = LauncherSettings.CreateDefault(paths.DefaultGameDirectory) with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "http://example.com/api/yggdrasil",
            ExternalEmail = "player@example.com"
        };

        var exception = await Assert.ThrowsAsync<SettingsValidationException>(() => service.SaveAsync(settings));

        Assert.Contains(exception.Errors, error => error.Contains("HTTPS", StringComparison.Ordinal));
        Assert.False(File.Exists(paths.SettingsFilePath));
    }

    private static JsonSettingsService CreateService(TestAppPaths paths) =>
        new(paths, NullLogger<JsonSettingsService>.Instance);
}
