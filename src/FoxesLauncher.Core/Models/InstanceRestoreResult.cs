namespace FoxesLauncher.Core.Models;

/// <summary>实例恢复结果。</summary>
public sealed record InstanceRestoreResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    /// <summary>恢复出的版本名（versions/&lt;VersionId&gt;）。</summary>
    public string VersionId { get; init; } = string.Empty;

    public int FileCount { get; init; }

    /// <summary>恢复出的文件总字节数（未压缩）。</summary>
    public long TotalBytes { get; init; }

    public static InstanceRestoreResult Success(string versionId, int fileCount, long totalBytes) => new()
    {
        Succeeded = true,
        VersionId = versionId,
        FileCount = fileCount,
        TotalBytes = totalBytes
    };

    public static InstanceRestoreResult Failure(string errorMessage) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage
    };
}
