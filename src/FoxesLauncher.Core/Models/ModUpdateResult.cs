namespace FoxesLauncher.Core.Models;

/// <summary>更新一个已安装 mod 的结果。</summary>
public sealed record ModUpdateResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    public string OldFileName { get; init; } = string.Empty;

    public string NewFileName { get; init; } = string.Empty;

    public string VersionNumber { get; init; } = string.Empty;

    public string VersionType { get; init; } = string.Empty;

    public long BytesDownloaded { get; init; }

    /// <summary>最新版本文件在更新前已存在且 SHA1 一致，本次未重新下载，只移除了旧文件。</summary>
    public bool NewFileAlreadyPresent { get; init; }

    public static ModUpdateResult Success(
        string oldFileName,
        string newFileName,
        string versionNumber,
        string versionType,
        long bytesDownloaded,
        bool newFileAlreadyPresent = false) => new()
    {
        Succeeded = true,
        OldFileName = oldFileName,
        NewFileName = newFileName,
        VersionNumber = versionNumber,
        VersionType = versionType,
        BytesDownloaded = bytesDownloaded,
        NewFileAlreadyPresent = newFileAlreadyPresent
    };

    public static ModUpdateResult Failure(
        string errorMessage,
        string oldFileName = "",
        string newFileName = "") => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage,
        OldFileName = oldFileName,
        NewFileName = newFileName
    };
}
