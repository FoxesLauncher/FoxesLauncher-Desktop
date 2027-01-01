namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>侧边栏中的一项。图标以 SVG 路径数据保存，由视图层的转换器解析为 Geometry。</summary>
public sealed class NavigationItemViewModel
{
    public NavigationItemViewModel(string label, string iconData, PageViewModelBase page)
    {
        Label = label;
        IconData = iconData;
        Page = page;
    }

    public string Label { get; }

    public string IconData { get; }

    public PageViewModelBase Page { get; }

    // ListBoxItem 的 UI Automation 名称默认取条目的 ToString()；返回页面标签而不是类型名，方便读屏与自动化测试。
    public override string ToString() => Label;
}
