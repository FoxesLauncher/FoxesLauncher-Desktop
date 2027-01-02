namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>设置页“下载 Java 运行时”主版本下拉框的选项。</summary>
public sealed record JavaDownloadOption(int Major, string Label, string Description)
{
    // 让 ComboBox 的 UI Automation 名称显示友好的中文标签。
    public override string ToString() => Label;
}
