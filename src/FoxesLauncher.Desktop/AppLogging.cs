using FoxesLauncher.Platform;
using Serilog;
using Serilog.Events;

namespace FoxesLauncher.Desktop;

/// <summary>
/// 应用日志配置。由 Program 在 Avalonia 初始化之前调用，确保 UI 启动失败时也有文件日志可查。
/// </summary>
internal static class AppLogging
{
    public static Serilog.ILogger Create(AppPaths paths)
    {
        Directory.CreateDirectory(paths.LogsDirectory);

        return new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            // HttpClient 会把每次重试的瞬态网络异常（连接重置、超时）连同堆栈写进日志；
            // 下载器自己会记录最终失败，因此这里抑制这些噪音（Serilog 的覆盖规则比 AddFilter 更可靠）。
            .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Fatal)
            .Enrich.FromLogContext()
            .WriteTo.Debug()
            .WriteTo.File(
                Path.Combine(paths.LogsDirectory, "foxeslauncher-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                rollOnFileSizeLimit: true,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                shared: true,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
    }
}
