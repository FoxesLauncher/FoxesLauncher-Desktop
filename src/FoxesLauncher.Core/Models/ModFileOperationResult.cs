namespace FoxesLauncher.Core.Models;

/// <summary>启用/禁用或删除单个 mod 文件的结果。</summary>
public sealed record ModFileOperationResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    /// <summary>操作后的文件名（启用为 .jar，禁用为 .jar.disabled；删除时为被删除的文件名）。</summary>
    public string? FileName { get; init; }

    public static ModFileOperationResult Success(string fileName) => new()
    {
        Succeeded = true,
        FileName = fileName
    };

    public static ModFileOperationResult Failure(string message, string? fileName = null) => new()
    {
        Succeeded = false,
        ErrorMessage = message,
        FileName = fileName
    };
}
