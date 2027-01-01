namespace FoxesLauncher.Core.Models;

/// <summary>版本清单（Mojang version_manifest）中可以安装的版本。</summary>
public sealed record RemoteVersion
{
    public required string Id { get; init; }

    /// <summary>清单中的类型：release、snapshot、old_beta、old_alpha 等。</summary>
    public required string Type { get; init; }

    public DateTimeOffset ReleaseTime { get; init; }

    public bool IsLatestRelease { get; init; }

    public bool IsLatestSnapshot { get; init; }
}
