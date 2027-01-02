namespace FoxesLauncher.Core.Models;

/// <summary>已安装 mod 的缺失必需依赖检查结果。</summary>
public sealed record ModDependencyCheckResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    /// <summary>扫描到的已启用 .jar 数量。</summary>
    public int ScannedCount { get; init; }

    /// <summary>哈希在 Modrinth 上识别出的已启用 jar 数量。</summary>
    public int IdentifiedCount { get; init; }

    /// <summary>缺失的必需依赖（按依赖项目分组）；无缺失时为空。</summary>
    public IReadOnlyList<ModMissingDependency> MissingDependencies { get; init; } = [];

    public static ModDependencyCheckResult Success(
        int scannedCount,
        int identifiedCount,
        IReadOnlyList<ModMissingDependency> missingDependencies) => new()
    {
        Succeeded = true,
        ScannedCount = scannedCount,
        IdentifiedCount = identifiedCount,
        MissingDependencies = missingDependencies
    };

    public static ModDependencyCheckResult Failure(string errorMessage, int scannedCount = 0, int identifiedCount = 0) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage,
        ScannedCount = scannedCount,
        IdentifiedCount = identifiedCount
    };
}
