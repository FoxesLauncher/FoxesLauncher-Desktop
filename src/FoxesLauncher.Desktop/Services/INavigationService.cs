namespace FoxesLauncher.Desktop.Services;

/// <summary>页面键，供导航服务与侧边栏共享。</summary>
public static class PageKeys
{
    public const string Home = "home";
    public const string Versions = "versions";
    public const string Install = "install";
    public const string ResourcePacks = "resourcepacks";
    public const string Settings = "settings";
}

/// <summary>
/// 页面之间的弱耦合导航入口。页面只负责发出请求，由 MainWindowViewModel 决定如何切换。
/// </summary>
public interface INavigationService
{
    /// <summary>页面请求切换时触发，由主窗口视图模型消费。</summary>
    event EventHandler<string>? NavigationRequested;

    void NavigateTo(string pageKey);
}

public sealed class NavigationService : INavigationService
{
    public event EventHandler<string>? NavigationRequested;

    public void NavigateTo(string pageKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageKey);
        NavigationRequested?.Invoke(this, pageKey);
    }
}
