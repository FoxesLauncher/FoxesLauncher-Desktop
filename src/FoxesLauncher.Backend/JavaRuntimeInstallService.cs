using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Backend;

/// <summary>按 <see cref="JavaDownloadSource"/> 选择 Mojang 官方清单或 Adoptium Temurin 归档的托管 Java 安装服务。</summary>
public sealed class JavaRuntimeInstallService : IJavaInstallService
{
    private readonly MojangJavaRuntimeInstallService _mojang;
    private readonly AdoptiumJavaRuntimeInstallService _adoptium;

    public JavaRuntimeInstallService(
        MojangJavaRuntimeInstallService mojang,
        AdoptiumJavaRuntimeInstallService adoptium)
    {
        _mojang = mojang;
        _adoptium = adoptium;
    }

    public Task<JavaInstallResult> InstallAsync(
        int requiredMajorVersion,
        JavaDownloadSource source,
        IProgress<JavaInstallProgress>? progress = null,
        CancellationToken cancellationToken = default) => source switch
    {
        JavaDownloadSource.Mojang => _mojang.InstallAsync(requiredMajorVersion, progress, cancellationToken),
        JavaDownloadSource.Adoptium => _adoptium.InstallAsync(requiredMajorVersion, progress, cancellationToken),
        _ => Task.FromResult(JavaInstallResult.Failure("不支持的 Java 下载来源。"))
    };
}
