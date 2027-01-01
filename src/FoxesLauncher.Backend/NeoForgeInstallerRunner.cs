namespace FoxesLauncher.Backend;

/// <summary>NeoForge 官方安装器的运行结果。OutputTail 保留最后若干行输出，便于失败时诊断。</summary>
public sealed record NeoForgeInstallerRunResult(int ExitCode, string? Error, IReadOnlyList<string> OutputTail);

/// <summary>
/// 运行 NeoForge 官方安装器：java -jar installer.jar --installClient &lt;gameDir&gt;，抽象出来便于单元测试。
/// 安装器依赖由 <see cref="NeoForgeLoaderInstallService"/> 预先从 ForgeCDN 镜像写入 libraries，因此不依赖 maven.neoforged.net。
/// </summary>
public interface INeoForgeInstallerRunner
{
    Task<NeoForgeInstallerRunResult> RunAsync(
        string javaExecutablePath,
        string installerJarPath,
        string gameDirectory,
        Action<string> onOutputLine,
        CancellationToken cancellationToken);
}

/// <summary>用真实 Java 进程运行 NeoForge 安装器，逐行转发输出并设置整体超时。</summary>
public sealed class ProcessNeoForgeInstallerRunner : INeoForgeInstallerRunner
{
    public const int InstallerTimeoutSeconds = InstallerProcessRunner.InstallerTimeoutSeconds;

    public async Task<NeoForgeInstallerRunResult> RunAsync(
        string javaExecutablePath,
        string installerJarPath,
        string gameDirectory,
        Action<string> onOutputLine,
        CancellationToken cancellationToken)
    {
        var result = await InstallerProcessRunner.RunAsync(
            javaExecutablePath,
            installerJarPath,
            gameDirectory,
            ["--installClient", gameDirectory],
            "NeoForge",
            onOutputLine,
            cancellationToken).ConfigureAwait(false);
        return new NeoForgeInstallerRunResult(result.ExitCode, result.Error, result.OutputTail);
    }
}
