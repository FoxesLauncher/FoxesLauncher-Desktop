namespace FoxesLauncher.Core.Models;

/// <summary>下载安装托管 Java 运行时（Mojang 官方清单或 Adoptium Temurin）的结果。</summary>
public sealed record JavaInstallResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    /// <summary>安装后的 java / java.exe 完整路径。</summary>
    public string? ExecutablePath { get; init; }

    /// <summary>探测到的主版本。</summary>
    public int MajorVersion { get; init; }

    /// <summary>探测到的运行时显示名。</summary>
    public string? DisplayName { get; init; }

    /// <summary>下载的运行时文件总字节数。</summary>
    public long DownloadedBytes { get; init; }

    /// <summary>下载的运行时文件数量。</summary>
    public int FileCount { get; init; }

    public static JavaInstallResult Success(
        string executablePath,
        int majorVersion,
        string displayName,
        long downloadedBytes,
        int fileCount) => new()
    {
        Succeeded = true,
        ExecutablePath = executablePath,
        MajorVersion = majorVersion,
        DisplayName = displayName,
        DownloadedBytes = downloadedBytes,
        FileCount = fileCount
    };

    public static JavaInstallResult Failure(string errorMessage) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage
    };
}
