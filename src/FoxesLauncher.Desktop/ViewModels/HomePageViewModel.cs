using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using FoxesLauncher.Core.Services;
using FoxesLauncher.Core.Settings;
using FoxesLauncher.Desktop.Services;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>
/// 首页：展示本地环境概览，并承载“选择版本 → 离线启动 → 查看日志”的纵向切片。
/// </summary>
public sealed partial class HomePageViewModel : PageViewModelBase
{
    private const int MaxLogLines = 400;

    private readonly IGameLauncher _launcher;
    private readonly IJavaRuntimeProvider _javaRuntimeProvider;
    private readonly ISettingsService _settingsService;
    private readonly INavigationService _navigation;
    private readonly ILogger<HomePageViewModel> _logger;

    private LauncherSettings _settings = LauncherSettings.CreateDefault(string.Empty);
    private IReadOnlyList<JavaRuntime> _javaRuntimes = [];
    private bool _settingsValid;
    private int _launchSessionId;
    private bool _exitObservedForCurrentLaunch;

    public HomePageViewModel(
        IGameLauncher launcher,
        IJavaRuntimeProvider javaRuntimeProvider,
        ISettingsService settingsService,
        INavigationService navigation,
        ILogger<HomePageViewModel> logger)
        : base(PageKeys.Home)
    {
        _launcher = launcher;
        _javaRuntimeProvider = javaRuntimeProvider;
        _settingsService = settingsService;
        _navigation = navigation;
        _logger = logger;
    }

    public ObservableCollection<VersionOptionViewModel> Versions { get; } = [];

    public ObservableCollection<LogLineViewModel> Logs { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyPropertyChangedFor(nameof(LaunchButtonText))]
    [NotifyPropertyChangedFor(nameof(SelectedVersionMeta))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyPropertyChangedFor(nameof(LaunchButtonText))]
    [NotifyPropertyChangedFor(nameof(IsVersionSelectionEnabled))]
    public partial bool IsLaunching { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyPropertyChangedFor(nameof(LaunchButtonText))]
    public partial bool IsGameRunning { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyPropertyChangedFor(nameof(SelectedVersionMeta))]
    [NotifyPropertyChangedFor(nameof(SelectedVersionStorageLabel))]
    public partial VersionOptionViewModel? SelectedVersion { get; set; }

