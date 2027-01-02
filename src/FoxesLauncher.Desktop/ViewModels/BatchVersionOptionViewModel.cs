using CommunityToolkit.Mvvm.ComponentModel;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>「游戏版本」页批量操作列表中的一项：包装版本展示信息并维护勾选状态；损坏版本不可勾选。</summary>
public sealed partial class BatchVersionOptionViewModel : ObservableObject
{
    private readonly Action _selectionChanged;

    public BatchVersionOptionViewModel(VersionOptionViewModel version, Action selectionChanged)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(selectionChanged);
        Version = version;
        _selectionChanged = selectionChanged;
    }

    public VersionOptionViewModel Version { get; }

    public string Id => Version.Id;

    public string Name => Version.Name;

    public bool IsBroken => Version.IsBroken;

    /// <summary>损坏的版本不能批量备份或移到回收站（与首页删除的校验一致）。</summary>
    public bool IsSelectable => !IsBroken;

    public string DetailLabel => IsBroken
        ? $"已损坏：{Version.BrokenReasonLabel}"
        : $"{Version.ChoiceTag} · {Version.MinecraftLabel}";

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>批量操作执行中由页面关闭勾选，避免操作期间改选造成结果与选择不一致。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCheckBoxEnabled))]
    public partial bool IsSelectionEnabled { get; set; } = true;

    public bool IsCheckBoxEnabled => IsSelectable && IsSelectionEnabled;

    partial void OnIsSelectedChanged(bool value) => _selectionChanged();
}
