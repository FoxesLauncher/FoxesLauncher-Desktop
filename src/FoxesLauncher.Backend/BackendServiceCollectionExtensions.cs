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
        services.AddSingleton<IGameInstallService, GameInstallService>();
        services.AddSingleton<FabricLoaderInstallService>();
        services.AddSingleton<QuiltLoaderInstallService>();
        services.AddSingleton<MojangJavaRuntimeInstallService>();
        services.AddSingleton<AdoptiumJavaRuntimeInstallService>();
        services.AddSingleton<IJavaInstallService, JavaRuntimeInstallService>();
        services.AddSingleton<IForgeInstallerRunner, ProcessForgeInstallerRunner>();
        services.AddSingleton<ForgeLoaderInstallService>();
        services.AddSingleton<INeoForgeInstallerRunner, ProcessNeoForgeInstallerRunner>();
        services.AddSingleton<NeoForgeLoaderInstallService>();
        services.AddSingleton<ILoaderInstallService, CompositeLoaderInstallService>();
        services.AddSingleton<IGameInstanceService, GameInstanceService>();
        services.AddSingleton<IInstanceBackupService, InstanceBackupService>();
        services.AddSingleton<IModCatalogService, ModrinthService>();
        services.AddSingleton<IModpackImportService, ModrinthModpackImportService>();
        services.AddSingleton<IModpackExportService, ModrinthModpackExportService>();
        services.AddSingleton<IResourcePackService, ResourcePackService>();
        services.AddSingleton<ExternalAccountService>();
        services.AddSingleton<IExternalAccountService>(provider => provider.GetRequiredService<ExternalAccountService>());

        // 安装与补全自行用取消令牌控制每次请求的超时；HttpClient 默认的 100 秒总超时会截断慢速大文件。
        services.AddHttpClient(GameInstallService.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan);

        return services;
    }
}
