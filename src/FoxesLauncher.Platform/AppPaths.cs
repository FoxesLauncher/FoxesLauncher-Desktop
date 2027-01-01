using FoxesLauncher.Core.Abstractions;

namespace FoxesLauncher.Platform;

/// <summary>
/// 按操作系统惯例解析应用目录，也支持通过 FOXESLAUNCHER_HOME 重定向到便携/隔离目录。
/// </summary>
public sealed class AppPaths : IAppPaths
{
    /// <summary>
    /// 设置后，所有配置、数据、缓存、日志与默认游戏目录都放在该目录下，
    /// 便于测试、便携运行和多环境隔离。
    /// </summary>
    public const string HomeOverrideEnvironmentVariable = "FOXESLAUNCHER_HOME";

    private AppPaths(
        string configDirectory,
        string dataDirectory,
        string cacheDirectory,
        string logsDirectory,
        string defaultGameDirectory)
    {
        ConfigDirectory = configDirectory;
        DataDirectory = dataDirectory;
        CacheDirectory = cacheDirectory;
        LogsDirectory = logsDirectory;
        DefaultGameDirectory = defaultGameDirectory;
    }

    public string ConfigDirectory { get; }

    public string DataDirectory { get; }

    public string CacheDirectory { get; }

    public string LogsDirectory { get; }

    public string DefaultGameDirectory { get; }

    public string SettingsFilePath => Path.Combine(ConfigDirectory, "settings.json");

    /// <summary>
    /// 解析当前环境的应用目录。若设置了 FOXESLAUNCHER_HOME，则使用便携目录布局。
    /// </summary>
    public static AppPaths Create() => Resolve(Environment.GetEnvironmentVariable(HomeOverrideEnvironmentVariable));

    /// <summary>
    /// 使用指定的根目录创建便携布局，布局本身不受当前操作系统影响。
    /// </summary>
    public static AppPaths CreatePortable(string homeDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(homeDirectory);
        return Resolve(homeDirectory);
    }

    private static AppPaths Resolve(string? homeOverride)
    {
        if (!string.IsNullOrWhiteSpace(homeOverride))
        {
            var home = NormalizeDirectory(homeOverride);
            return new AppPaths(
                Path.Combine(home, "config"),
                Path.Combine(home, "data"),
                Path.Combine(home, "cache"),
                Path.Combine(home, "logs"),
                Path.Combine(home, ".minecraft"));
        }

        if (OperatingSystem.IsWindows())
        {
            var appData = GetFolder(Environment.SpecialFolder.ApplicationData, "APPDATA");
            var localAppData = GetFolder(Environment.SpecialFolder.LocalApplicationData, "LOCALAPPDATA");
            var data = Path.Combine(localAppData, "FoxesLauncher");

            return new AppPaths(
                Path.Combine(appData, "FoxesLauncher"),
                data,
                Path.Combine(data, "cache"),
                Path.Combine(data, "logs"),
                Path.Combine(appData, ".minecraft"));
        }

        if (OperatingSystem.IsMacOS())
        {
            var home = GetHome();
            var applicationSupport = Path.Combine(home, "Library", "Application Support", "FoxesLauncher");

            return new AppPaths(
                applicationSupport,
                applicationSupport,
                Path.Combine(home, "Library", "Caches", "FoxesLauncher"),
                Path.Combine(home, "Library", "Logs", "FoxesLauncher"),
                Path.Combine(home, "Library", "Application Support", "minecraft"));
        }

        var unixHome = GetHome();
        var xdgConfig = GetXdgDirectory("XDG_CONFIG_HOME", Path.Combine(unixHome, ".config"));
        var xdgData = GetXdgDirectory("XDG_DATA_HOME", Path.Combine(unixHome, ".local", "share"));
        var xdgCache = GetXdgDirectory("XDG_CACHE_HOME", Path.Combine(unixHome, ".cache"));
        var unixData = Path.Combine(xdgData, "FoxesLauncher");

        return new AppPaths(
            Path.Combine(xdgConfig, "FoxesLauncher"),
            unixData,
            Path.Combine(xdgCache, "FoxesLauncher"),
            Path.Combine(unixData, "logs"),
            Path.Combine(unixHome, ".minecraft"));
    }

    private static string GetFolder(Environment.SpecialFolder folder, string fallbackEnvironmentVariable)
    {
        var value = Environment.GetFolderPath(folder);
        if (string.IsNullOrWhiteSpace(value))
            value = Environment.GetEnvironmentVariable(fallbackEnvironmentVariable);

        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"无法确定系统目录：{folder}（{fallbackEnvironmentVariable} 未设置）。");

        return NormalizeDirectory(value);
    }

    private static string GetHome()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(home))
            home = Environment.GetEnvironmentVariable("HOME");

        if (string.IsNullOrWhiteSpace(home))
            throw new InvalidOperationException("无法确定当前用户的主目录（HOME 未设置）。");

        return NormalizeDirectory(home);
    }

    private static string GetXdgDirectory(string environmentVariable, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(environmentVariable);
        return string.IsNullOrWhiteSpace(value) ? NormalizeDirectory(fallback) : NormalizeDirectory(value);
    }

    private static string NormalizeDirectory(string path)
    {
        var expanded = Environment.ExpandEnvironmentVariables(path.Trim());
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(expanded));
    }
}
