namespace FoxesLauncher.Core.Models;

/// <summary>实例 resourcepacks/ 中的一个资源包（zip 文件或文件夹）。</summary>
public sealed record ResourcePackInfo
{
    /// <summary>zip 文件名（含 .zip）或文件夹名；启用时对应 options.txt 中的 file/&lt;Name&gt;。</summary>
    public required string Name { get; init; }

    /// <summary>展示名（zip 去掉 .zip 后缀；文件夹为目录名）。</summary>
    public required string DisplayName { get; init; }

    public ResourcePackKind Kind { get; init; }

    /// <summary>zip 文件大小；文件夹为其内普通文件大小之和（读取失败时为 0）。</summary>
    public long SizeBytes { get; init; }

    /// <summary>options.txt 的 resourcePacks 是否包含 file/&lt;Name&gt;。</summary>
    public bool IsEnabled { get; init; }
}
