namespace FoxesLauncher.Core.Models;

/// <summary>补装一个缺失的必需依赖：优先使用依赖方声明的固定版本，不可用时回退到最新兼容版本。</summary>
public sealed record ModMissingDependencyInstallRequest
{
    public required string GameDirectory { get; init; }

    public required string VersionId { get; init; }

    public required string MinecraftVersion { get; init; }

    public GameLoaderKind Loader { get; init; }

    public required string ProjectId { get; init; }

    public string ProjectTitle { get; init; } = string.Empty;

    /// <summary>依赖方声明的固定版本 ID；为空时直接取最新兼容版本。</summary>
    public string? PinnedVersionId { get; init; }
}
