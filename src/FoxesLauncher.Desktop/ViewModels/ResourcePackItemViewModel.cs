using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>「资源包」页列表中的一项：展示资源包信息，并提供启用/禁用与删除二次确认命令。</summary>
public sealed partial class ResourcePackItemViewModel : ObservableObject
{
    public ResourcePackItemViewModel(
        ResourcePackInfo info,
        Func<ResourcePackItemViewModel, Task> toggle,
        Func<ResourcePackItemViewModel, Task> requestDelete,
        Func<ResourcePackItemViewModel, Task> confirmDelete,
        Action<ResourcePackItemViewModel> cancelDelete)
    {
        ArgumentNullException.ThrowIfNull(info);
        Name = info.Name;
        DisplayName = info.DisplayName;
        Kind = info.Kind;
        SizeBytes = info.SizeBytes;
        IsEnabled = info.IsEnabled;
        ToggleCommand = new AsyncRelayCommand(() => toggle(this), () => !IsBusy);
        RequestDeleteCommand = new AsyncRelayCommand(() => requestDelete(this), () => !IsBusy && !IsConfirmingDelete);
        ConfirmDeleteCommand = new AsyncRelayCommand(() => confirmDelete(this), () => !IsBusy && IsConfirmingDelete);
        CancelDeleteCommand = new RelayCommand(() => cancelDelete(this), () => !IsBusy && IsConfirmingDelete);
    }

    public string Name { get; }

    public string DisplayName { get; }

    public ResourcePackKind Kind { get; }

    public long SizeBytes { get; }

    public IAsyncRelayCommand ToggleCommand { get; }

    public IAsyncRelayCommand RequestDeleteCommand { get; }

    public IAsyncRelayCommand ConfirmDeleteCommand { get; }

    public IRelayCommand CancelDeleteCommand { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLabel))]
    [NotifyPropertyChangedFor(nameof(ToggleButtonText))]
    [NotifyPropertyChangedFor(nameof(DetailLabel))]
    public partial bool IsEnabled { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RequestDeleteCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmDeleteCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelDeleteCommand))]
    public partial bool IsConfirmingDelete { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestDeleteCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmDeleteCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelDeleteCommand))]
    public partial bool IsBusy { get; set; }

    public string KindLabel => Kind == ResourcePackKind.Folder ? "文件夹" : "ZIP";

    public string StatusLabel => IsEnabled ? "已启用" : "未启用";

    public string ToggleButtonText => IsEnabled ? "禁用" : "启用";

    public string DetailLabel => $"{StatusLabel} · {KindLabel} · {FormatSize(SizeBytes)} · {Name}";

    public string ConfirmDeleteLabel => Kind == ResourcePackKind.Folder ? "确认删除文件夹" : "确认删除";

    public string DeleteHint => Kind == ResourcePackKind.Folder
        ? "将删除该文件夹及其中的所有文件，并从 options.txt 移除其条目，无法恢复。"
        : "将删除该 zip 文件，并从 options.txt 移除其条目，无法恢复。";

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1024 * 1024 => $"{bytes / 1024d / 1024d:F1} MB",
        >= 1024 => $"{bytes / 1024d:F0} KB",
        _ => $"{bytes} B"
    };
}
