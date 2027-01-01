using FoxesLauncher.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace FoxesLauncher.Backend;

/// <summary>
/// 启动后端的依赖注入注册入口。
/// </summary>
public static class BackendServiceCollectionExtensions
{
    public static IServiceCollection AddProjBobcatBackend(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IGameLauncher, ProjBobcatGameLauncher>();

        return services;
    }
}
