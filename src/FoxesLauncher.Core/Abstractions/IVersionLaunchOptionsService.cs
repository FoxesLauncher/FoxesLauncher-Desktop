using FoxesLauncher.Core.Settings;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 按游戏版本保存的启动选项覆盖（配置目录下的 version-launch-options.json）。
/// 未保存覆盖的版本继续使用全局设置。
/// </summary>
public interface IVersionLaunchOptionsService
{
    /// <summary>加载所有版本的启动选项覆盖；文件不存在或损坏时返回空字典。</summary>
    Task<IReadOnlyDictionary<string, VersionLaunchOptions>> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 校验并保存某版本的启动选项覆盖。校验失败时抛出 <see cref="SettingsValidationException"/>。
    /// </summary>
    Task SaveAsync(string versionId, VersionLaunchOptions options, CancellationToken cancellationToken = default);

    /// <summary>删除某版本的覆盖；返回是否确实删除了已有覆盖。</summary>
    Task<bool> DeleteAsync(string versionId, CancellationToken cancellationToken = default);
}
