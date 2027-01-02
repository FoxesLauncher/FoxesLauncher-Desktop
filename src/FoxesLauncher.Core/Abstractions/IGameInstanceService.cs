using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>本地实例管理：统计/列出 mod、启用禁用与删除 mod、删除与重命名版本目录。</summary>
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
    /// 把 versions/&lt;versionId&gt; 重命名为 versions/&lt;newVersionId&gt;：版本 JSON 改名为 &lt;newVersionId&gt;.json 并改写其中的 id，
    /// 保留 mods、config、saves 等全部文件。拒绝链接目录、无效或系统保留名、目标已存在、以及被其它版本 inheritsFrom 引用的版本；
    /// 不修改其它版本、libraries/assets 或 launcher_profiles.json。
    /// </summary>
    Task<InstanceRenameResult> RenameVersionAsync(string gameDirectory, string versionId, string newVersionId, CancellationToken cancellationToken = default);
}
