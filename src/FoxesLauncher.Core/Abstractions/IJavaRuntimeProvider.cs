using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 发现和探测本机 Java 运行时。
/// </summary>
public interface IJavaRuntimeProvider
{
    /// <summary>
    /// 扫描本机可用的 Java 运行时。失败或未找到时返回空列表。
    /// </summary>
    Task<IReadOnlyList<JavaRuntime>> DiscoverAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 探测指定的 Java 可执行文件。文件不存在或无法解析时返回 <see langword="null"/>。
    /// </summary>
    Task<JavaRuntime?> ProbeAsync(string executablePath, CancellationToken cancellationToken = default);
}
