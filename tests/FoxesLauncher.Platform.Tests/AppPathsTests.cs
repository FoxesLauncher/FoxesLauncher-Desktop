using FoxesLauncher.Platform;

namespace FoxesLauncher.Platform.Tests;

public sealed class AppPathsTests
{
    [Fact]
    public void CreatePortable_UsesIsolatedLayoutUnderHome()
    {
        var root = Path.Combine(Path.GetTempPath(), "foxes-launcher-tests", Guid.NewGuid().ToString("N"));

        var paths = AppPaths.CreatePortable(root + Path.DirectorySeparatorChar);

        Assert.Equal(Path.Combine(root, "config"), paths.ConfigDirectory);
        Assert.Equal(Path.Combine(root, "data"), paths.DataDirectory);
        Assert.Equal(Path.Combine(root, "cache"), paths.CacheDirectory);
        Assert.Equal(Path.Combine(root, "logs"), paths.LogsDirectory);
        Assert.Equal(Path.Combine(root, ".minecraft"), paths.DefaultGameDirectory);
        Assert.Equal(Path.Combine(root, "config", "settings.json"), paths.SettingsFilePath);
        Assert.True(Path.IsPathFullyQualified(paths.ConfigDirectory));
        Assert.False(Directory.Exists(paths.ConfigDirectory));
    }

    [Fact]
    public void Create_WithHomeOverrideEnvironmentVariable_UsesPortableLayout()
    {
        var root = Path.Combine(Path.GetTempPath(), "foxes-launcher-tests", Guid.NewGuid().ToString("N"));
        var previous = Environment.GetEnvironmentVariable(AppPaths.HomeOverrideEnvironmentVariable);

        Environment.SetEnvironmentVariable(AppPaths.HomeOverrideEnvironmentVariable, root);
        try
        {
            var paths = AppPaths.Create();

            Assert.Equal(Path.Combine(root, "config"), paths.ConfigDirectory);
            Assert.Equal(Path.Combine(root, "logs"), paths.LogsDirectory);
            Assert.Equal(Path.Combine(root, ".minecraft"), paths.DefaultGameDirectory);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppPaths.HomeOverrideEnvironmentVariable, previous);
        }
    }

    [Fact]
    public void Create_DefaultPaths_AreAbsoluteAndConsistent()
    {
        var previous = Environment.GetEnvironmentVariable(AppPaths.HomeOverrideEnvironmentVariable);

        Environment.SetEnvironmentVariable(AppPaths.HomeOverrideEnvironmentVariable, null);
        try
        {
            var paths = AppPaths.Create();

            Assert.EndsWith("FoxesLauncher", paths.ConfigDirectory, StringComparison.Ordinal);
            Assert.True(Path.IsPathFullyQualified(paths.ConfigDirectory));
            Assert.True(Path.IsPathFullyQualified(paths.DataDirectory));
            Assert.True(Path.IsPathFullyQualified(paths.CacheDirectory));
            Assert.True(Path.IsPathFullyQualified(paths.LogsDirectory));
            Assert.True(Path.IsPathFullyQualified(paths.DefaultGameDirectory));
            Assert.StartsWith(paths.ConfigDirectory, paths.SettingsFilePath, StringComparison.Ordinal);
            Assert.EndsWith("settings.json", paths.SettingsFilePath, StringComparison.Ordinal);

            if (OperatingSystem.IsWindows())
            {
                Assert.EndsWith(Path.Combine(".minecraft"), paths.DefaultGameDirectory, StringComparison.Ordinal);
                Assert.EndsWith(Path.Combine("FoxesLauncher", "logs"), paths.LogsDirectory, StringComparison.Ordinal);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppPaths.HomeOverrideEnvironmentVariable, previous);
        }
    }
}