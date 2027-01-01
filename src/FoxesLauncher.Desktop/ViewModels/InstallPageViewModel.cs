using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using FoxesLauncher.Core.Settings;
using FoxesLauncher.Desktop.Services;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>
/// “安装版本”页：列出远程版本清单，按当前游戏目录与下载源安装原版版本，并显示进度。
/// 只负责原版安装；加载器安装与资源管理在后续阶段。
/// </summary>
public sealed partial class InstallPageViewModel : PageViewModelBase
{
    private readonly IGameInstallService _installService;
    private readonly IGameLauncher _launcher;
    private readonly ISettingsService _settingsService;
    private readonly INavigationService _navigation;
    private readonly ILogger<InstallPageViewModel> _logger;

    private LauncherSettings _settings = LauncherSettings.CreateDefault(string.Empty);
    private IReadOnlyList<RemoteVersion> _allVersions = [];
    private readonly object _progressGate = new();
    private HashSet<string> _installedVersionIds = new(StringComparer.OrdinalIgnoreCase);
    private int _installSessionId;
    private bool _acceptInstallProgress;

    public InstallPageViewModel(
        IGameInstallService installService,
        IGameLauncher launcher,
        ISettingsService settingsService,
        INavigationService navigation,
        ILogger<InstallPageViewModel> logger)
        : base(PageKeys.Install)
    {
        _installService = installService;
        _launcher = launcher;
        _settingsService = settingsService;
        _navigation = navigation;
        _logger = logger;
    }

    public ObservableCollection<RemoteVersionOptionViewModel> Versions { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    public partial bool IsInstalling { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial bool IsGameDirectoryValid { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedVersionSummary))]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial RemoteVersionOptionViewModel? SelectedVersion { get; set; }

