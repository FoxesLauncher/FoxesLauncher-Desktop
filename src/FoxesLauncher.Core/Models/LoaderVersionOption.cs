namespace FoxesLauncher.Core.Models;

/// <summary>某个 Minecraft 版本可安装的加载器版本。</summary>
public sealed record LoaderVersionOption
{
    public required string Version { get; init; }

    public bool IsStable { get; init; }

    public required string MinecraftVersion { get; init; }

    public GameLoaderKind Loader { get; init; } = GameLoaderKind.Fabric;
}
