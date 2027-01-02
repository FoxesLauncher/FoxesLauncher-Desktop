namespace FoxesLauncher.Core.Models;

/// <summary>导入 Modrinth 整合包的结果与摘要。</summary>
public sealed record ModpackImportResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    /// <summary>导入到的实例版本目录名（versions/&lt;VersionId&gt;）。</summary>
    public string VersionId { get; init; } = string.Empty;

    public string ModpackName { get; init; } = string.Empty;

    public string ModpackVersion { get; init; } = string.Empty;

    public string MinecraftVersion { get; init; } = string.Empty;

    public GameLoaderKind Loader { get; init; }

    public string LoaderVersion { get; init; } = string.Empty;

    /// <summary>整合包中需要下载的文件数（required / optional，不含 env.client 为 unsupported 的文件）。</summary>
    public int PlannedFileCount { get; init; }

    public int DownloadedFiles { get; init; }

    /// <summary>实例中已存在且 SHA1/大小一致、本次跳过的文件数。</summary>
    public int SkippedFiles { get; init; }

    /// <summary>env.client 为 unsupported 而被忽略的文件数。</summary>
    public int UnsupportedFiles { get; init; }

    /// <summary>本次写入的 overrides / client-overrides 文件数（含覆盖同名文件）。</summary>
    public int OverrideFiles { get; init; }

    public long DownloadedBytes { get; init; }

    public static ModpackImportResult Success(
        string versionId,
        string modpackName,
        string modpackVersion,
        string minecraftVersion,
        GameLoaderKind loader,
        string loaderVersion,
        int plannedFileCount,
        int downloadedFiles,
        int skippedFiles,
        int unsupportedFiles,
        int overrideFiles,
        long downloadedBytes) => new()
    {
        Succeeded = true,
        VersionId = versionId,
        ModpackName = modpackName,
        ModpackVersion = modpackVersion,
        MinecraftVersion = minecraftVersion,
        Loader = loader,
        LoaderVersion = loaderVersion,
        PlannedFileCount = plannedFileCount,
        DownloadedFiles = downloadedFiles,
        SkippedFiles = skippedFiles,
        UnsupportedFiles = unsupportedFiles,
        OverrideFiles = overrideFiles,
        DownloadedBytes = downloadedBytes
    };

    public static ModpackImportResult Failure(
        string errorMessage,
        string versionId = "",
        string modpackName = "") => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage,
        VersionId = versionId,
        ModpackName = modpackName
    };
}
