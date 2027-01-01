using CommunityToolkit.Mvvm.ComponentModel;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>
/// 所有页面的基类。OnNavigatedToAsync 由 MainWindowViewModel 在页面被选中时调用。
/// </summary>
public abstract class PageViewModelBase : ObservableObject
{
    protected PageViewModelBase(string pageKey)
    {
        PageKey = pageKey;
    }

    public string PageKey { get; }

    public abstract Task OnNavigatedToAsync();
}
