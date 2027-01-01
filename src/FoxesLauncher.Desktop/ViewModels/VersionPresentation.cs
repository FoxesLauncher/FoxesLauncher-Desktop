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
}
