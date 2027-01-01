namespace FoxesLauncher.Core.Abstractions;

/// <summary>用系统文件管理器打开目录。由 Platform 层实现，界面层只依赖此接口以便测试。</summary>
public interface IExternalShell
{
    void OpenDirectory(string path);
}
