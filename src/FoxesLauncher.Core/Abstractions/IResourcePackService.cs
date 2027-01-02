using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 管理 versions/&lt;versionId&gt;/resourcepacks 中的资源包，以及该实例 options.txt 的启用状态（resourcePacks）。
/// 只操作所选实例目录，不修改共享 .minecraft 根目录或其它版本。
/// </summary>
public interface IResourcePackService
{
    /// <summary>列出 resourcepacks/ 顶层的 .zip 与文件夹资源包，并按 options.txt 标注启用状态。</summary>
    Task<ResourcePackListResult> ListAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default);

    /// <summary>启用/禁用资源包：在 options.txt 的 resourcePacks 中添加/移除 file/&lt;packName&gt;（禁用时同时清理 incompatibleResourcePacks）。</summary>
    Task<ResourcePackOperationResult> SetEnabledAsync(
        string gameDirectory,
        string versionId,
        string packName,
        bool enabled,
        CancellationToken cancellationToken = default);

    /// <summary>把本地 .zip 资源包复制到 resourcepacks/（校验 zip 与根目录 pack.mcmeta；不覆盖同名文件）。</summary>
    Task<ResourcePackOperationResult> ImportAsync(
        string gameDirectory,
        string versionId,
        string sourceZipPath,
        CancellationToken cancellationToken = default);

    /// <summary>删除 resourcepacks/ 中的资源包（zip 文件或文件夹；不跟随链接），并尽量从 options.txt 中移除其条目。</summary>
    Task<ResourcePackOperationResult> DeleteAsync(
        string gameDirectory,
        string versionId,
        string packName,
        CancellationToken cancellationToken = default);
}
