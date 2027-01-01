using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 版本安装与资源补全的边界。安装原版版本、下载缺失或损坏的运行文件；不涉及加载器安装。
/// </summary>
public interface IGameInstallService
{
    /// <summary>获取版本清单中可安装的版本。网络失败时抛出 <see cref="InvalidOperationException"/>。</summary>
    Task<IReadOnlyList<RemoteVersion>> GetAvailableVersionsAsync(
        DownloadSource source,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 安装指定版本：写入版本 JSON，并补全客户端 jar、运行库、本地库与资源。
    /// 版本已存在时不会覆盖已有的有效版本 JSON，只补全缺失文件。
    /// </summary>
    Task<InstallResult> InstallVersionAsync(
        InstallVersionRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>为已安装版本补全缺失或校验失败的文件。</summary>
    Task<InstallResult> CompleteResourcesAsync(
        CompleteResourcesRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
