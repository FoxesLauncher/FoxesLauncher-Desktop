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
        // 日志已在 Program.Main 中、Avalonia 初始化之前配置，这里复用同一个 Logger。
        var paths = AppPaths.Create();
        Log.Information("应用宿主开始初始化，配置目录：{ConfigDirectory}", paths.ConfigDirectory);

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
        builder.Services.AddSingleton<IVersionLaunchOptionsService, JsonVersionLaunchOptionsService>();
        builder.Services.AddDesktopServices();

        var host = builder.Build();
        host.Start();
        return host;
    }
}
