using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>「游戏版本」页回收站列表中的一项：展示条目信息，并提供恢复与永久删除（二次确认）命令。</summary>
public sealed partial class TrashEntryViewModel : ObservableObject
{
    public TrashEntryViewModel(
        TrashEntryInfo info,
        Func<TrashEntryViewModel, Task> restore,
        Func<TrashEntryViewModel, Task> requestDelete,
        Func<TrashEntryViewModel, Task> confirmDelete,
        Action<TrashEntryViewModel> cancelDelete)
    {
        ArgumentNullException.ThrowIfNull(info);
        EntryName = info.EntryName;
        VersionId = info.VersionId;
        SizeBytes = info.SizeBytes;
        TrashedAt = info.TrashedAt;
        DetailLabel = $"{FormatSize(info.SizeBytes)} · {info.TrashedAt.ToLocalTime():yyyy-MM-dd HH:mm} · {info.EntryName}";
        RestoreCommand = new AsyncRelayCommand(() => restore(this), () => !IsBusy);
        RequestDeleteCommand = new AsyncRelayCommand(() => requestDelete(this), () => !IsBusy && !IsConfirmingDelete);
        ConfirmDeleteCommand = new AsyncRelayCommand(() => confirmDelete(this), () => !IsBusy && IsConfirmingDelete);
        CancelDeleteCommand = new RelayCommand(() => cancelDelete(this), () => !IsBusy && IsConfirmingDelete);
    }

    public string EntryName { get; }

    public string VersionId { get; }

    public long SizeBytes { get; }

    public DateTimeOffset TrashedAt { get; }

    public string Title => $"版本 {VersionId}";

    public string DetailLabel { get; }

    public IAsyncRelayCommand RestoreCommand { get; }

    public IAsyncRelayCommand RequestDeleteCommand { get; }

    public IAsyncRelayCommand ConfirmDeleteCommand { get; }

    public IRelayCommand CancelDeleteCommand { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestDeleteCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmDeleteCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelDeleteCommand))]
    [NotifyPropertyChangedFor(nameof(RestoreButtonText))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RequestDeleteCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmDeleteCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelDeleteCommand))]
    public partial bool IsConfirmingDelete { get; set; }

    public string RestoreButtonText => IsBusy ? "正在恢复…" : "恢复";

    public string ConfirmDeleteLabel => "确认永久删除";

    public string DeleteHint => $"将永久删除回收站条目 {EntryName}（版本 {VersionId} 的所有文件），无法恢复；不会删除已安装的版本。";

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1024 * 1024 * 1024 => $"{bytes / 1024d / 1024d / 1024d:F1} GB",
        >= 1024 * 1024 => $"{bytes / 1024d / 1024d:F1} MB",
        >= 1024 => $"{bytes / 1024d:F0} KB",
        _ => $"{bytes} B"
    };
}
