using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 为已安装的 Minecraft 版本安装加载器。当前支持 Fabric 与 Quilt（官方 Meta profile）以及 Forge、NeoForge（官方安装器）；OptiFine 等留待后续阶段。
/// </summary>
public interface ILoaderInstallService
{
    /// <summary>
    /// 获取指定 Minecraft 版本可用的加载器版本列表（Fabric 保持官方顺序，Quilt/NeoForge 稳定版优先并按版本号倒序，Forge 按版本号倒序）。
    /// 网络失败时抛出 <see cref="InvalidOperationException"/>；该 Minecraft 版本没有可用加载器时返回空列表。
    /// </summary>
    Task<IReadOnlyList<LoaderVersionOption>> GetLoaderVersionsAsync(
        string minecraftVersion,
        GameLoaderKind loader,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 安装加载器：写入新的 versions/&lt;id&gt;/&lt;id&gt;.json（继承原版版本），再补全加载器所需的库。
    /// 不修改原版版本目录，也不删除已有实例；目标版本已存在时视为继续补全。
    /// </summary>
    Task<InstallResult> InstallLoaderAsync(
        LoaderInstallRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
