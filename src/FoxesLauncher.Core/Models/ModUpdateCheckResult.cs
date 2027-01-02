namespace FoxesLauncher.Core.Models;

/// <summary>已安装 mod 的 Modrinth 更新检查结果。</summary>
public sealed record ModUpdateCheckResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    /// <summary>扫描到的已启用 .jar 数量。</summary>
    public int ScannedCount { get; init; }

    /// <summary>哈希在 Modrinth 上识别出的已启用 mod 数量（含已是最新与有更新）。</summary>
    public int IdentifiedCount { get; init; }

    public IReadOnlyList<ModUpdateInfo> Updates { get; init; } = [];

    public static ModUpdateCheckResult Success(
        int scannedCount,
        int identifiedCount,
        IReadOnlyList<ModUpdateInfo> updates) => new()
    {
        Succeeded = true,
        ScannedCount = scannedCount,
        IdentifiedCount = identifiedCount,
        Updates = updates
    };

    public static ModUpdateCheckResult Failure(string errorMessage, int scannedCount = 0, int identifiedCount = 0) => new()
    {
        Succeeded = false,
        ErrorMessage = errorMessage,
        ScannedCount = scannedCount,
        IdentifiedCount = identifiedCount
    };
}
