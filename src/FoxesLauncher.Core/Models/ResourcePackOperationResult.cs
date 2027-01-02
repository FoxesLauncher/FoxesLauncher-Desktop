namespace FoxesLauncher.Core.Models;

/// <summary>启用/禁用、导入或删除资源包的结果。</summary>
public sealed record ResourcePackOperationResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    /// <summary>操作的资源包文件名/文件夹名。</summary>
    public string? PackName { get; init; }

    /// <summary>启用/禁用操作后的状态。</summary>
    public bool? IsEnabled { get; init; }

    /// <summary>导入后的资源包大小（字节）。</summary>
    public long? SizeBytes { get; init; }

    public static ResourcePackOperationResult Success(string? packName = null, bool? isEnabled = null, long? sizeBytes = null) => new()
    {
        Succeeded = true,
        PackName = packName,
        IsEnabled = isEnabled,
        SizeBytes = sizeBytes
    };

    public static ResourcePackOperationResult Failure(string message, string? packName = null) => new()
    {
        Succeeded = false,
        ErrorMessage = message,
        PackName = packName
    };
}
