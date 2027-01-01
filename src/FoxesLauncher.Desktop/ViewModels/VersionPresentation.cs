using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>版本加载器等枚举的界面文案。</summary>
public static class VersionPresentation
{
    public static string LoaderLabel(GameLoaderKind loader) => loader switch
    {
        GameLoaderKind.Vanilla => "原版",
        GameLoaderKind.Forge => "Forge",
        GameLoaderKind.NeoForge => "NeoForge",
        GameLoaderKind.Fabric => "Fabric",
        GameLoaderKind.Quilt => "Quilt",
        GameLoaderKind.OptiFine => "OptiFine",
        GameLoaderKind.LiteLoader => "LiteLoader",
        _ => "未知"
    };

    /// <summary>版本清单中的版本类型文案。</summary>
    public static string RemoteTypeLabel(string? type) => type?.ToLowerInvariant() switch
    {
        "release" => "正式版",
        "snapshot" => "快照",
        "old_beta" => "旧测试版",
        "old_alpha" => "旧 Alpha",
        _ => string.IsNullOrWhiteSpace(type) ? "未知类型" : type
    };
}
