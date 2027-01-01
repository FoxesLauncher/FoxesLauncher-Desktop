using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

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
    public const int InstallerTimeoutSeconds = 600;

    public async Task<ForgeInstallerRunResult> RunAsync(
        string javaExecutablePath,
        string installerJarPath,
        string gameDirectory,
        Action<string> onOutputLine,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = javaExecutablePath,
            WorkingDirectory = gameDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        startInfo.ArgumentList.Add("-jar");
        startInfo.ArgumentList.Add(installerJarPath);
        startInfo.ArgumentList.Add("--installClient");
        startInfo.ArgumentList.Add(gameDirectory);

        using var process = new Process { StartInfo = startInfo };
        var tail = new ConcurrentQueue<string>();

        void HandleLine(string? line)
        {
            if (line is null)
                return;

            tail.Enqueue(line);
            while (tail.Count > 40)
                tail.TryDequeue(out _);

            try
            {
                onOutputLine(line);
            }
            catch (Exception)
            {
                // 进度回调属于上层；其异常不应中断安装器。
            }
        }

        process.OutputDataReceived += (_, args) => HandleLine(args.Data);
        process.ErrorDataReceived += (_, args) => HandleLine(args.Data);

        try
        {
            if (!process.Start())
                return new ForgeInstallerRunResult(-1, "无法启动 Java 进程。", []);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            return new ForgeInstallerRunResult(-1, "无法启动 Java 进程：" + exception.Message, []);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(InstallerTimeoutSeconds));

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            if (cancellationToken.IsCancellationRequested)
                throw;

            return new ForgeInstallerRunResult(
                -1,
                $"Forge 安装器运行超时（超过 {InstallerTimeoutSeconds} 秒）。请检查网络后重试。",
                tail.ToArray());
        }

        // 确保异步输出事件已全部到达。
        process.WaitForExit();
        return new ForgeInstallerRunResult(process.ExitCode, null, tail.ToArray());
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // 进程可能已退出；忽略。
        }
    }
}
