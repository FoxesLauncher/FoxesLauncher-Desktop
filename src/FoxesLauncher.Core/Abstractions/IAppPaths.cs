namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 提供应用配置、数据、缓存和日志所在的目录。具体路径由平台层决定。
/// </summary>
public interface IAppPaths
{
    /// <summary>用户可编辑的配置目录，例如设置文件所在位置。</summary>
    string ConfigDirectory { get; }

    /// <summary>应用数据目录。</summary>
    string DataDirectory { get; }

    /// <summary>可重新生成的缓存目录。</summary>
    string CacheDirectory { get; }

    /// <summary>运行日志目录。</summary>
    string LogsDirectory { get; }

    /// <summary>首次启动时默认使用的 Minecraft 游戏目录。</summary>
    string DefaultGameDirectory { get; }

    /// <summary>设置文件（settings.json）的完整路径。</summary>
    string SettingsFilePath { get; }
}
