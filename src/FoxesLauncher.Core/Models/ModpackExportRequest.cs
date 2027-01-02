namespace FoxesLauncher.Core.Models;

/// <summary>把本地实例导出为 Modrinth 整合包（.mrpack）。</summary>
public sealed record ModpackExportRequest
{
    public required string GameDirectory { get; init; }

    /// <summary>要导出的实例版本目录名。</summary>
    public required string VersionId { get; init; }

    /// <summary>输出 .mrpack 的绝对路径；已存在时拒绝覆盖。</summary>
    public required string OutputPath { get; init; }

    /// <summary>整合包名称（必填，≤100 字符）。</summary>
    public required string Name { get; init; }

    /// <summary>整合包版本（可空，默认 1.0.0；≤40 字符）。</summary>
    public string Version { get; init; } = string.Empty;
}
