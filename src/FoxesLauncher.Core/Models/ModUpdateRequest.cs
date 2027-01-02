namespace FoxesLauncher.Core.Models;

/// <summary>把已安装的一个 mod 文件安全更新到 Modrinth 最新兼容版本。</summary>
public sealed record ModUpdateRequest
{
    public required string GameDirectory { get; init; }

    public required string VersionId { get; init; }

    public required string MinecraftVersion { get; init; }

    public GameLoaderKind Loader { get; init; }

    public required string ProjectId { get; init; }

    public string ProjectTitle { get; init; } = string.Empty;

    /// <summary>当前 mods 目录中已启用的文件名；更新成功后会被新文件替换或删除。</summary>
    public required string CurrentFileName { get; init; }

    /// <summary>当前文件 SHA1；用于确认文件未被用户改动。</summary>
    public required string CurrentSha1 { get; init; }

    /// <summary>检查更新时看到的最新文件 SHA1；若最新版本已变化则拒绝更新并要求重新检查。</summary>
    public required string ExpectedLatestSha1 { get; init; }
}
