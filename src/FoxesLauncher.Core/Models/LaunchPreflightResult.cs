namespace FoxesLauncher.Core.Models;

/// <summary>启动前检查结果。Errors 会阻断启动；Warnings 仅提示。</summary>
public sealed record LaunchPreflightResult
{
    public IReadOnlyList<string> Errors { get; init; } = [];

    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>是否可以通过“补全资源”修复（缺少客户端 jar、运行库/本地库或资源索引）。</summary>
    public bool CanRepair { get; init; }

    public bool HasErrors => Errors.Count > 0;

    public bool HasWarnings => Warnings.Count > 0;

    public static LaunchPreflightResult Clean { get; } = new();

    public static LaunchPreflightResult Failure(string message) => new()
    {
        Errors = [message]
    };
}
