using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>设置页“版本隔离”下拉框的选项。</summary>
public sealed record VersionIsolationOption(VersionIsolationMode Mode, string Label, string Description)
{
    // 让 ComboBox 的 UI Automation 名称显示友好的中文标签，而不是 record 的默认 ToString。
    public override string ToString() => Label;
}
