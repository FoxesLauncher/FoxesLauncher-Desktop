namespace FoxesLauncher.Core.Models;

/// <summary>把版本目录移到回收站的结果。</summary>
public sealed record InstanceTrashResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    /// <summary>回收站条目名（trash/&lt;EntryName&gt;/）。</summary>
    public string? EntryName { get; init; }

    public string? VersionId { get; init; }

    /// <summary>回收站条目目录的绝对路径。</summary>
    public string? TrashDirectory { get; init; }

    public int FileCount { get; init; }

    public long TotalBytes { get; init; }

    public static InstanceTrashResult Success(string entryName, string versionId, string trashDirectory, int fileCount, long totalBytes) => new()
    {
        Succeeded = true,
        EntryName = entryName,
        VersionId = versionId,
        TrashDirectory = trashDirectory,
        FileCount = fileCount,
        TotalBytes = totalBytes
    };

    public static InstanceTrashResult Failure(string message) => new()
    {
        Succeeded = false,
        ErrorMessage = message
    };
}
