namespace FoxesLauncher.Core.Models;

/// <summary>导入本地 Modrinth 整合包（.mrpack）的请求。</summary>
public sealed record ModpackImportRequest
{
    public required string GameDirectory { get; init; }

    /// <summary>本地 .mrpack 文件的绝对路径。</summary>
    public required string ModpackFilePath { get; init; }

    /// <summary>
    /// 可选实例名（版本目录名）。为空时：Fabric / Quilt 使用“整合包名 版本”；
    /// Forge / NeoForge 使用官方安装器默认版本名。
    /// </summary>
    public string? InstanceName { get; init; }

    public DownloadSource DownloadSource { get; init; } = DownloadSource.Official;

    /// <summary>可选 Java 可执行文件（Forge / NeoForge 官方安装器使用）；留空时自动选择。</summary>
    public string? JavaExecutablePath { get; init; }
}
