using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>Mod 目录服务（当前实现为 Modrinth）：按实例的加载器与 Minecraft 版本搜索并安装兼容 mod。</summary>
public interface IModCatalogService
{
    /// <summary>
    /// 按关键词搜索与给定 Minecraft 版本和加载器兼容的 mod，按相关度返回至多 <paramref name="limit"/> 项。
    /// 仅支持 Fabric / Quilt / Forge / NeoForge；其它加载器或无效版本号抛出 <see cref="ArgumentException"/>。
    /// </summary>
    Task<IReadOnlyList<ModProjectSummary>> SearchModsAsync(
        string query,
        string minecraftVersion,
        GameLoaderKind loader,
        int limit = 8,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 为指定实例安装该 mod 的最新兼容版本（优先 release，否则取接口顺序中的首个兼容版本），
    /// 并递归安装版本声明的必需依赖（`required`；优先使用依赖指定的版本，否则取该依赖的最新兼容版本；
    /// 忽略 optional / embedded / incompatible 依赖）。每个文件下载并校验 SHA1/大小后写入
    /// versions/&lt;VersionId&gt;/mods；不覆盖已有同名文件。
    /// </summary>
    Task<ModInstallResult> InstallLatestAsync(ModInstallRequest request, CancellationToken cancellationToken = default);
}
