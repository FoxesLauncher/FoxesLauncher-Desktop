using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 实例备份与恢复：备份把 versions/&lt;版本名&gt; 打包为 &lt;游戏目录&gt;/backups/ 下的 zip；
/// 恢复只新建 versions/&lt;目标版本名&gt; 目录（版本 JSON 的 id 会改写为目标版本名），不覆盖已有版本，
/// 不修改其它版本或 launcher_profiles.json。
/// </summary>
public interface IInstanceBackupService
{
    /// <summary>备份指定实例目录为 zip；只复制文件，不跟随链接；拒绝超过上限的实例。</summary>
    Task<InstanceBackupResult> BackupAsync(InstanceBackupRequest request, CancellationToken cancellationToken = default);

    /// <summary>从备份 zip 恢复到新版本目录；校验归档路径与上限，目标已存在时拒绝，不覆盖任何已有版本。</summary>
    Task<InstanceRestoreResult> RestoreAsync(InstanceRestoreRequest request, CancellationToken cancellationToken = default);

    /// <summary>列出 &lt;游戏目录&gt;/backups/ 顶层的 .zip 备份（按写入时间从新到旧）；目录不存在时返回空列表。</summary>
    Task<IReadOnlyList<InstanceBackupInfo>> ListBackupsAsync(string gameDirectory, CancellationToken cancellationToken = default);
}
