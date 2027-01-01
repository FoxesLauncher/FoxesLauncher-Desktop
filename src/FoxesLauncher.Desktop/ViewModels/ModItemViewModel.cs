using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>首页 mod 管理面板中的一行（启用/禁用、删除二次确认）。</summary>
public sealed partial class ModItemViewModel : ObservableObject
{
    public ModItemViewModel(
        ModFileInfo info,
        Func<ModItemViewModel, Task> toggle,
        Func<ModItemViewModel, Task> requestDelete,
        Func<ModItemViewModel, Task> confirmDelete,
        Action<ModItemViewModel> cancelDelete)
    {
        FileName = info.FileName;
        DisplayName = info.DisplayName;
        IsEnabled = info.IsEnabled;
        SizeBytes = info.SizeBytes;
        ToggleCommand = new AsyncRelayCommand(() => toggle(this));
        RequestDeleteCommand = new AsyncRelayCommand(() => requestDelete(this));
        ConfirmDeleteCommand = new AsyncRelayCommand(() => confirmDelete(this));
        CancelDeleteCommand = new RelayCommand(() => cancelDelete(this));
    }

    public string DisplayName { get; }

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
    public partial bool IsConfirmingDelete { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DetailLabel))]
    public partial string FileName { get; set; }

    public string StatusLabel => IsEnabled ? "已启用" : "已禁用";

    public string ToggleButtonText => IsEnabled ? "禁用" : "启用";

    public string DetailLabel => $"{StatusLabel} · {FormatSize(SizeBytes)} · {FileName}";

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1024 * 1024 => $"{bytes / 1024d / 1024d:F1} MB",
        >= 1024 => $"{bytes / 1024d:F0} KB",
        _ => $"{bytes} B"
    };
}
