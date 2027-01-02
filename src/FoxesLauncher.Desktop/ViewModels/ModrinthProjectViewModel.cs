using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>Modrinth 搜索结果中的一项：展示 mod 摘要，提供“安装最新版”与“历史版本”展开/安装能力。</summary>
public sealed partial class ModrinthProjectViewModel : ObservableObject
{
    private readonly Func<ModrinthProjectViewModel, Task> _install;
    private readonly Func<ModrinthProjectViewModel, Task> _toggleVersions;

    public ModrinthProjectViewModel(
        ModProjectSummary project,
        Func<ModrinthProjectViewModel, Task> install,
        Func<ModrinthProjectViewModel, Task> toggleVersions)
    {
        ArgumentNullException.ThrowIfNull(project);
        _install = install;
        _toggleVersions = toggleVersions;
        ProjectId = project.ProjectId;
        Title = project.Title;
        Description = string.IsNullOrWhiteSpace(project.Description) ? "（没有简介）" : project.Description;
        MetaLabel = BuildMetaLabel(project);
        InstallCommand = new AsyncRelayCommand(ExecuteInstallAsync, () => !IsInstalling && !IsInstalled);
        ToggleVersionsCommand = new AsyncRelayCommand(ExecuteToggleVersionsAsync);
    }

    public string ProjectId { get; }

    public string Title { get; }

    public string Description { get; }

    /// <summary>例如“作者 jellysquid3 · 272,930,085 次下载”。</summary>
    public string MetaLabel { get; }

    public IAsyncRelayCommand InstallCommand { get; }

    /// <summary>展开/收起该 mod 的兼容历史版本列表（加载由首页视图模型完成）。</summary>
    public IAsyncRelayCommand ToggleVersionsCommand { get; }

    public ObservableCollection<ModrinthVersionViewModel> Versions { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleVersionsButtonText))]
    [NotifyPropertyChangedFor(nameof(ShowVersionsEmptyHint))]
    public partial bool IsVersionListOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleVersionsButtonText))]
    [NotifyPropertyChangedFor(nameof(ShowVersionsEmptyHint))]
    public partial bool IsLoadingVersions { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowVersionsEmptyHint))]
    public partial bool HasVersions { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowVersionsEmptyHint))]
    public partial bool HasVersionError { get; set; }

    [ObservableProperty]
    public partial string VersionError { get; set; } = string.Empty;

    public string ToggleVersionsButtonText => IsLoadingVersions ? "读取中…" : IsVersionListOpen ? "收起版本" : "历史版本";

    public bool ShowVersionsEmptyHint => IsVersionListOpen && !IsLoadingVersions && !HasVersions && !HasVersionError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial bool IsInstalling { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial bool IsInstalled { get; set; }

    public string InstallButtonText => IsInstalling ? "正在安装…" : IsInstalled ? "已安装" : "安装最新版";

    private Task ExecuteInstallAsync() => _install(this);

    private Task ExecuteToggleVersionsAsync() => _toggleVersions(this);

    private static string BuildMetaLabel(ModProjectSummary project)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(project.Author))
            parts.Add("作者 " + project.Author);
        parts.Add($"{project.Downloads:N0} 次下载");
        return string.Join(" · ", parts);
    }
}
