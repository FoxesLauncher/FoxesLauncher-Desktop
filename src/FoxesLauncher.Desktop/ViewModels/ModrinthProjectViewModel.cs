using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>Modrinth 搜索结果中的一项：展示 mod 摘要，并提供“安装最新版”命令。</summary>
public sealed partial class ModrinthProjectViewModel : ObservableObject
{
    private readonly Func<ModrinthProjectViewModel, Task> _install;

    public ModrinthProjectViewModel(ModProjectSummary project, Func<ModrinthProjectViewModel, Task> install)
    {
        ArgumentNullException.ThrowIfNull(project);
        _install = install;
        ProjectId = project.ProjectId;
        Title = project.Title;
        Description = string.IsNullOrWhiteSpace(project.Description) ? "（没有简介）" : project.Description;
        MetaLabel = BuildMetaLabel(project);
        InstallCommand = new AsyncRelayCommand(ExecuteInstallAsync, () => !IsInstalling && !IsInstalled);
    }

    public string ProjectId { get; }

    public string Title { get; }

    public string Description { get; }

    /// <summary>例如“作者 jellysquid3 · 272,930,085 次下载”。</summary>
    public string MetaLabel { get; }

    public IAsyncRelayCommand InstallCommand { get; }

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

    private static string BuildMetaLabel(ModProjectSummary project)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(project.Author))
            parts.Add("作者 " + project.Author);
        parts.Add($"{project.Downloads:N0} 次下载");
        return string.Join(" · ", parts);
    }
}
