using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 游戏版本发现与启动的边界。Core 层不依赖任何具体的启动核心，Backend 层负责实现。
/// </summary>
public interface IGameLauncher
{
    /// <summary>
    /// 扫描游戏目录中已安装的版本。目录不存在时应返回空列表，而不是抛出异常。
    /// </summary>
    Task<IReadOnlyList<GameVersion>> GetInstalledVersionsAsync(
        string gameDirectory,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 以离线模式启动指定版本。成功时返回已启动的游戏进程信息；
    /// 进程后续的日志和退出事件会通过 <paramref name="progress"/> 报告。
    /// </summary>
    Task<LaunchResult> LaunchAsync(
        LaunchRequest request,
        IProgress<LaunchLogEntry>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 不实际启动游戏，只检查版本、Java 无关的运行文件与版本隔离设置是否可以启动。
    /// 结果用于在首页提前提示缺失项，并决定是否提供“补全资源”操作。
    /// </summary>
    Task<LaunchPreflightResult> CheckPreflightAsync(
        LaunchPreflightRequest request,
        CancellationToken cancellationToken = default);
}
