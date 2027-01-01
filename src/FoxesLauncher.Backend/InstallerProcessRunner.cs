using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace FoxesLauncher.Backend;

/// <summary>Java 安装器进程的运行结果（退出码、启动/超时错误与最后若干行输出）。</summary>
internal sealed record InstallerProcessResult(int ExitCode, string? Error, IReadOnlyList<string> OutputTail);

/// <summary>
/// Forge 与 NeoForge 官方安装器共用的进程执行逻辑：java -jar &lt;installer&gt; &lt;extraArguments…&gt;，
/// UTF-8 逐行转发 stdout/stderr、保留最后 40 行、整体 600 秒超时并在取消/超时时结束进程树。
/// </summary>
internal static class InstallerProcessRunner
{
    public const int InstallerTimeoutSeconds = 600;

    public static async Task<InstallerProcessResult> RunAsync(
        string javaExecutablePath,
        string installerJarPath,
        string gameDirectory,
        IReadOnlyList<string> extraArguments,
        string displayName,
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
        foreach (var argument in extraArguments)
            startInfo.ArgumentList.Add(argument);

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
                return new InstallerProcessResult(-1, "无法启动 Java 进程。", []);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            return new InstallerProcessResult(-1, "无法启动 Java 进程：" + exception.Message, []);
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

            return new InstallerProcessResult(
                -1,
                $"{displayName} 安装器运行超时（超过 {InstallerTimeoutSeconds} 秒）。请检查网络后重试。",
                tail.ToArray());
        }

        // 确保异步输出事件已全部到达。
        process.WaitForExit();
        return new InstallerProcessResult(process.ExitCode, null, tail.ToArray());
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
