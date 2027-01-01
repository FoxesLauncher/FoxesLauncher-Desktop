using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Backend;

/// <summary>按加载器类型分派安装请求：Fabric/Quilt 走官方 Meta profile，Forge/NeoForge 走官方安装器。</summary>
public sealed class CompositeLoaderInstallService : ILoaderInstallService
{
    private readonly FabricLoaderInstallService _fabric;
    private readonly QuiltLoaderInstallService _quilt;
    private readonly ForgeLoaderInstallService _forge;
    private readonly NeoForgeLoaderInstallService _neoForge;

    public CompositeLoaderInstallService(
        FabricLoaderInstallService fabric,
        QuiltLoaderInstallService quilt,
        ForgeLoaderInstallService forge,
        NeoForgeLoaderInstallService neoForge)
    {
        _fabric = fabric;
        _quilt = quilt;
        _forge = forge;
        _neoForge = neoForge;
    }

    public Task<IReadOnlyList<LoaderVersionOption>> GetLoaderVersionsAsync(
        string minecraftVersion,
        GameLoaderKind loader,
        CancellationToken cancellationToken = default) => loader switch
    {
        GameLoaderKind.Fabric => _fabric.GetLoaderVersionsAsync(minecraftVersion, loader, cancellationToken),
        GameLoaderKind.Quilt => _quilt.GetLoaderVersionsAsync(minecraftVersion, loader, cancellationToken),
        GameLoaderKind.Forge => _forge.GetLoaderVersionsAsync(minecraftVersion, loader, cancellationToken),
        GameLoaderKind.NeoForge => _neoForge.GetLoaderVersionsAsync(minecraftVersion, loader, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(loader), "当前只支持 Fabric、Quilt、Forge 与 NeoForge 加载器。")
    };

    public Task<InstallResult> InstallLoaderAsync(
        LoaderInstallRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return request.Loader switch
        {
            GameLoaderKind.Fabric => _fabric.InstallLoaderAsync(request, progress, cancellationToken),
            GameLoaderKind.Quilt => _quilt.InstallLoaderAsync(request, progress, cancellationToken),
            GameLoaderKind.Forge => _forge.InstallLoaderAsync(request, progress, cancellationToken),
            GameLoaderKind.NeoForge => _neoForge.InstallLoaderAsync(request, progress, cancellationToken),
            _ => Task.FromResult(InstallResult.Failure(
                "当前只支持安装 Fabric、Quilt、Forge 或 NeoForge 加载器。",
                request.VersionId ?? string.Empty))
        };
    }
}
