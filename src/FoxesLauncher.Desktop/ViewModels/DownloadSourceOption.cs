using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>设置页“下载源”下拉框的选项。</summary>
public sealed record DownloadSourceOption(DownloadSource Mode, string Label, string Description)
{
    // 让 ComboBox 的 UI Automation 名称显示友好的中文标签。
    public override string ToString() => Label;
}
