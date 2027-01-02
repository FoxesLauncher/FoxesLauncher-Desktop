namespace FoxesLauncher.Core.Models;

/// <summary>重复 mod（同一 Modrinth 项目的多个已启用版本）检查结果。</summary>
public sealed record ModDuplicateCheckResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    /// <summary>扫描到的已启用 .jar 数量。</summary>
    public int ScannedCount { get; init; }

    /// <summary>哈希在 Modrinth 上识别出的已启用 jar 数量（含不构成重复的文件）。</summary>
    public int IdentifiedCount { get; init; }

    /// <summary>同一 Modrinth 项目对应 2 个及以上已启用文件的重复组；无重复时为空。</summary>
    public IReadOnlyList<ModDuplicateGroup> Groups { get; init; } = [];

    public static ModDuplicateCheckResult Success(
        int scannedCount,
        int identifiedCount,
        IReadOnlyList<ModDuplicateGroup> groups) => new()
    {
        Succeeded = true,
        ScannedCount = scannedCount,
        IdentifiedCount = identifiedCount,
        Groups = groups
    };

    public static ModDuplicateCheckResult Failure(string errorMessage, int scannedCount = 0, int identifiedCount = 0) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage,
        ScannedCount = scannedCount,
        IdentifiedCount = identifiedCount
    };
}
