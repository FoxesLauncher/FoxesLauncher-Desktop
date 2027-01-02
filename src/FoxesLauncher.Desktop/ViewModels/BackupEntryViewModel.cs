using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>「游戏版本」页备份列表中的一项：展示备份文件信息，并提供恢复命令。</summary>
public sealed partial class BackupEntryViewModel : ObservableObject
{
    private readonly Func<BackupEntryViewModel, Task> _restore;

    public BackupEntryViewModel(InstanceBackupInfo info, Func<BackupEntryViewModel, Task> restore)
    {
        ArgumentNullException.ThrowIfNull(info);
        _restore = restore;
        FilePath = info.FilePath;
        FileName = info.FileName;
        DetailLabel = $"{FormatSize(info.SizeBytes)} · {info.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm} · {info.FileName}";
        RestoreCommand = new AsyncRelayCommand(ExecuteRestoreAsync, () => !IsRestoring);
    }

    public string FilePath { get; }

    public string FileName { get; }

    /// <summary>例如“5.0 MB · 2027-01-02 12:00 · 1.21.8-fabric-0.20.1-20270102-120000.zip”。</summary>
    public string DetailLabel { get; }

    public IAsyncRelayCommand RestoreCommand { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RestoreButtonText))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    public partial bool IsRestoring { get; set; }

    public string RestoreButtonText => IsRestoring ? "正在恢复…" : "恢复";

    private Task ExecuteRestoreAsync() => _restore(this);

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1024L * 1024 * 1024 => $"{bytes / 1024d / 1024d / 1024d:F1} GB",
        >= 1024 * 1024 => $"{bytes / 1024d / 1024d:F1} MB",
        >= 1024 => $"{bytes / 1024d:F0} KB",
        _ => $"{bytes} B"
    };
}
