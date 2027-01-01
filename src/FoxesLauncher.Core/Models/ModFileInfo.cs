namespace FoxesLauncher.Core.Models;

/// <summary>实例 mods 目录中的一个 mod 文件。</summary>
public sealed record ModFileInfo
{
    /// <summary>磁盘上的文件名，例如 sodium.jar 或 sodium.jar.disabled。</summary>
    public required string FileName { get; init; }

    /// <summary>面向界面的展示名（去掉 .jar 与 .disabled 后缀）。</summary>
    public required string DisplayName { get; init; }

    /// <summary>是否为启用状态（以 .jar 结尾）；禁用状态的文件以 .jar.disabled 结尾。</summary>
    public required bool IsEnabled { get; init; }

    public long SizeBytes { get; init; }

    public DateTimeOffset LastModified { get; init; }
}
