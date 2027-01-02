namespace FoxesLauncher.Core.Models;

/// <summary>回收站（trash/）中的一个版本条目。</summary>
public sealed record TrashEntryInfo
{
    /// <summary>回收站条目目录名，例如 1.21.8-fabric-0.20.1-20270102-151500。</summary>
    public required string EntryName { get; init; }

    /// <summary>被移到回收站的版本 ID（与 versions/&lt;VersionId&gt; 目录同名）。</summary>
    public required string VersionId { get; init; }

    /// <summary>回收站条目目录的绝对路径。</summary>
    public required string TrashDirectory { get; init; }

    public int FileCount { get; init; }

    public long SizeBytes { get; init; }

    public DateTimeOffset TrashedAt { get; init; }
}
