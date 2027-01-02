using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>首页 Mod 管理面板中的一组重复 mod：同一 Modrinth 项目同时启用了多个版本。</summary>
public sealed partial class ModDuplicateGroupViewModel : ObservableObject
{
    public ModDuplicateGroupViewModel(
        ModDuplicateGroup group,
        Func<ModDuplicateFileViewModel, Task> requestDelete,
        Func<ModDuplicateFileViewModel, Task> confirmDelete,
        Action<ModDuplicateFileViewModel> cancelDelete)
    {
        ArgumentNullException.ThrowIfNull(group);
        ProjectId = group.ProjectId;
        Title = group.ProjectTitle;
        Files = new ObservableCollection<ModDuplicateFileViewModel>(
            group.Files.Select(file => new ModDuplicateFileViewModel(file, requestDelete, confirmDelete, cancelDelete)));
        SummaryLabel = BuildSummaryLabel(Files.Count);
    }

    public string ProjectId { get; }

    public string Title { get; }

    public ObservableCollection<ModDuplicateFileViewModel> Files { get; }

    /// <summary>例如“同时启用 2 个版本”；删除文件后由 HomePageViewModel 调用 <see cref="RefreshSummary"/> 刷新。</summary>
    [ObservableProperty]
    public partial string SummaryLabel { get; set; }

    /// <summary>删除一个文件后按剩余数量刷新摘要。</summary>
    public void RefreshSummary() => SummaryLabel = BuildSummaryLabel(Files.Count);

    private static string BuildSummaryLabel(int count) => count switch
    {
        0 => "已无重复版本",
        1 => "仅保留 1 个版本",
        _ => $"同时启用 {count} 个版本",
    };
}
