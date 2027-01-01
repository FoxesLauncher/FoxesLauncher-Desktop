namespace FoxesLauncher.Backend;

/// <summary>Forge 官方安装器的运行结果。OutputTail 保留最后若干行输出，便于失败时诊断。</summary>
public sealed record ForgeInstallerRunResult(int ExitCode, string? Error, IReadOnlyList<string> OutputTail);

/// <summary>运行 Forge 官方安装器（java -jar installer.jar --installClient &lt;gameDir&gt;）。抽象出来便于单元测试。</summary>
public interface IForgeInstallerRunner
{
    Task<ForgeInstallerRunResult> RunAsync(
        string javaExecutablePath,
        string installerJarPath,
        string gameDirectory,
        Action<string> onOutputLine,
        CancellationToken cancellationToken);
}

/// <summary>用真实 Java 进程运行 Forge 安装器，逐行转发输出并设置整体超时。</summary>
public sealed class ProcessForgeInstallerRunner : IForgeInstallerRunner
{
    public const int InstallerTimeoutSeconds = InstallerProcessRunner.InstallerTimeoutSeconds;

    public async Task<ForgeInstallerRunResult> RunAsync(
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
            "Forge",
            onOutputLine,
            cancellationToken).ConfigureAwait(false);
        return new ForgeInstallerRunResult(result.ExitCode, result.Error, result.OutputTail);
    }
}
