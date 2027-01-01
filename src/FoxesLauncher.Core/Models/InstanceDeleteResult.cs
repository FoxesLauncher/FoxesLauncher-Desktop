namespace FoxesLauncher.Core.Models;

/// <summary>删除版本目录的结果。</summary>
public sealed record InstanceDeleteResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    public string? DeletedPath { get; init; }

    public static InstanceDeleteResult Success(string deletedPath) => new()
    {
        Succeeded = true,
        DeletedPath = deletedPath
    };

    public static InstanceDeleteResult Failure(string message) => new()
    {
        Succeeded = false,
        ErrorMessage = message
    };
}
