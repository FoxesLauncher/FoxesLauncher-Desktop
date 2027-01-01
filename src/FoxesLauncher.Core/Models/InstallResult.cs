namespace FoxesLauncher.Core.Models;

/// <summary>安装或资源补全的结果。</summary>
public sealed record InstallResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    public string VersionId { get; init; } = string.Empty;

    /// <summary>本次实际写入磁盘的文件数。</summary>
    public int DownloadedFiles { get; init; }

    /// <summary>已存在且校验通过、被跳过的文件数。</summary>
    public int SkippedFiles { get; init; }

    public int FailedFiles { get; init; }

    public long DownloadedBytes { get; init; }

    public static InstallResult Success(
        string versionId,
        int downloadedFiles,
        int skippedFiles,
        long downloadedBytes) => new()
    {
        Succeeded = true,
        VersionId = versionId,
        DownloadedFiles = downloadedFiles,
        SkippedFiles = skippedFiles,
        DownloadedBytes = downloadedBytes
    };

    public static InstallResult Failure(
        string errorMessage,
        string versionId = "",
        int downloadedFiles = 0,
        int skippedFiles = 0,
        int failedFiles = 0,
        long downloadedBytes = 0) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage,
        VersionId = versionId,
        DownloadedFiles = downloadedFiles,
        SkippedFiles = skippedFiles,
        FailedFiles = failedFiles,
        DownloadedBytes = downloadedBytes
    };
}
