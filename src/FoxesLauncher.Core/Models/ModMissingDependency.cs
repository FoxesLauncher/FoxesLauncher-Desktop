namespace FoxesLauncher.Core.Models;

/// <summary>一个在已安装 mod 的 required 依赖中被声明、但当前实例未安装对应项目的缺失依赖。</summary>
public sealed record ModMissingDependency
{
    /// <summary>缺失依赖的 Modrinth 项目 ID。</summary>
    public required string ProjectId { get; init; }

    public required string ProjectTitle { get; init; }

    /// <summary>
    /// 依赖方声明的固定版本 ID；没有依赖方指定或各依赖方指定的版本不一致时为 null
    /// （安装时取当前实例加载器/Minecraft 版本的最新兼容版本）。
    /// </summary>
    public string? PinnedVersionId { get; init; }

    /// <summary>声明该必需依赖的已安装文件名（按名称排序）。</summary>
    public required IReadOnlyList<string> RequiredByFiles { get; init; }
}
