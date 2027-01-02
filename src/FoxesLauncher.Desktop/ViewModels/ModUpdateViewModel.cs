using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>一个已安装 mod 的可用 Modrinth 更新，并提供“更新”命令。</summary>
public sealed partial class ModUpdateViewModel : ObservableObject
{
    private readonly Func<ModUpdateViewModel, Task> _update;

    public ModUpdateViewModel(ModUpdateInfo update, Func<ModUpdateViewModel, Task> updateAsync)
    {
        ArgumentNullException.ThrowIfNull(update);
        _update = updateAsync;
        ProjectId = update.ProjectId;
        Title = update.ProjectTitle;
        CurrentFileName = update.CurrentFileName;
        CurrentSha1 = update.CurrentSha1;
        LatestVersionNumber = update.LatestVersionNumber;
        LatestFileName = update.LatestFileName;
        LatestFileSha1 = update.LatestFileSha1;
        ChangeLabel = $"当前 {update.CurrentFileName} → 最新 {update.LatestVersionNumber}（{update.LatestFileName}）";
        UpdateCommand = new AsyncRelayCommand(ExecuteUpdateAsync, () => !IsUpdating && !IsUpdated);
    }

    public string ProjectId { get; }

    public string Title { get; }

    public string CurrentFileName { get; }

    public string CurrentSha1 { get; }

    public string LatestVersionNumber { get; }

    public string LatestFileName { get; }

    public string LatestFileSha1 { get; }

    /// <summary>例如“当前 sodium-fabric-0.7.2+mc1.21.8.jar → 最新 mc1.21.8-0.7.3-fabric（sodium-fabric-0.7.3+mc1.21.8.jar）”。</summary>
    public string ChangeLabel { get; }

    public IAsyncRelayCommand UpdateCommand { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateButtonText))]
    [NotifyCanExecuteChangedFor(nameof(UpdateCommand))]
    public partial bool IsUpdating { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateButtonText))]
    [NotifyCanExecuteChangedFor(nameof(UpdateCommand))]
    public partial bool IsUpdated { get; set; }

    public string UpdateButtonText => IsUpdating ? "正在更新…" : IsUpdated ? "已更新" : "更新";

    private Task ExecuteUpdateAsync() => _update(this);
}
