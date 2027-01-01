using FoxesLauncher.Core.Abstractions;

namespace FoxesLauncher.Core.Tests;

internal sealed class TestAppPaths : IAppPaths, IDisposable
{
    public TestAppPaths()
    {
        Root = Path.Combine(Path.GetTempPath(), "foxes-launcher-core-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string ConfigDirectory => Path.Combine(Root, "config");

    public string DataDirectory => Path.Combine(Root, "data");

    public string CacheDirectory => Path.Combine(Root, "cache");

    public string LogsDirectory => Path.Combine(Root, "logs");

    public string DefaultGameDirectory => Path.Combine(Root, "game");

    public string SettingsFilePath => Path.Combine(ConfigDirectory, "settings.json");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
                Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // 临时目录清理失败不视为测试失败。
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
