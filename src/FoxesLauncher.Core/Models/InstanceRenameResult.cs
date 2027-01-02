namespace FoxesLauncher.Core.Models;

/// <summary>重命名版本目录的结果。</summary>
public sealed record InstanceRenameResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    public string? OldVersionId { get; init; }

    public string? NewVersionId { get; init; }

    /// <summary>重命名后的版本目录绝对路径。</summary>
    public string? VersionDirectory { get; init; }

    public static InstanceRenameResult Success(string oldVersionId, string newVersionId, string versionDirectory) => new()
    {
        Succeeded = true,
        OldVersionId = oldVersionId,
        NewVersionId = newVersionId,
        VersionDirectory = versionDirectory
    };

    public static InstanceRenameResult Failure(string message) => new()
    {
        Succeeded = false,
        ErrorMessage = message
    };
}
