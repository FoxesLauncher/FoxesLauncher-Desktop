namespace FoxesLauncher.Core.Models;

/// <summary>安装 mod 时自动安装的一个必需依赖的结果。</summary>
public sealed record ModDependencyInstallResult
{
    public required string ProjectId { get; init; }

    public required string Title { get; init; }

    public string FileName { get; init; } = string.Empty;

    public string VersionNumber { get; init; } = string.Empty;

    /// <summary>mods 目录已有同名且 SHA1 一致的文件，本次未重复下载。</summary>
    public bool AlreadyInstalled { get; init; }

    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    public static ModDependencyInstallResult Success(
        string projectId,
        string title,
        string fileName,
        string versionNumber,
        bool alreadyInstalled) => new()
    {
        ProjectId = projectId,
        Title = title,
        FileName = fileName,
        VersionNumber = versionNumber,
        AlreadyInstalled = alreadyInstalled,
        Succeeded = true
    };

    public static ModDependencyInstallResult Failure(
        string projectId,
        string title,
        string fileName,
        string versionNumber,
        string errorMessage) => new()
    {
        ProjectId = projectId,
        Title = title,
        FileName = fileName,
        VersionNumber = versionNumber,
        Succeeded = false,
        ErrorMessage = errorMessage
    };
}
