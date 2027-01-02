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
    /// 列出该 mod 与给定 Minecraft 版本和加载器兼容的版本（按 Modrinth 接口顺序，通常发布时间倒序），
    /// 至多 <paramref name="limit"/> 项；每项包含版本号、类型、主文件与发布时间，用于选择历史版本安装。
    /// 仅支持 Fabric / Quilt / Forge / NeoForge；其它加载器或无效版本号抛出 <see cref="ArgumentException"/>；
    /// 网络、HTTP 或解析失败抛出 <see cref="InvalidOperationException"/>。
    /// </summary>
    Task<IReadOnlyList<ModVersionSummary>> GetVersionsAsync(
        string projectId,
        string minecraftVersion,
        GameLoaderKind loader,
        int limit = 10,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 为指定实例安装该 mod 的指定兼容版本：按版本 ID 取版本并校验它属于该项目、兼容当前加载器与 Minecraft 版本、
    /// 主文件合法；再递归安装该版本声明的必需依赖（规则与最新版安装相同），最后安装该版本主文件。
    /// 不覆盖同名不同内容的文件；不安装其它版本/依赖冲突处理。
    /// </summary>
    Task<ModInstallResult> InstallSpecificVersionAsync(ModVersionInstallRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 为指定实例安装该 mod 的最新兼容版本（优先 release，否则取接口顺序中的首个兼容版本），
    /// 并递归安装版本声明的必需依赖（`required`；优先使用依赖指定的版本，否则取该依赖的最新兼容版本；
    /// 忽略 optional / embedded / incompatible 依赖）。每个文件下载并校验 SHA1/大小后写入
    /// versions/&lt;VersionId&gt;/mods；不覆盖已有同名文件。
    /// </summary>
    Task<ModInstallResult> InstallLatestAsync(ModInstallRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 扫描指定实例 mods 顶层的已启用 `.jar`，按 SHA1 查询 Modrinth 上兼容当前加载器与 Minecraft 版本的最新版本；
    /// 返回存在更新的文件；未识别或已是最新的文件不列出。只读，不会改动文件；忽略 `.jar.disabled`。
    /// </summary>
    Task<ModUpdateCheckResult> CheckUpdatesAsync(ModUpdateCheckRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 扫描指定实例 mods 顶层的已启用 `.jar`，按 SHA1 通过 Modrinth 识别所属项目，找出同一项目对应 2 个及以上文件的
    /// 重复组（同一 mod 的多版本冲突）。组内按发布时间从新到旧排序；只读，不删除任何文件；忽略 `.jar.disabled` 与
    /// 未识别的 jar；不读取 jar 元数据，也不判断加载器/Minecraft 版本兼容性。
    /// </summary>
    Task<ModDuplicateCheckResult> CheckDuplicatesAsync(ModDuplicateCheckRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 扫描指定实例 mods 顶层的已启用 `.jar`，按 SHA1 识别 Modrinth 项目与版本，读取各版本声明的 `required` 依赖；
    /// 若某个必需依赖对应的项目没有任何已安装文件，则按依赖项目分组返回（附声明它的已安装文件名、固定版本 ID）。
    /// 只读，不安装/删除文件；忽略 `.jar.disabled`、未识别 jar 与 optional/embedded/incompatible 依赖；
    /// 不判断依赖的版本兼容性，也不读取 jar 元数据。
    /// </summary>
    Task<ModDependencyCheckResult> CheckDependenciesAsync(ModDependencyCheckRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 补装缺失的必需依赖：优先使用依赖方指定的固定版本（不可用时回退到最新兼容版本），并递归安装该依赖声明的
    /// 必需依赖；下载校验与同名防护与安装最新版一致。
    /// </summary>
    Task<ModInstallResult> InstallMissingDependencyAsync(ModMissingDependencyInstallRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 更新一个已安装的 mod：重新确认当前文件 SHA1 未变且最新版本仍为检查时看到的版本，
    /// 下载并校验新版本后替换同名文件或写入新文件名并移除旧文件；失败时尽量保持原文件不变。
    /// 不自动安装新版本新增的必需依赖。
    /// </summary>
    Task<ModUpdateResult> UpdateInstalledAsync(ModUpdateRequest request, CancellationToken cancellationToken = default);
}
