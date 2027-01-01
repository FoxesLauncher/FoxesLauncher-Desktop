using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 下载并安装 Minecraft 官方 Java 运行时到启动器数据目录，供本机缺少合适 Java 的用户使用。
/// 安装结果应能被 <see cref="IJavaRuntimeProvider"/> 发现（数据目录下的 java 子目录）。
/// </summary>
public interface IJavaInstallService
{
    /// <summary>
    /// 安装满足指定主版本的 Minecraft 官方 Java 运行时（例如 21 → java-runtime-delta）。
    /// 成功时返回安装后的 java 可执行文件路径；网络、校验或写入失败返回失败结果。
    /// </summary>
    Task<JavaInstallResult> InstallAsync(
        int requiredMajorVersion,
        IProgress<JavaInstallProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