    [ObservableProperty]
    public partial string GameDirectory { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DownloadSourceLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowAllTypes { get; set; }

    [ObservableProperty]
    public partial bool HasVersions { get; set; }

    [ObservableProperty]
    public partial bool ShowEmptyState { get; set; }

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CountLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasStatus { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    [ObservableProperty]
    public partial bool StatusIsSuccess { get; set; }

    [ObservableProperty]
    public partial bool ShowInstallProgress { get; set; }

    [ObservableProperty]
    public partial double InstallProgressPercent { get; set; }

    [ObservableProperty]
    public partial string InstallProgressMessage { get; set; } = string.Empty;

    public string SelectedVersionSummary => SelectedVersion is null
        ? "请选择一个要安装的版本。"
        : SelectedVersion.IsInstalled
            ? $"{SelectedVersion.Id} · 已安装，可回到首页启动"
            : $"{SelectedVersion.Id} · {SelectedVersion.RowMeta}";

    public string InstallButtonText => IsInstalling
        ? "正在安装…"
        : SelectedVersion is { IsInstalled: true }
            ? "已安装"
            : "安装所选版本";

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
    private void OpenHome()
    {
        _navigation.NavigateTo(PageKeys.Home);
    }

    private bool CanInstall() =>
        !IsLoading &&
        !IsInstalling &&
        IsGameDirectoryValid &&
        SelectedVersion is { IsInstalled: false };

    private async Task LoadAsync()
    {
        if (IsLoading || IsInstalling)
            return;

        IsLoading = true;
        HasError = false;
        ErrorMessage = string.Empty;

        try
        {
            _settings = await _settingsService.LoadAsync();
            GameDirectory = _settings.GameDirectory;
            DownloadSourceLabel = _settings.DownloadSource == DownloadSource.Bmclapi ? "BMCLAPI 镜像" : "Mojang 官方源";
            IsGameDirectoryValid = !string.IsNullOrWhiteSpace(GameDirectory) && Path.IsPathFullyQualified(GameDirectory);

            _installedVersionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (IsGameDirectoryValid)
            {
                try
                {
                    var installed = await _launcher.GetInstalledVersionsAsync(GameDirectory);
                    foreach (var version in installed)
                        _installedVersionIds.Add(version.Id);
                }
                catch (Exception exception)
                {
                    // 读取已安装版本失败不影响浏览远程版本；安装时仍会由后端校验目录。
                    _logger.LogWarning(
                        "读取已安装版本失败：{ExceptionType}: {ExceptionMessage}",
                        exception.GetType().Name,
                        SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
                }
            }

            _allVersions = await _installService.GetAvailableVersionsAsync(_settings.DownloadSource);
            ApplyFilter(selectDefault: true);
            HasStatus = false;
            StatusMessage = string.Empty;

            if (!IsGameDirectoryValid)
                SetStatus("请先在设置中填写有效的游戏目录，再安装版本。", InstallStatusTone.Error);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(
                "获取可安装版本失败：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            _allVersions = [];
            Versions.Clear();
            HasVersions = false;
            ShowEmptyState = false;
            HasError = true;
            ErrorMessage = "获取可安装版本失败：" + safeError + " 请检查网络，或在设置中切换下载源后重试。";
            CountLabel = string.Empty;
            SelectedVersion = null;
        }
        finally
        {
            IsLoading = false;
            if (!HasError)
                ShowEmptyState = Versions.Count == 0;
        }
    }

    private void ApplyFilter(bool selectDefault = false)
    {
        var previousId = SelectedVersion?.Id;
        var query = FilterText.Trim();

        IEnumerable<RemoteVersion> filtered = _allVersions;
        if (!ShowAllTypes)
            filtered = filtered.Where(version => string.Equals(version.Type, "release", StringComparison.OrdinalIgnoreCase));
        if (query.Length > 0)
            filtered = filtered.Where(version => version.Id.Contains(query, StringComparison.OrdinalIgnoreCase));

        var matches = filtered.ToList();
        Versions.Clear();
        foreach (var version in matches)
            Versions.Add(new RemoteVersionOptionViewModel(version, _installedVersionIds.Contains(version.Id)));

        HasVersions = Versions.Count > 0;
        ShowEmptyState = Versions.Count == 0 && !IsLoading;
        CountLabel = Versions.Count == 0 ? "没有匹配的版本" : $"共 {Versions.Count} 个版本";

        SelectedVersion = selectDefault
            ? Versions.FirstOrDefault(version => version.Version.IsLatestRelease) ?? Versions.FirstOrDefault()
            : Versions.FirstOrDefault(version => version.Id == previousId) ?? Versions.FirstOrDefault();
    }

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private async Task InstallAsync()
    {
        var selected = SelectedVersion;
        if (selected is null || selected.IsInstalled || IsInstalling || !IsGameDirectoryValid)
            return;

        IsInstalling = true;
        ShowInstallProgress = true;
        InstallProgressPercent = 0;
        InstallProgressMessage = "正在准备安装…";
        HasStatus = false;
        StatusMessage = string.Empty;

        // 进度回调可能晚于安装完成到达（Progress<T> 异步投递，甚至与完成代码并发）；
        // 用会话编号 + 锁过滤过期进度，避免完成后的“安装完成 / 100%”被迟到的进度覆盖。
        int installSessionId;
        lock (_progressGate)
        {
            installSessionId = ++_installSessionId;
            _acceptInstallProgress = true;
        }

        var progress = new Progress<InstallProgress>(entry =>
        {
            lock (_progressGate)
            {
                if (installSessionId != _installSessionId || !_acceptInstallProgress || !IsInstalling)
                    return;

                InstallProgressPercent = Math.Clamp(entry.Fraction * 100, 0, 100);
                InstallProgressMessage = entry.Message;
            }
        });

        try
        {
            var result = await _installService.InstallVersionAsync(
                new InstallVersionRequest
                {
                    GameDirectory = _settings.GameDirectory,
                    VersionId = selected.Id,
                    DownloadSource = _settings.DownloadSource
                },
                progress);
            lock (_progressGate)
            {
                _acceptInstallProgress = false;
            }

            if (!result.Succeeded)
            {
                InstallProgressMessage = "安装未完成";
                SetStatus("安装失败：" + (result.ErrorMessage ?? "未知错误。"), InstallStatusTone.Error);
                _logger.LogWarning(
                    "安装版本 {VersionId} 失败：{ErrorMessage}",
                    selected.Id,
                    SensitiveDataRedactor.RedactAndTruncate(result.ErrorMessage ?? string.Empty, 300));
                return;
            }

            InstallProgressPercent = 100;
            InstallProgressMessage = "安装完成";
            _installedVersionIds.Add(string.IsNullOrWhiteSpace(result.VersionId) ? selected.Id : result.VersionId);
            ApplyFilter();
            SetStatus(
                $"已安装 {selected.Id}：新增 {result.DownloadedFiles} 个文件，跳过 {result.SkippedFiles} 个已有文件。可回到首页启动。",
                InstallStatusTone.Success);
            _logger.LogInformation(
                "已安装版本 {VersionId}：新增 {DownloadedFiles} 个文件，跳过 {SkippedFiles} 个文件",
                selected.Id,
                result.DownloadedFiles,
                result.SkippedFiles);
        }
        catch (OperationCanceledException)
        {
            InstallProgressMessage = "安装已取消";
            SetStatus("安装已取消。", InstallStatusTone.Error);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(
                "安装版本时出现未处理的异常：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            InstallProgressMessage = "安装未完成";
            SetStatus("安装失败：" + safeError, InstallStatusTone.Error);
        }
        finally
        {
            lock (_progressGate)
            {
                _acceptInstallProgress = false;
            }

            IsInstalling = false;
            InstallCommand.NotifyCanExecuteChanged();
        }
    }

    partial void OnFilterTextChanged(string value)
    {
        if (!IsLoading)
            ApplyFilter();
    }

    partial void OnShowAllTypesChanged(bool value)
    {
        if (!IsLoading)
            ApplyFilter();
    }

    private void SetStatus(string message, InstallStatusTone tone)
    {
        StatusMessage = SensitiveDataRedactor.RedactAndTruncate(message, 600);
        HasStatus = true;
        StatusIsError = tone == InstallStatusTone.Error;
        StatusIsSuccess = tone == InstallStatusTone.Success;
    }

    private enum InstallStatusTone
    {
        Error,
        Success
    }
}
