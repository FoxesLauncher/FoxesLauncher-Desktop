using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>安装页版本列表中的一行：远程版本与本地是否已安装。</summary>
public sealed class RemoteVersionOptionViewModel
{
    public RemoteVersionOptionViewModel(RemoteVersion version, bool isInstalled)
    {
        Version = version;
        IsInstalled = isInstalled;
    }

    public RemoteVersion Version { get; }

    public string Id => Version.Id;

    public bool IsInstalled { get; }

    public string TypeLabel => VersionPresentation.RemoteTypeLabel(Version.Type);

    public string ReleaseDateLabel => Version.ReleaseTime == default
        ? "发布日期未知"
        : Version.ReleaseTime.ToLocalTime().ToString("yyyy-MM-dd");

    public string BadgeLabel => Version.IsLatestRelease
        ? "最新正式版"
        : Version.IsLatestSnapshot
            ? "最新快照"
            : string.Empty;

    public bool HasBadge => BadgeLabel.Length > 0;

    public string RowMeta => $"{TypeLabel} · {ReleaseDateLabel}";

    public override string ToString() => Id;
}
