using System.Reflection;

namespace FoxesLauncher.Desktop;

/// <summary>
/// 应用级元数据，供界面与日志复用。
/// </summary>
public static class AppInfo
{
    public const string Name = "FoxesLauncher";
    public const string ProductName = "FoxesLauncher Desktop";
    public const string FrameworkLabel = "Avalonia 12 · .NET 10 · ProjBobcat 2.1.2";

    public static string Version { get; } = ResolveVersion();

    public static string VersionLabel => $"v{Version} · 早期预览";

    private static string ResolveVersion()
    {
        var assembly = typeof(AppInfo).Assembly;
        var informationalVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (!string.IsNullOrWhiteSpace(informationalVersion))
        {
            var metadataSeparator = informationalVersion.IndexOf('+');
            return metadataSeparator >= 0 ? informationalVersion[..metadataSeparator] : informationalVersion;
        }

        var version = assembly.GetName().Version;
        return version is null ? "0.1.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }
}
