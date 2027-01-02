using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using FoxesLauncher.Desktop.Services;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>
/// 主窗口：持有侧边栏导航与当前页面，并响应页面发出的导航请求。
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private static readonly string HomeIconPath =
        "M15 21v-8a1 1 0 0 0-1-1h-4a1 1 0 0 0-1 1v8 " +
        "M3 10a2 2 0 0 1 .709-1.528l7-5.999a2 2 0 0 1 2.582 0l7 5.999A2 2 0 0 1 21 10v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z";

    private static readonly string LayersIconPath =
        "M12.83 2.18a2 2 0 0 0-1.66 0L2.6 6.08a1 1 0 0 0 0 1.83l8.58 3.91a2 2 0 0 0 1.66 0l8.58-3.9a1 1 0 0 0 0-1.83z " +
        "M2 12a1 1 0 0 0 .58.91l8.6 3.91a2 2 0 0 0 1.65 0l8.58-3.9A1 1 0 0 0 22 12 " +
        "M2 17a1 1 0 0 0 .58.91l8.6 3.91a2 2 0 0 0 1.65 0l8.58-3.9A1 1 0 0 0 22 17";

    private static readonly string DownloadIconPath =
        "M12 15V3 M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M7 10l5 5 5-5";

    private static readonly string ResourcePacksIconPath =
        "M3 5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z " +
        "M3 16l5-5 4 4 3-3 6 6 M15 7h.01";

    private static readonly string SettingsIconPath =
        "M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.39a2 2 0 0 0-.73-2.73l-.15-.08a2 2 0 0 1-1-1.74v-.5a2 2 0 0 1 1-1.74l.15-.09a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2z " +
        "M9 12a3 3 0 1 0 6 0 3 3 0 1 0-6 0";

    private readonly INavigationService _navigationService;
    private readonly ILogger<MainWindowViewModel> _logger;
    private bool _initialized;

    public MainWindowViewModel(
        HomePageViewModel homePage,
        VersionsPageViewModel versionsPage,
        InstallPageViewModel installPage,
        ResourcePacksPageViewModel resourcePacksPage,
        SettingsPageViewModel settingsPage,
        INavigationService navigationService,
        ILogger<MainWindowViewModel> logger)
    {
        _navigationService = navigationService;
        _logger = logger;

        NavigationItems =
        [
            new NavigationItemViewModel("首页", HomeIconPath, homePage),
            new NavigationItemViewModel("游戏版本", LayersIconPath, versionsPage),
            new NavigationItemViewModel("安装版本", DownloadIconPath, installPage),
            new NavigationItemViewModel("资源包", ResourcePacksIconPath, resourcePacksPage),
            new NavigationItemViewModel("设置", SettingsIconPath, settingsPage)
        ];

        SelectedNavigationItem = NavigationItems[0];
        CurrentPage = SelectedNavigationItem.Page;

        _navigationService.NavigationRequested += OnNavigationRequested;
    }

    public IReadOnlyList<NavigationItemViewModel> NavigationItems { get; }

    [ObservableProperty]
    public partial NavigationItemViewModel? SelectedNavigationItem { get; set; }

    [ObservableProperty]
    public partial PageViewModelBase? CurrentPage { get; set; }

    public string VersionLabel => AppInfo.VersionLabel;

    public string FrameworkLabel => AppInfo.FrameworkLabel;

    /// <summary>在窗口打开后调用，触发首个页面的数据加载。</summary>
    public async Task InitializeAsync()
    {
        if (_initialized)
            return;

        _initialized = true;
        await ActivatePageSafelyAsync(CurrentPage);
    }

    partial void OnSelectedNavigationItemChanged(NavigationItemViewModel? value)
    {
        CurrentPage = value?.Page;

        if (_initialized)
            _ = ActivatePageSafelyAsync(CurrentPage);
    }

    private void OnNavigationRequested(object? sender, string pageKey)
    {
        var target = NavigationItems.FirstOrDefault(item =>
            string.Equals(item.Page.PageKey, pageKey, StringComparison.Ordinal));

        if (target is null)
        {
            _logger.LogWarning("忽略未知页面导航请求：{PageKey}", pageKey);
            return;
        }

        SelectedNavigationItem = target;
    }

    private async Task ActivatePageSafelyAsync(PageViewModelBase? page)
    {
        if (page is null)
            return;

        try
        {
            await page.OnNavigatedToAsync();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "激活页面 {PageKey} 时出现未处理的异常", page.PageKey);
        }
    }

    public void Dispose()
    {
        _navigationService.NavigationRequested -= OnNavigationRequested;
    }
}
