namespace FoxesLauncher.Core.Models;

/// <summary>从 Modrinth 安装 mod 的结果。</summary>
public sealed record ModInstallResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    public string FileName { get; init; } = string.Empty;

    public string VersionNumber { get; init; } = string.Empty;

    public string VersionType { get; init; } = string.Empty;

    public long BytesDownloaded { get; init; }

    /// <summary>mods 目录已有同名且 SHA1 一致的文件，本次未重复下载。</summary>
    public bool AlreadyInstalled { get; init; }

    /// <summary>本次自动安装/跳过的必需依赖（按安装顺序：传递依赖在前，直接依赖在后）。</summary>
    public IReadOnlyList<ModDependencyInstallResult> Dependencies { get; init; } = [];

    public static ModInstallResult Success(
        string fileName,
        string versionNumber,
        string versionType,
        long bytesDownloaded,
        bool alreadyInstalled = false,
        IReadOnlyList<ModDependencyInstallResult>? dependencies = null) => new()
    {
        Succeeded = true,
        FileName = fileName,
        VersionNumber = versionNumber,
        VersionType = versionType,
        BytesDownloaded = bytesDownloaded,
        AlreadyInstalled = alreadyInstalled,
        Dependencies = dependencies ?? []
    };

    public static ModInstallResult Failure(
        string errorMessage,
        IReadOnlyList<ModDependencyInstallResult>? dependencies = null) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage,
        Dependencies = dependencies ?? []
    };
}
