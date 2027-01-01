using FoxesLauncher.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FoxesLauncher.Platform;

/// <summary>
/// 平台层的依赖注入注册入口。
/// </summary>
public static class PlatformServiceCollectionExtensions
{
    public static IServiceCollection AddPlatformServices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IAppPaths>(_ => AppPaths.Create());
        services.TryAddSingleton<IJavaRuntimeProvider, JavaRuntimeProvider>();
        services.TryAddSingleton<IExternalShell, SystemExternalShell>();

        return services;
    }
}
