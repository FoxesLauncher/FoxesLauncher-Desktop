namespace FoxesLauncher.Core.Models;

/// <summary>安装与资源补全的进度快照。</summary>
public sealed record InstallProgress
{
    public required InstallStage Stage { get; init; }

    /// <summary>面向用户的进度描述，例如“正在补全运行库（12/91）”。</summary>
    public required string Message { get; init; }

    /// <summary>整体完成度，范围 0–1。</summary>
    public double Fraction { get; init; }

    public int CompletedFiles { get; init; }

    public int TotalFiles { get; init; }

    public long DownloadedBytes { get; init; }

    public long TotalBytes { get; init; }
}
