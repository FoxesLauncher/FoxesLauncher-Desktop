using System.Runtime.InteropServices;
using Avalonia;
using FoxesLauncher.Platform;
using Serilog;

namespace FoxesLauncher.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        AppPaths? paths = null;

        try
        {
            // 在 Avalonia 初始化之前建立文件日志：即使窗口创建前失败，也能留下可诊断的日志。
            paths = AppPaths.Create();
            Log.Logger = AppLogging.Create(paths);
            Log.Information(
                "FoxesLauncher {Version} 正在启动（配置目录：{ConfigDirectory}）",
                AppInfo.Version,
                paths.ConfigDirectory);

            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception exception)
        {
            ReportFatalStartupError(exception, paths, args);
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    // Avalonia 设计器也会调用此方法，不要删除。
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static void ReportFatalStartupError(Exception exception, AppPaths? paths, string[] args)
    {
        var summary = "FoxesLauncher 启动失败：" + exception.Message;

        try
        {
            Log.Fatal(exception, "FoxesLauncher 启动失败");
        }
        catch
        {
            // 启动早期日志系统本身也可能不可用；继续走兜底路径。
        }

        try
        {
            Console.Error.WriteLine(summary);
            Console.Error.WriteLine(exception);
        }
        catch
        {
            // WinExe 可能没有附加控制台。
        }

        var errorLogPath = TryWriteStartupErrorLog(summary, exception, paths?.LogsDirectory);

        var dialogText = errorLogPath is null
            ? summary
            : $"{summary}{Environment.NewLine}{Environment.NewLine}详细信息已写入：{errorLogPath}";

        ShowFatalErrorDialog(dialogText, args);
    }

    private static string? TryWriteStartupErrorLog(string summary, Exception exception, string? preferredLogsDirectory)
    {
        foreach (var logsDirectory in EnumerateLogDirectories(preferredLogsDirectory))
        {
            try
            {
                Directory.CreateDirectory(logsDirectory);
                var errorLogPath = Path.Combine(logsDirectory, "startup-errors.log");
                File.AppendAllText(
                    errorLogPath,
                    $"[{DateTimeOffset.Now:O}] {summary}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
                return errorLogPath;
            }
            catch (Exception logException) when (logException is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                // 尝试下一个兜底目录；所有目录都失败时返回 null，仍会尝试显示错误对话框。
            }
        }

        return null;
    }

    private static IEnumerable<string> EnumerateLogDirectories(string? preferredLogsDirectory)
    {
        if (!string.IsNullOrWhiteSpace(preferredLogsDirectory))
            yield return preferredLogsDirectory;

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
            yield return Path.Combine(localAppData, "FoxesLauncher", "logs");

        yield return Path.Combine(Path.GetTempPath(), "FoxesLauncher", "logs");
    }

    private static void ShowFatalErrorDialog(string message, string[] args)
    {
        if (!OperatingSystem.IsWindows() || !Environment.UserInteractive)
            return;

        // 允许自动化/诊断脚本通过 --no-error-dialog 跳过模态对话框，避免无人值守环境卡住。
        if (args.Any(arg => string.Equals(arg, "--no-error-dialog", StringComparison.OrdinalIgnoreCase)))
            return;

        try
        {
            _ = MessageBoxW(IntPtr.Zero, message, "FoxesLauncher 启动失败", 0x00000010);
        }
        catch
        {
            // 对话框失败不应再抛出。
        }
    }

    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}