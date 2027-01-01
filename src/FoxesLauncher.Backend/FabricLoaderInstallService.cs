using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// Fabric 加载器安装：读取官方 Fabric Meta v2 的版本列表与 profile JSON，写入新的版本目录并复用资源补全。
/// 公共逻辑在 <see cref="MetaLoaderInstallService"/>；Fabric 保留官方列表顺序，并使用 Meta 提供的 stable 标记。
/// </summary>
public sealed class FabricLoaderInstallService : MetaLoaderInstallService
{
    public FabricLoaderInstallService(
        IHttpClientFactory httpClientFactory,
        IGameInstallService installService,
        ILogger<FabricLoaderInstallService> logger)
        : base(httpClientFactory, installService, logger)
    {
    }

    protected override GameLoaderKind SupportedLoader => GameLoaderKind.Fabric;

    protected override string LoaderDisplayName => "Fabric";

    protected override string MetaBaseUrl => "https://meta.fabricmc.net";

    protected override string MetaApiVersion => "v2";

    protected override bool ReadsStableFlag => true;

    protected override string MainClassToken => "fabric";
}
