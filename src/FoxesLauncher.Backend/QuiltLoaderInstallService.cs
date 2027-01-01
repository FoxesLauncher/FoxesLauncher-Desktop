using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Services;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// Quilt 加载器安装：读取官方 Quilt Meta v3 的版本列表与 profile JSON，写入新的版本目录并复用资源补全。
/// Quilt Meta v3 的列表没有 stable 标记且顺序不固定：按版本号自然排序，稳定版（不带 -beta/-rc 等后缀）优先；
/// 默认版本名与 Fabric 一致为 &lt;Minecraft 版本&gt;-quilt-&lt;加载器版本&gt;。
/// </summary>
public sealed class QuiltLoaderInstallService : MetaLoaderInstallService
{
    public QuiltLoaderInstallService(
        IHttpClientFactory httpClientFactory,
        IGameInstallService installService,
        ILogger<QuiltLoaderInstallService> logger)
        : base(httpClientFactory, installService, logger)
    {
    }

    protected override GameLoaderKind SupportedLoader => GameLoaderKind.Quilt;

    protected override string LoaderDisplayName => "Quilt";

    protected override string MetaBaseUrl => "https://meta.quiltmc.org";

    protected override string MetaApiVersion => "v3";

    protected override bool ReadsStableFlag => false;

    protected override string MainClassToken => "quilt";

    protected override IReadOnlyList<LoaderVersionOption> ArrangeVersions(IReadOnlyList<LoaderVersionOption> versions) =>
        versions
            .OrderByDescending(version => version.IsStable)
            .ThenByDescending(version => version.Version, VersionStringComparer.Instance)
            .ToList();
}
