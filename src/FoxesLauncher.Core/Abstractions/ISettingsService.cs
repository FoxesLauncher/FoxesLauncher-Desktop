using FoxesLauncher.Core.Settings;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 启动器设置的读取与持久化。
/// </summary>
public interface ISettingsService
{
    /// <summary>最近一次成功加载或保存的设置；尚未加载时为 <see langword="null"/>。</summary>
    LauncherSettings? Current { get; }

    /// <summary>
    /// 加载设置。首次运行或设置文件损坏时返回默认设置。
    /// 返回的对象是不可变快照，调用方修改后需通过 <see cref="SaveAsync"/> 持久化。
    /// </summary>
    Task<LauncherSettings> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 校验并保存设置。校验失败时抛出 <see cref="SettingsValidationException"/>。
    /// </summary>
    Task SaveAsync(LauncherSettings settings, CancellationToken cancellationToken = default);
}
