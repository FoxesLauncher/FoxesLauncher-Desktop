using System.Diagnostics;
using FoxesLauncher.Core.Abstractions;

namespace FoxesLauncher.Platform;

/// <summary>用系统文件管理器打开目录（Windows 资源管理器、macOS Finder、Linux xdg-open）。</summary>
public sealed class SystemExternalShell : IExternalShell
{
    public void OpenDirectory(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = Path.GetFullPath(path);
        if (!Directory.Exists(fullPath))
            throw new DirectoryNotFoundException($"目录不存在：{fullPath}");

        Process.Start(new ProcessStartInfo
        {
            FileName = fullPath,
            UseShellExecute = true
        });
    }
}
