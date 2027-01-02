using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>本地实例管理：统计/列出 mod、启用禁用与删除 mod、删除/重命名版本目录与版本回收站。</summary>
public interface IGameInstanceService
{
    /// <summary>统计 versions/&lt;versionId&gt;/mods 下启用的 jar 数量（不含 .jar.disabled）；目录不存在或读取失败时返回 0。</summary>
    Task<int> CountModsAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default);

    /// <summary>列出 versions/&lt;versionId&gt;/mods 顶层的 .jar 与 .jar.disabled 文件；目录不存在时返回空列表。</summary>
    Task<IReadOnlyList<ModFileInfo>> ListModsAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 启用/禁用单个 mod：在 mods 目录内把 &lt;name&gt;.jar 与 &lt;name&gt;.jar.disabled 重命名互换。
    /// 目标文件已存在、源文件不存在或 mods 目录为链接时失败；不覆盖、不删除任何文件。
    /// </summary>
    Task<ModFileOperationResult> SetModEnabledAsync(
        string gameDirectory,
        string versionId,
        string fileName,
        bool enabled,
        CancellationToken cancellationToken = default);

    /// <summary>删除 mods 目录顶层的一个 .jar / .jar.disabled 文件（仅该文件，不触及其它 mod 与存档）；mods 目录为链接时拒绝。</summary>
    Task<ModFileOperationResult> DeleteModAsync(
        string gameDirectory,
        string versionId,
        string fileName,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 永久删除 versions/&lt;versionId&gt; 目录（含 mods、saves 与配置）。只允许删除游戏目录 versions/ 下的直接子目录，
    /// 拒绝链接形式的目录；不跟随链接，也不修改其它版本或 launcher_profiles.json。
    /// </summary>
    Task<InstanceDeleteResult> DeleteVersionAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 把 versions/&lt;versionId&gt; 移到 &lt;游戏目录&gt;/trash/&lt;versionId&gt;-&lt;yyyyMMdd-HHmmss&gt;[-N]/&lt;versionId&gt;/（软删除，保留全部文件）。
    /// 拒绝链接目录；不修改其它版本、libraries/assets、launcher_profiles.json 或按版本启动设置。
    /// </summary>
    Task<InstanceTrashResult> TrashVersionAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default);

    /// <summary>列出回收站（trash/）中结构完整、非链接的版本条目，按移入时间倒序；目录不存在或无效时返回空列表。</summary>
    Task<IReadOnlyList<TrashEntryInfo>> ListTrashAsync(string gameDirectory, CancellationToken cancellationToken = default);

    /// <summary>
    /// 把回收站条目恢复为 versions/&lt;原版本名&gt;（版本 JSON 与文件原样保留）；目标目录已存在、条目无效或为链接时失败，
    /// 不覆盖已有版本、不改动回收站条目。成功后尽力清理空的条目目录。
    /// </summary>
    Task<InstanceRestoreResult> RestoreTrashAsync(string gameDirectory, string entryName, CancellationToken cancellationToken = default);

    /// <summary>永久删除一个回收站条目（trash/&lt;entryName&gt; 整个目录），拒绝链接；不影响已安装版本。</summary>
    Task<InstanceDeleteResult> DeleteTrashEntryAsync(string gameDirectory, string entryName, CancellationToken cancellationToken = default);

    /// <summary>
    /// 把 versions/&lt;versionId&gt; 重命名为 versions/&lt;newVersionId&gt;：版本 JSON 改名为 &lt;newVersionId&gt;.json 并改写其中的 id，
    /// 保留 mods、config、saves 等全部文件。拒绝链接目录、无效或系统保留名、目标已存在、以及被其它版本 inheritsFrom 引用的版本；
    /// 不修改其它版本、libraries/assets 或 launcher_profiles.json。
    /// </summary>
    Task<InstanceRenameResult> RenameVersionAsync(string gameDirectory, string versionId, string newVersionId, CancellationToken cancellationToken = default);
}
