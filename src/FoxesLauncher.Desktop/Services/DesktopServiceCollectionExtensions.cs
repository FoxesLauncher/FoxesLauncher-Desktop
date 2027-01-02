using FoxesLauncher.Desktop.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace FoxesLauncher.Desktop.Services;

/// <summary>
/// Desktop 层的依赖注入注册入口。
/// </summary>
public static class DesktopServiceCollectionExtensions
{
    public static IServiceCollection AddDesktopServices(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<HomePageViewModel>();
        services.AddSingleton<VersionsPageViewModel>();
        services.AddSingleton<InstallPageViewModel>();
        services.AddSingleton<ResourcePacksPageViewModel>();
        services.AddSingleton<SettingsPageViewModel>();

        return services;
    }
}
