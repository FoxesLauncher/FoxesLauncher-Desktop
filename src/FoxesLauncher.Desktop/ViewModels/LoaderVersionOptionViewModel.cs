using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>安装页 Fabric 加载器下拉框的选项。</summary>
public sealed class LoaderVersionOptionViewModel
{
    public LoaderVersionOptionViewModel(LoaderVersionOption option)
    {
        Option = option;
    }

    public LoaderVersionOption Option { get; }

    public string Version => Option.Version;

    public string DisplayLabel => Option.IsStable ? $"{Option.Version}（稳定版）" : Option.Version;

    // 让 ComboBox 的 UI Automation 名称可读。
    public override string ToString() => DisplayLabel;
}
