using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Desktop.Services;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>
/// “游戏版本”页：扫描当前游戏目录中由 ProjBobcat 能识别到的版本，并展示加载器、Java 要求与损坏原因。
/// </summary>
public sealed partial class VersionsPageViewModel : PageViewModelBase
{
    private readonly IGameLauncher _launcher;
    private readonly ISettingsService _settingsService;
    private readonly INavigationService _navigation;
    private readonly ILogger<VersionsPageViewModel> _logger;

    public VersionsPageViewModel(
        IGameLauncher launcher,
        ISettingsService settingsService,
        INavigationService navigation,
        ILogger<VersionsPageViewModel> logger)
        : base(PageKeys.Versions)
    {
        _launcher = launcher;
        _settingsService = settingsService;
        _navigation = navigation;
        _logger = logger;
    }

    public ObservableCollection<VersionOptionViewModel> Versions { get; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool HasVersions { get; set; }

    [ObservableProperty]
    public partial bool ShowEmptyState { get; set; }

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string GameDirectory { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CountLabel { get; set; } = string.Empty;

    public override Task OnNavigatedToAsync() => LoadAsync();

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await LoadAsync();
    }

    [RelayCommand]
    private void OpenSettings()
    {
        _navigation.NavigateTo(PageKeys.Settings);
    }

    [RelayCommand]
    private void OpenInstall()
    {
        _navigation.NavigateTo(PageKeys.Install);
    }

    private async Task LoadAsync()
    {
        if (IsLoading)
            return;

        IsLoading = true;
        HasError = false;
        ErrorMessage = string.Empty;
        ShowEmptyState = false;
        HasVersions = false;
        CountLabel = string.Empty;

        try
        {
            var settings = await _settingsService.LoadAsync();
            GameDirectory = settings.GameDirectory;

            if (string.IsNullOrWhiteSpace(GameDirectory) || !Path.IsPathFullyQualified(GameDirectory))
            {
                ErrorMessage = "游戏目录尚未设置为有效的绝对路径。请前往设置填写 .minecraft 目录后再回来扫描。";
                HasError = true;
                Versions.Clear();
                HasVersions = false;
                CountLabel = string.Empty;
                return;
            }

            var versions = await _launcher.GetInstalledVersionsAsync(GameDirectory);
            var mapped = versions.Select(version => new VersionOptionViewModel(version)).ToList();

            Versions.Clear();
            foreach (var version in mapped)
                Versions.Add(version);

            HasVersions = mapped.Count > 0;
            ShowEmptyState = mapped.Count == 0;
            CountLabel = mapped.Count == 0 ? "暂无版本" : $"共 {mapped.Count} 个版本";
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "扫描游戏版本失败");
            Versions.Clear();
            HasVersions = false;
            CountLabel = string.Empty;
            HasError = true;
            ErrorMessage = "扫描游戏版本失败：" + exception.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }
}
