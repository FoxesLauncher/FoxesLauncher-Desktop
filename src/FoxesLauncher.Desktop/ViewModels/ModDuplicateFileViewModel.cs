using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>重复 mod 组中的一个文件：展示版本信息，并提供带二次确认的删除命令。</summary>
public sealed partial class ModDuplicateFileViewModel : ObservableObject
{
    public ModDuplicateFileViewModel(
        ModDuplicateFile file,
        Func<ModDuplicateFileViewModel, Task> requestDelete,
        Func<ModDuplicateFileViewModel, Task> confirmDelete,
        Action<ModDuplicateFileViewModel> cancelDelete)
    {
        ArgumentNullException.ThrowIfNull(file);
        FileName = file.FileName;
        VersionNumber = string.IsNullOrWhiteSpace(file.VersionNumber) ? "未知版本" : file.VersionNumber;
        TypeLabel = file.VersionType.ToLowerInvariant() switch
        {
            "release" => "正式版",
            "beta" => "测试版",
            "alpha" => "内测版",
            _ => string.IsNullOrWhiteSpace(file.VersionType) ? "未知类型" : file.VersionType
        };
        DetailLabel = BuildDetailLabel(VersionNumber, TypeLabel, file.PublishedAt, FileName);
        RequestDeleteCommand = new AsyncRelayCommand(() => requestDelete(this));
        ConfirmDeleteCommand = new AsyncRelayCommand(() => confirmDelete(this));
        CancelDeleteCommand = new RelayCommand(() => cancelDelete(this));
    }

    public string FileName { get; }

    public string VersionNumber { get; }

    public string TypeLabel { get; }

    /// <summary>例如“mc1.21.8-0.7.2-fabric · 正式版 · 2025-10-10 · sodium-fabric-0.7.2+mc1.21.8.jar”。</summary>
    public string DetailLabel { get; }

    public IAsyncRelayCommand RequestDeleteCommand { get; }

    public IAsyncRelayCommand ConfirmDeleteCommand { get; }

    public IRelayCommand CancelDeleteCommand { get; }

    [ObservableProperty]
    public partial bool IsConfirmingDelete { get; set; }

    private static string BuildDetailLabel(string versionNumber, string typeLabel, DateTimeOffset? publishedAt, string fileName)
    {
        var parts = new List<string> { versionNumber, typeLabel };
        if (publishedAt is { } published)
            parts.Add(published.ToLocalTime().ToString("yyyy-MM-dd"));
        parts.Add(fileName);
        return string.Join(" · ", parts);
    }
}
