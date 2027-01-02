using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>Modrinth 搜索结果“历史版本”列表中的一项：展示版本信息，并提供安装该特定版本的命令。</summary>
public sealed partial class ModrinthVersionViewModel : ObservableObject
{
    private readonly Func<ModrinthVersionViewModel, Task> _install;

    public ModrinthVersionViewModel(ModVersionSummary version, Func<ModrinthVersionViewModel, Task> install)
    {
        ArgumentNullException.ThrowIfNull(version);
        _install = install;
        VersionId = version.VersionId;
        VersionNumber = version.VersionNumber;
        FileName = version.FileName;
        TypeLabel = version.VersionType.ToLowerInvariant() switch
        {
            "release" => "正式版",
            "beta" => "测试版",
            "alpha" => "内测版",
            _ => string.IsNullOrWhiteSpace(version.VersionType) ? "未知类型" : version.VersionType
        };
        DetailLabel = BuildDetailLabel(version, TypeLabel);
        InstallCommand = new AsyncRelayCommand(ExecuteInstallAsync, () => !IsInstalling && !IsInstalled);
    }

    public string VersionId { get; }

    public string VersionNumber { get; }

    public string FileName { get; }

    public string TypeLabel { get; }

    /// <summary>例如“正式版 · 1.6 MB · 2025-11-10 · sodium-fabric-0.7.2+mc1.21.8.jar”。</summary>
    public string DetailLabel { get; }

    public IAsyncRelayCommand InstallCommand { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial bool IsInstalling { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial bool IsInstalled { get; set; }

    public string InstallButtonText => IsInstalling ? "正在安装…" : IsInstalled ? "已安装" : "安装";

    private Task ExecuteInstallAsync() => _install(this);

    private static string BuildDetailLabel(ModVersionSummary version, string typeLabel)
    {
        var parts = new List<string> { typeLabel, FormatByteSize(version.FileSizeBytes) };
        if (version.PublishedAt is { } published)
            parts.Add(published.ToLocalTime().ToString("yyyy-MM-dd"));
        parts.Add(version.FileName);
        return string.Join(" · ", parts);
    }

    private static string FormatByteSize(long bytes) => bytes switch
    {
        >= 1024 * 1024 => $"{bytes / 1024d / 1024d:F1} MB",
        >= 1024 => $"{bytes / 1024d:F0} KB",
        _ => $"{bytes} B"
    };
}
