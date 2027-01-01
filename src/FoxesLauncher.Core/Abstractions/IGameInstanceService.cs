using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>本地实例管理：统计 mod 数量与删除版本目录。</summary>
public interface IGameInstanceService
{
    /// <summary>统计 versions/&lt;versionId&gt;/mods 下的 jar 数量；目录不存在或读取失败时返回 0。</summary>
    Task<int> CountModsAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 永久删除 versions/&lt;versionId&gt; 目录（含 mods、saves 与配置）。只允许删除游戏目录 versions/ 下的直接子目录，
    /// 拒绝链接形式的目录；不跟随链接，也不修改其它版本或 launcher_profiles.json。
    /// </summary>
    Task<InstanceDeleteResult> DeleteVersionAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default);
}
