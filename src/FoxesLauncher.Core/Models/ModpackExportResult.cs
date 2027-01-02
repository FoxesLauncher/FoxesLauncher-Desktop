namespace FoxesLauncher.Core.Models;

/// <summary>导出 Modrinth 整合包的结果。</summary>
public sealed record ModpackExportResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    public string OutputPath { get; init; } = string.Empty;

    /// <summary>写入索引 files 的 Modrinth mod 文件数量（仅记录下载地址，不打包进 zip）。</summary>
    public int ModrinthFileCount { get; init; }

    /// <summary>无法在 Modrinth 识别、随包放入 overrides/mods/ 的 mod 数量。</summary>
    public int BundledModCount { get; init; }

    /// <summary>随包放入 overrides/config/ 的配置文件数量。</summary>
    public int ConfigFileCount { get; init; }

    /// <summary>overrides 文件总数（随包 mod + config 文件）。</summary>
    public int OverrideFileCount { get; init; }

    public long ArchiveBytes { get; init; }

    public string Name { get; init; } = string.Empty;

    public string Version { get; init; } = string.Empty;

    public string MinecraftVersion { get; init; } = string.Empty;

    public GameLoaderKind Loader { get; init; }

    public string LoaderVersion { get; init; } = string.Empty;

    public static ModpackExportResult Success(
        string outputPath,
        int modrinthFileCount,
        int bundledModCount,
        int configFileCount,
        long archiveBytes,
        string name,
        string version,
        string minecraftVersion,
        GameLoaderKind loader,
        string loaderVersion) => new()
    {
        Succeeded = true,
        OutputPath = outputPath,
        ModrinthFileCount = modrinthFileCount,
        BundledModCount = bundledModCount,
        ConfigFileCount = configFileCount,
        OverrideFileCount = bundledModCount + configFileCount,
        ArchiveBytes = archiveBytes,
        Name = name,
        Version = version,
        MinecraftVersion = minecraftVersion,
        Loader = loader,
        LoaderVersion = loaderVersion
    };

    public static ModpackExportResult Failure(string errorMessage) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage
    };
}
