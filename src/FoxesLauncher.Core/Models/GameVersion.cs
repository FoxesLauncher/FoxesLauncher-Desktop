namespace FoxesLauncher.Core.Models;

/// <summary>
/// 一个已安装的 Minecraft 版本（可能带有加载器）。
/// </summary>
public sealed record GameVersion
{
    /// <summary>版本目录名，也是启动时传给启动核心的版本 ID。</summary>
    public required string Id { get; init; }

    /// <summary>用于界面展示的名称。</summary>
    public required string Name { get; init; }

    /// <summary>对应的原版 Minecraft 版本号，例如 1.20.1。</summary>
    public required string MinecraftVersion { get; init; }

    /// <summary>识别出的加载器类型。</summary>
    public GameLoaderKind Loader { get; init; } = GameLoaderKind.Vanilla;

    /// <summary>版本清单要求的 Java 主版本；未知时为 <see langword="null"/>。</summary>
    public int? RequiredJavaMajor { get; init; }

    /// <summary>版本 JSON 是否损坏或缺失。</summary>
    public bool IsBroken { get; init; }

    /// <summary>版本损坏时的原因描述。</summary>
    public string? BrokenReason { get; init; }
}
