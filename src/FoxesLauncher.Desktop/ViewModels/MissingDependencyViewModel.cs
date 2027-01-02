using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>首页 Mod 管理面板中的一个缺失必需依赖：展示被谁声明与固定版本，并提供补装命令。</summary>
public sealed partial class MissingDependencyViewModel : ObservableObject
{
    private readonly Func<MissingDependencyViewModel, Task> _install;

    public MissingDependencyViewModel(ModMissingDependency dependency, Func<MissingDependencyViewModel, Task> install)
    {
        ArgumentNullException.ThrowIfNull(dependency);
        _install = install;
        ProjectId = dependency.ProjectId;
        Title = dependency.ProjectTitle;
        PinnedVersionId = dependency.PinnedVersionId;
        RequiredByLabel = BuildRequiredByLabel(dependency);
        InstallCommand = new AsyncRelayCommand(ExecuteInstallAsync, () => !IsInstalling && !IsInstalled);
    }

    public string ProjectId { get; }

    public string Title { get; }

    public string? PinnedVersionId { get; }

    /// <summary>例如“被 iris-fabric-1.9.6+mc1.21.8.jar 依赖（固定版本 pJRT8Zxt）”。</summary>
    public string RequiredByLabel { get; }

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

    private static string BuildRequiredByLabel(ModMissingDependency dependency)
    {
        var requiredBy = dependency.RequiredByFiles.Count == 0
            ? "未知 mod"
            : string.Join("、", dependency.RequiredByFiles);
        var label = $"被 {requiredBy} 依赖";
        if (!string.IsNullOrWhiteSpace(dependency.PinnedVersionId))
            label += $"（固定版本 {dependency.PinnedVersionId}）";
        return label;
    }
}
