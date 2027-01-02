namespace FoxesLauncher.Core.Models;

/// <summary>读取实例资源包列表的结果。</summary>
public sealed record ResourcePackListResult
{
    public bool Succeeded { get; init; }

    public string? ErrorMessage { get; init; }

    public IReadOnlyList<ResourcePackInfo> Packs { get; init; } = [];

    /// <summary>options.txt 存在但无法读取/解析时的提示；此时 Packs 仍返回（启用状态按未启用显示）。</summary>
    public string? OptionsWarning { get; init; }

    public static ResourcePackListResult Success(IReadOnlyList<ResourcePackInfo> packs, string? optionsWarning = null) => new()
    {
        Succeeded = true,
        Packs = packs,
        OptionsWarning = optionsWarning
    };

    public static ResourcePackListResult Failure(string message) => new()
    {
        Succeeded = false,
        ErrorMessage = message
    };
}
