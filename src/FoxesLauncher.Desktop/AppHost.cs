using FoxesLauncher.Backend;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Settings;
using FoxesLauncher.Desktop.Services;
using FoxesLauncher.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;

namespace FoxesLauncher.Desktop;

/// <summary>
/// 组合根：建立配置/日志/DI，并注册 Platform、Backend 与 Desktop 各层服务。
/// </summary>
internal static class AppHost
{
    public static IHost Create(string[] args)
    {
        var paths = AppPaths.Create();
        Directory.CreateDirectory(paths.LogsDirectory);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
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

        Log.Information("FoxesLauncher {Version} 启动，配置目录：{ConfigDirectory}", AppInfo.Version, paths.ConfigDirectory);

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ApplicationName = AppInfo.Name,
            ContentRootPath = AppContext.BaseDirectory
        });

        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(Log.Logger, dispose: false);

        builder.Services.AddSingleton<IAppPaths>(paths);
        builder.Services.AddHttpClient();
        builder.Services.AddPlatformServices();
        builder.Services.AddProjBobcatBackend();

        builder.Services.AddSingleton<ISettingsService, JsonSettingsService>();
        builder.Services.AddDesktopServices();

        var host = builder.Build();
        host.Start();
        return host;
    }
}