    [ObservableProperty]
    public partial bool HasVersions { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "正在读取本地环境…";

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    [ObservableProperty]
    public partial bool StatusIsSuccess { get; set; }

    [ObservableProperty]
    public partial bool StatusIsWarning { get; set; }

    [ObservableProperty]
    public partial string JavaHeadline { get; set; } = "正在检测…";

    [ObservableProperty]
    public partial string JavaDetail { get; set; } = "扫描本机 Java 运行时";

    [ObservableProperty]
    public partial string VersionsHeadline { get; set; } = "正在扫描…";

    [ObservableProperty]
    public partial string VersionsDetail { get; set; } = "读取游戏目录";

    [ObservableProperty]
    public partial string GameDirectoryHeadline { get; set; } = "游戏目录";

    [ObservableProperty]
    public partial string GameDirectoryDetail { get; set; } = "尚未加载";

    [ObservableProperty]
    public partial string PlayerNameLabel { get; set; } = "离线玩家";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoLogs))]
    public partial bool HasLogs { get; set; }

    public string LaunchButtonText => IsLaunching
        ? "正在启动…"
        : IsGameRunning
            ? "游戏运行中"
            : "启动游戏";

    public bool IsVersionSelectionEnabled => !IsLaunching;

    public bool HasNoLogs => !HasLogs;

    /// <summary>向用户说明本次启动实际使用实例目录还是共享 .minecraft 根目录。</summary>
    public string SelectedVersionStorageLabel
    {
        get
        {
            if (SelectedVersion is null)
                return "启动目录：未选择版本";

            var versionDirectory = Path.Combine(_settings.GameDirectory, "versions", SelectedVersion.Id);
            var isolated = VersionIsolationPolicy.ShouldIsolate(_settings.VersionIsolationMode, versionDirectory);
            var modeLabel = _settings.VersionIsolationMode switch
            {
                VersionIsolationMode.Always => "始终隔离",
                VersionIsolationMode.Never => "始终共享",
                _ => "自动"
            };

            return isolated
                ? $"启动目录：实例隔离（{modeLabel}）· versions{Path.DirectorySeparatorChar}{SelectedVersion.Id}"
                : $"启动目录：共享 .minecraft（{modeLabel}）";
        }
    }

    public string SelectedVersionMeta
    {
        get
        {
            if (SelectedVersion is not null)
            {
                return SelectedVersion.IsBroken
                    ? "该版本文件不完整，无法启动"
                    : $"{SelectedVersion.LoaderLabel} · {SelectedVersion.MinecraftLabel} · {SelectedVersion.JavaLabel}";
            }

            return IsLoading ? "正在读取版本列表…" : "请先将游戏版本放入游戏目录";
        }
    }

    public override Task OnNavigatedToAsync() => LoadAsync(isManualRefresh: false);

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await LoadAsync(isManualRefresh: true);
    }

    [RelayCommand]
    private void OpenSettings()
    {
        _navigation.NavigateTo(PageKeys.Settings);
    }

    [RelayCommand]
    private void ClearLogs()
    {
        Logs.Clear();
        HasLogs = false;
    }

    private bool CanLaunch() =>
        !IsLoading &&
        !IsLaunching &&
        !IsGameRunning &&
        _settingsValid &&
        SelectedVersion is { IsBroken: false };

    private async Task LoadAsync(bool isManualRefresh)
    {
        if (IsLoading)
            return;

        IsLoading = true;

        if (!IsLaunching && !IsGameRunning)
            SetStatus("正在读取本地环境…", HomeStatusTone.Neutral);

        try
        {
            _settings = await _settingsService.LoadAsync();
            var errors = LauncherSettingsValidator.Validate(_settings);
            _settingsValid = errors.Count == 0;

            PlayerNameLabel = $"离线玩家 · {_settings.PlayerName}";

            var gameDirectory = _settings.GameDirectory;
            var gameDirectoryValid = !string.IsNullOrWhiteSpace(gameDirectory) && Path.IsPathFullyQualified(gameDirectory);
            GameDirectoryHeadline = gameDirectoryValid ? GetDirectoryDisplayName(gameDirectory) : "未设置";
            GameDirectoryDetail = gameDirectoryValid ? gameDirectory : "请在设置中填写游戏目录";

            var previousId = SelectedVersion?.Id;

            var javaTask = _javaRuntimeProvider.DiscoverAsync();
            Task<IReadOnlyList<GameVersion>> versionsTask = gameDirectoryValid
                ? _launcher.GetInstalledVersionsAsync(gameDirectory)
                : Task.FromResult<IReadOnlyList<GameVersion>>([]);

            await Task.WhenAll(javaTask, versionsTask);

            _javaRuntimes = await javaTask;
            var versions = await versionsTask;

            // 手动指定的 Java 可能不在常见安装目录中；单独探测它，保证环境卡片与启动后端使用同一份信息。
            if (!string.IsNullOrWhiteSpace(_settings.JavaExecutablePath) &&
                !_javaRuntimes.Any(runtime => PathsEqual(runtime.ExecutablePath, _settings.JavaExecutablePath)))
            {
                var configuredRuntime = await _javaRuntimeProvider.ProbeAsync(_settings.JavaExecutablePath);
                if (configuredRuntime is not null)
                    _javaRuntimes = [.. _javaRuntimes, configuredRuntime];
            }

            var newVersions = versions.Select(version => new VersionOptionViewModel(version)).ToList();
            Versions.Clear();
            foreach (var version in newVersions)
                Versions.Add(version);

            HasVersions = Versions.Count > 0;

            var selected = newVersions.FirstOrDefault(version => version.Id == previousId && !version.IsBroken)
                           ?? newVersions.FirstOrDefault(version => !version.IsBroken)
                           ?? newVersions.FirstOrDefault();
            SelectedVersion = selected;

            VersionsHeadline = $"{newVersions.Count} 个版本";
            var brokenCount = newVersions.Count(version => version.IsBroken);
            VersionsDetail = newVersions.Count == 0
                ? "未发现已安装版本"
                : brokenCount > 0
                    ? $"其中 {brokenCount} 个版本无法启动"
                    : "已安装并可启动";

            UpdateJavaDisplay();

            if (!_settingsValid)
            {
                SetStatus("设置需要修正：" + string.Join(" ", errors), HomeStatusTone.Error);
            }
            else if (!IsLaunching && !IsGameRunning)
            {
                var selectedJava = ResolveSelectedJava();
                var javaTooOld = selectedJava is not null &&
                                 SelectedVersion?.Version.RequiredJavaMajor is int required &&
                                 selectedJava.MajorVersion < required;

                if (_javaRuntimes.Count == 0)
                    SetStatus("未检测到 Java 运行时，请在设置中指定 Java 路径后再启动。", HomeStatusTone.Warning);
                else if (javaTooOld)
                    SetStatus("当前 Java 版本低于所选版本的要求，请在设置中指定合适的 Java。", HomeStatusTone.Warning);
                else if (Versions.Count == 0)
                    SetStatus("未发现已安装的游戏版本，请检查游戏目录后重新检测。", HomeStatusTone.Warning);
                else if (SelectedVersion is { IsBroken: true })
                    SetStatus("选中的版本文件不完整，无法启动。请修复版本文件或重新安装该版本。", HomeStatusTone.Warning);
                else if (isManualRefresh)
                    SetStatus("环境已重新检测，选择版本后即可启动。", HomeStatusTone.Success);
                else
                    SetStatus("环境已就绪，选择版本后即可启动。", HomeStatusTone.Success);
            }
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(
                "加载首页环境失败：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            _javaRuntimes = [];
            Versions.Clear();
            HasVersions = false;
            SelectedVersion = null;
            _settingsValid = false;
            JavaHeadline = "检测失败";
            JavaDetail = "无法读取 Java 运行时";
            VersionsHeadline = "—";
            VersionsDetail = "扫描失败";
            SetStatus("读取本地环境失败：" + safeError, HomeStatusTone.Error);
        }
        finally
        {
            IsLoading = false;
            LaunchCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanLaunch))]
    private async Task LaunchAsync()
    {
        var selected = SelectedVersion;
        if (selected is null || selected.IsBroken)
            return;

        var errors = LauncherSettingsValidator.Validate(_settings);
        if (errors.Count > 0)
        {
            SetStatus("设置需要修正：" + string.Join(" ", errors), HomeStatusTone.Error);
            return;
        }

        Logs.Clear();
        HasLogs = false;
        AddLog("正在准备启动环境…");

        // 用会话编号隔离迟到的进度/退出回调；UI 同一时间只允许一次启动，但回调可能晚于新一次启动到达。
        var sessionId = ++_launchSessionId;
        _exitObservedForCurrentLaunch = false;

        IsLaunching = true;
        IsGameRunning = false;
        SetStatus("正在启动游戏…", HomeStatusTone.Neutral);
        LaunchCommand.NotifyCanExecuteChanged();

        var request = new LaunchRequest
        {
            GameDirectory = _settings.GameDirectory,
            VersionId = selected.Id,
            JavaExecutablePath = _settings.JavaExecutablePath,
            PlayerName = _settings.PlayerName,
            MinMemoryMb = _settings.MinMemoryMb,
            MaxMemoryMb = _settings.MaxMemoryMb,
            VersionIsolationMode = _settings.VersionIsolationMode
        };

        var progress = new Progress<LaunchLogEntry>(entry => OnLaunchLog(sessionId, entry));

        try
        {
            var result = await _launcher.LaunchAsync(request, progress);

            if (!result.Succeeded)
            {
                SetStatus(result.ErrorMessage ?? "游戏启动失败。", HomeStatusTone.Error);
                return;
            }

            // 极快的进程可能在 LaunchAsync 的续体回到 UI 线程之前就已退出。
            // 此时退出回调已经写入最终状态，不能再把 IsGameRunning 设回 true，否则按钮会永久卡在“游戏运行中”。
            if (_exitObservedForCurrentLaunch)
                return;

            IsGameRunning = true;
            SetStatus(
                $"游戏已启动（PID {result.ProcessId}）。关闭游戏后即可再次启动。",
                HomeStatusTone.Success);
            AddLog($"游戏进程已启动（PID {result.ProcessId}），等待游戏日志…");
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(
                "启动游戏时出现未处理的异常：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            AddLog("启动失败：" + safeError, isError: true);
            SetStatus("启动失败：" + safeError, HomeStatusTone.Error);
        }
        finally
        {
            IsLaunching = false;
            LaunchCommand.NotifyCanExecuteChanged();
        }
    }

    private void OnLaunchLog(int sessionId, LaunchLogEntry entry)
    {
        // 忽略上一次启动迟到的回调，避免污染当前会话的日志和状态。
        if (sessionId != _launchSessionId)
            return;

        var message = SensitiveDataRedactor.RedactAndTruncate(entry.Message, 4000);
        var isError = message.StartsWith("启动失败", StringComparison.Ordinal) ||
                      (entry.Kind == LaunchLogKind.GameExited && entry.ExitCode is not null and not 0);

        AddLog(message, isError);

        if (entry.Kind != LaunchLogKind.GameExited)
            return;

        _exitObservedForCurrentLaunch = true;
        IsGameRunning = false;

        var failed = entry.ExitCode is not null and not 0;
        SetStatus(message, failed ? HomeStatusTone.Error : HomeStatusTone.Neutral);
        LaunchCommand.NotifyCanExecuteChanged();
    }

    private void AddLog(string message, bool isError = false)
    {
        var safeMessage = SensitiveDataRedactor.RedactAndTruncate(message, 4000);
        Logs.Insert(0, new LogLineViewModel(DateTimeOffset.Now, safeMessage, isError));

        while (Logs.Count > MaxLogLines)
            Logs.RemoveAt(Logs.Count - 1);

        HasLogs = true;
    }

    partial void OnSelectedVersionChanged(VersionOptionViewModel? value)
    {
        UpdateJavaDisplay();
    }

    private void UpdateJavaDisplay()
    {
        var required = SelectedVersion?.Version.RequiredJavaMajor;
        var configuredPath = _settings.JavaExecutablePath;

        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var configured = _javaRuntimes.FirstOrDefault(runtime => PathsEqual(runtime.ExecutablePath, configuredPath));
            if (configured is null)
            {
                JavaHeadline = "Java 不可用";
                JavaDetail = "设置中指定的 Java 路径无法识别";
                return;
            }

            JavaHeadline = $"Java {configured.MajorVersion}";
            JavaDetail = required is > 0 && configured.MajorVersion < required
                ? $"手动指定 · 低于版本要求 Java {required}+"
                : $"手动指定 · {configured.DisplayName}";
            return;
        }

        var selected = ResolveSelectedJava();
        if (selected is null)
        {
            JavaHeadline = "未检测到 Java";
            JavaDetail = "请在设置中填写 Java 路径";
            return;
        }

        JavaHeadline = $"Java {selected.MajorVersion}";
        JavaDetail = required is > 0 && selected.MajorVersion < required
            ? $"低于版本要求（需要 Java {required}+）"
            : $"自动选择 · {selected.DisplayName}";
    }

    private JavaRuntime? ResolveSelectedJava()
    {
        if (!string.IsNullOrWhiteSpace(_settings.JavaExecutablePath))
        {
            var configured = _javaRuntimes.FirstOrDefault(runtime => PathsEqual(runtime.ExecutablePath, _settings.JavaExecutablePath));
            if (configured is not null)
                return configured;
        }

        return JavaRuntimeSelector.Select(_javaRuntimes, SelectedVersion?.Version.RequiredJavaMajor);
    }

    private void SetStatus(string message, HomeStatusTone tone)
    {
        StatusMessage = SensitiveDataRedactor.RedactAndTruncate(message, 600);
        StatusIsError = tone == HomeStatusTone.Error;
        StatusIsSuccess = tone == HomeStatusTone.Success;
        StatusIsWarning = tone == HomeStatusTone.Warning;
    }

    private static string GetDirectoryDisplayName(string path)
    {
        var trimmed = Path.TrimEndingDirectorySeparator(path);
        var name = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) ? trimmed : name;
    }

    private static bool PathsEqual(string left, string right) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(left),
            Path.TrimEndingDirectorySeparator(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private enum HomeStatusTone
    {
        Neutral,
        Success,
        Warning,
        Error
    }
}