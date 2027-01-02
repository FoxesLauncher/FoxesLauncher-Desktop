using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using FoxesLauncher.Core.Settings;
using FoxesLauncher.Desktop.Services;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>
/// “设置”页：管理账号（离线 / 外置 Yggdrasil 登录）、游戏目录、Java、离线玩家名、内存、版本隔离、下载源与启动选项（窗口分辨率、GC、额外 JVM 参数）；可下载托管 Java 运行时（Mojang 官方或 Adoptium Temurin）。
/// 只有点击“保存设置”才会持久化；切换页面会丢弃未保存的修改。
/// </summary>
public sealed partial class SettingsPageViewModel : PageViewModelBase
{
    private readonly ISettingsService _settingsService;
    private readonly IExternalAccountService _externalAccountService;
    private readonly IJavaRuntimeProvider _javaRuntimeProvider;
    private readonly IJavaInstallService _javaInstallService;
    private readonly IAppPaths _appPaths;
    private readonly ILogger<SettingsPageViewModel> _logger;
    private bool _isSaving;
    private int _javaDownloadSession;
    private readonly object _javaDownloadProgressGate = new();
    private bool _acceptJavaDownloadProgress;
    private CancellationTokenSource? _javaDownloadCts;
    private int _javaDiscoverySession;

    public SettingsPageViewModel(
        ISettingsService settingsService,
        IExternalAccountService externalAccountService,
        IJavaRuntimeProvider javaRuntimeProvider,
        IJavaInstallService javaInstallService,
        IAppPaths appPaths,
        ILogger<SettingsPageViewModel> logger)
        : base(PageKeys.Settings)
    {
        _settingsService = settingsService;
        _externalAccountService = externalAccountService;
        _javaRuntimeProvider = javaRuntimeProvider;
        _javaInstallService = javaInstallService;
        _appPaths = appPaths;
        _logger = logger;
        SettingsFilePath = _appPaths.SettingsFilePath;

        VersionIsolationOptions =
        [
            new(
                VersionIsolationMode.Auto,
                "自动（推荐）",
                "检测到 mods、config、saves 等实例数据时使用版本目录启动，否则共享 .minecraft 根目录。"),
            new(
                VersionIsolationMode.Always,
                "始终隔离",
                "每个版本都使用 versions/<版本名> 作为游戏目录，存档、mods 与配置相互独立。"),
            new(
                VersionIsolationMode.Never,
                "始终共享",
                "所有版本共用 .minecraft 根目录下的 mods、saves 与配置。")
        ];
        SelectedVersionIsolation = VersionIsolationOptions[0];

        DownloadSourceOptions =
        [
            new(
                DownloadSource.Official,
                "Mojang 官方源",
                "直接从 Mojang 下载版本与资源；网络通畅时使用。"),
            new(
                DownloadSource.Bmclapi,
                "BMCLAPI 镜像（国内推荐）",
                "优先从 BMCLAPI 镜像下载版本、运行库与资源，失败时自动回退官方源。")
        ];
        SelectedDownloadSource = DownloadSourceOptions[0];

        AccountModeOptions =
        [
            new(
                AccountMode.Offline,
                "离线模式（默认）",
                "不需要账号，使用离线玩家名；适合单机与本地测试。"),
            new(
                AccountMode.ExternalYggdrasil,
                "外置登录（Yggdrasil / authlib-injector）",
                "使用第三方 Yggdrasil 认证服务器；登录时验证凭据并准备 authlib-injector，启动时再次认证并注入游戏。")
        ];
        SelectedAccountMode = AccountModeOptions[0];

        GcModeOptions = GcModeOption.CreateDefaults();
        SelectedGcMode = GcModeOptions[0];

        JavaDownloadOptions =
        [
            new(
                21,
                "Java 21（推荐）",
                "Minecraft 1.21.x 等现代版本需要；推荐 Java 21 LTS。"),
            new(
                17,
                "Java 17",
                "适用于 Minecraft 1.18–1.20.x 等版本；Java 17 LTS。"),
            new(
                8,
                "Java 8",
                "适用于旧版 Minecraft；Java 8。"),
            new(
                25,
                "Java 25",
                "适用于要求 Java 25 的更新版本；较旧系统可能无法运行。")
        ];
        SelectedJavaDownloadOption = JavaDownloadOptions[0];

        JavaDownloadSourceOptions =
        [
            new(
                JavaDownloadSource.Mojang,
                "Mojang 官方运行时（默认）",
                "从 Mojang 运行时清单逐文件下载并校验 SHA1（约 100 MB）；需要能访问 launchermeta.mojang.com 与 piston-data.mojang.com。"),
            new(
                JavaDownloadSource.Adoptium,
                "Adoptium Temurin（Eclipse 开源 JRE）",
                "从 Adoptium API 获取 Temurin JRE 归档并校验 SHA-256（约 40–60 MB）；需要能访问 api.adoptium.net 与 github.com（GitHub Releases）。")
        ];
        SelectedJavaDownloadSourceOption = JavaDownloadSourceOptions[0];
    }

    [ObservableProperty]
    public partial string GameDirectory { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string JavaExecutablePath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PlayerName { get; set; } = string.Empty;

    public IReadOnlyList<AccountModeOption> AccountModeOptions { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExternalAccountSelected))]
    [NotifyPropertyChangedFor(nameof(IsOfflineAccountSelected))]
    [NotifyCanExecuteChangedFor(nameof(LoginExternalAccountCommand))]
    public partial AccountModeOption SelectedAccountMode { get; set; } = null!;

    public bool IsExternalAccountSelected => SelectedAccountMode?.Mode == AccountMode.ExternalYggdrasil;

    public bool IsOfflineAccountSelected => SelectedAccountMode?.Mode == AccountMode.Offline;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginExternalAccountCommand))]
    public partial string ExternalAuthServer { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginExternalAccountCommand))]
    public partial string ExternalEmail { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginExternalAccountCommand))]
    public partial string ExternalPassword { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoginExternalAccountCommand))]
    [NotifyCanExecuteChangedFor(nameof(LogoutExternalAccountCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(ReloadCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadJavaCommand))]
    [NotifyPropertyChangedFor(nameof(ExternalLoginButtonText))]
    public partial bool IsLoggingInExternalAccount { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LogoutExternalAccountCommand))]
    public partial bool IsExternalLoggedIn { get; set; }

    public string ExternalLoginButtonText => IsLoggingInExternalAccount ? "登录中…" : "登录并准备";

    [ObservableProperty]
    public partial string ExternalAccountStatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasExternalAccountStatus { get; set; }

    [ObservableProperty]
    public partial bool ExternalAccountStatusIsError { get; set; }

    [ObservableProperty]
    public partial bool ExternalAccountStatusIsSuccess { get; set; }

    [ObservableProperty]
    public partial decimal MinMemoryMb { get; set; } = LauncherRules.DefaultMinMemoryMb;

    [ObservableProperty]
    public partial decimal MaxMemoryMb { get; set; } = LauncherRules.DefaultMaxMemoryMb;

    /// <summary>游戏窗口宽度；0 且高度为 0 时使用游戏默认窗口尺寸。</summary>
    [ObservableProperty]
    public partial decimal WindowWidth { get; set; }

    /// <summary>游戏窗口高度；0 且宽度为 0 时使用游戏默认窗口尺寸。</summary>
    [ObservableProperty]
    public partial decimal WindowHeight { get; set; }

    public IReadOnlyList<GcModeOption> GcModeOptions { get; }

    [ObservableProperty]
    public partial GcModeOption SelectedGcMode { get; set; } = null!;

    /// <summary>额外 JVM 参数（空格分隔）；默认空。</summary>
    [ObservableProperty]
    public partial string AdditionalJvmArguments { get; set; } = string.Empty;

    /// <summary>全屏启动；默认关闭。全屏时忽略窗口宽高。</summary>
    [ObservableProperty]
    public partial bool LaunchFullscreen { get; set; }

    /// <summary>启动前自动补全缺失或损坏的资源；默认关闭。</summary>
    [ObservableProperty]
    public partial bool AutoRepairBeforeLaunch { get; set; }

    public IReadOnlyList<JavaDownloadOption> JavaDownloadOptions { get; }

    public IReadOnlyList<JavaDownloadSourceOption> JavaDownloadSourceOptions { get; }

    [ObservableProperty]
    public partial JavaDownloadOption SelectedJavaDownloadOption { get; set; } = null!;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(JavaDownloadSourceHint))]
    public partial JavaDownloadSourceOption SelectedJavaDownloadSourceOption { get; set; } = null!;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadJavaCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelJavaDownloadCommand))]
    [NotifyPropertyChangedFor(nameof(JavaDownloadButtonText))]
    public partial bool IsDownloadingJava { get; set; }

    /// <summary>下载/安装进行中且尚未完成或取消：「取消下载」可见且可执行；安装返回后、重新探测前立即关闭。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelJavaDownloadCommand))]
    public partial bool IsJavaDownloadCancellable { get; set; }

    [ObservableProperty]
    public partial double JavaDownloadProgressPercent { get; set; }

    [ObservableProperty]
    public partial bool ShowJavaDownloadProgress { get; set; }

    [ObservableProperty]
    public partial string JavaDownloadStatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasJavaDownloadStatus { get; set; }

    [ObservableProperty]
    public partial bool JavaDownloadStatusIsError { get; set; }

    [ObservableProperty]
    public partial bool JavaDownloadStatusIsSuccess { get; set; }

    public string JavaDownloadButtonText => IsDownloadingJava ? "正在下载…" : "下载并安装 Java";

    public string JavaDownloadSourceHint => SelectedJavaDownloadSourceOption?.Source == JavaDownloadSource.Adoptium
        ? "下载约 40–60 MB（因平台与版本而异），需要访问 api.adoptium.net 与 github.com（GitHub Releases）；归档写入启动器数据目录的 java/adoptium-<主版本>，不改动系统 Java；安装完成后会自动探测并填入 Java 路径，点击「保存设置」后生效。"
        : "下载约 100 MB（因平台而异），需要访问 launchermeta.mojang.com 与 piston-data.mojang.com；安装完成后会自动探测并填入 Java 路径，点击「保存设置」后生效。";

    public IReadOnlyList<VersionIsolationOption> VersionIsolationOptions { get; }

    [ObservableProperty]
    public partial VersionIsolationOption SelectedVersionIsolation { get; set; } = null!;

    public IReadOnlyList<DownloadSourceOption> DownloadSourceOptions { get; }

    [ObservableProperty]
    public partial DownloadSourceOption SelectedDownloadSource { get; set; } = null!;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(ReloadCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadJavaCommand))]
    [NotifyCanExecuteChangedFor(nameof(LoginExternalAccountCommand))]
    [NotifyCanExecuteChangedFor(nameof(LogoutExternalAccountCommand))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsDetectingJava { get; set; }

    [ObservableProperty]
    public partial string JavaDiscoveryDetail { get; set; } = "尚未检测 Java。";

    public ObservableCollection<DetectedJavaRuntimeViewModel> DetectedJavaRuntimes { get; } = [];

    [ObservableProperty]
    public partial bool HasDetectedJavaRuntimes { get; set; }

    [ObservableProperty]
    public partial string SaveStatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSaveStatus { get; set; }

    [ObservableProperty]
    public partial bool SaveStatusIsError { get; set; }

    [ObservableProperty]
    public partial bool SaveStatusIsSuccess { get; set; }

    [ObservableProperty]
    public partial string SettingsFilePath { get; set; } = string.Empty;

    public override async Task OnNavigatedToAsync()
    {
        await LoadSettingsAsync();
        await DetectJavaAsync();
    }

    [RelayCommand]
    private async Task RefreshJavaAsync()
    {
        await DetectJavaAsync();
    }

    private bool CanDownloadJava() => !IsDownloadingJava && !IsLoading && !IsLoggingInExternalAccount;

    private bool CanCancelJavaDownload() => IsJavaDownloadCancellable;

    [RelayCommand(CanExecute = nameof(CanCancelJavaDownload))]
    private void CancelJavaDownload()
    {
        if (!IsJavaDownloadCancellable)
            return;

        // 首次点击立即关闭取消入口，避免对同一轮下载重复点击或取消到下一轮。
        IsJavaDownloadCancellable = false;
        _javaDownloadCts?.Cancel();
    }

    [RelayCommand(CanExecute = nameof(CanDownloadJava))]
    private async Task DownloadJavaAsync()
    {
        if (IsDownloadingJava || IsLoading)
            return;

        var option = SelectedJavaDownloadOption;
        var source = SelectedJavaDownloadSourceOption.Source;
        var sourceLabel = JavaSourceDisplayName(source);
        IsDownloadingJava = true;
        ShowJavaDownloadProgress = true;
        JavaDownloadProgressPercent = 0;
        HasJavaDownloadStatus = true;
        JavaDownloadStatusIsError = false;
        JavaDownloadStatusIsSuccess = false;
        JavaDownloadStatusMessage = $"正在准备下载 Java {option.Major}（{sourceLabel}）运行时…";

        int session;
        lock (_javaDownloadProgressGate)
        {
            session = ++_javaDownloadSession;
            _acceptJavaDownloadProgress = true;
        }

        // 进度回调（Progress<T> 可能在线程池或 UI 队列上迟到）与终止状态的写入必须互斥：
        // 先在同一把锁里关闭接受进度并写入最终百分比/状态，迟到的回调（含检查通过后才被抢占的回调）就不会覆盖结果。
        var progress = new Progress<JavaInstallProgress>(entry =>
        {
            lock (_javaDownloadProgressGate)
            {
                if (!IsDownloadingJava || !_acceptJavaDownloadProgress || session != _javaDownloadSession)
                    return;

                JavaDownloadProgressPercent = Math.Clamp(entry.Fraction * 100, 0, 100);
                JavaDownloadStatusMessage = entry.Message;
                HasJavaDownloadStatus = true;
                JavaDownloadStatusIsError = false;
                JavaDownloadStatusIsSuccess = false;
            }
        });

        var downloadCts = new CancellationTokenSource();
        _javaDownloadCts = downloadCts;
        IsJavaDownloadCancellable = true;
        try
        {
            var result = await _javaInstallService.InstallAsync(option.Major, source, progress, downloadCts.Token);
            // 安装已结束：随后的重新探测属于收尾阶段，不再允许取消（以完成为准）。
            IsJavaDownloadCancellable = false;
            EndJavaDownloadProgress(0);
            if (!result.Succeeded)
            {
                SetJavaDownloadStatus("下载 Java 失败：" + (result.ErrorMessage ?? "未知错误。"), isError: true);
                _logger.LogWarning(
                    "下载 Java {Major} 失败：{ErrorMessage}",
                    option.Major,
                    SensitiveDataRedactor.RedactAndTruncate(result.ErrorMessage ?? string.Empty, 300));
                return;
            }

            EndJavaDownloadProgress(100);
            JavaExecutablePath = result.ExecutablePath ?? JavaExecutablePath;
            await DetectJavaAsync();
            SetJavaDownloadStatus(
                $"已下载并安装 Java {result.MajorVersion}（{result.DisplayName}）：{result.ExecutablePath}。已填入上方 Java 路径，请点击「保存设置」后生效。",
                isError: false);
            _logger.LogInformation(
                "已下载 {Source} Java {Major} 运行时：{Path}",
                sourceLabel,
                result.MajorVersion,
                result.ExecutablePath);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("已取消下载 Java {Major} 运行时", option.Major);
            EndJavaDownloadProgress(0);
            SetJavaDownloadStatus("Java 下载已取消。", isError: true);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "下载 Java 时出现未处理的异常");
            EndJavaDownloadProgress(0);
            SetJavaDownloadStatus("下载 Java 时出错：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300), isError: true);
        }
        finally
        {
            lock (_javaDownloadProgressGate)
            {
                _acceptJavaDownloadProgress = false;
            }

            IsJavaDownloadCancellable = false;
            if (ReferenceEquals(_javaDownloadCts, downloadCts))
                _javaDownloadCts = null;
            downloadCts.Dispose();
            IsDownloadingJava = false;
            ShowJavaDownloadProgress = false;
        }
    }

    /// <summary>在进度互斥锁内关闭进度接受并写入最终百分比，避免迟到的进度回调覆盖结果。</summary>
    private void EndJavaDownloadProgress(double finalPercent)
    {
        lock (_javaDownloadProgressGate)
        {
            _acceptJavaDownloadProgress = false;
            JavaDownloadProgressPercent = finalPercent;
        }
    }

    private bool CanSave() => !IsLoading && !_isSaving && !IsLoggingInExternalAccount;

    private bool CanReload() => !IsLoading && !_isSaving && !IsLoggingInExternalAccount;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (_isSaving)
            return;

        _isSaving = true;
        SaveCommand.NotifyCanExecuteChanged();
        ReloadCommand.NotifyCanExecuteChanged();
        LoginExternalAccountCommand.NotifyCanExecuteChanged();
        LogoutExternalAccountCommand.NotifyCanExecuteChanged();

        ClearSaveStatus();
        try
        {
            var draft = LauncherSettingsValidator.Normalize(BuildDraft());
            var errors = LauncherSettingsValidator.Validate(draft);
            if (errors.Count > 0)
            {
                SetSaveStatus("请修正以下问题：" + string.Join(" ", errors), isError: true);
                return;
            }

            try
            {
                await _settingsService.SaveAsync(draft);
                Apply(draft);
                SetSaveStatus("设置已保存。返回首页或版本页后，将按新设置重新检测。", isError: false);
                _logger.LogInformation("设置已更新");
            }
            catch (SettingsValidationException exception)
            {
                SetSaveStatus("请修正以下问题：" + string.Join(" ", exception.Errors), isError: true);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "保存设置失败");
                SetSaveStatus("保存设置失败：" + exception.Message, isError: true);
            }
        }
        finally
        {
            _isSaving = false;
            SaveCommand.NotifyCanExecuteChanged();
            ReloadCommand.NotifyCanExecuteChanged();
            LoginExternalAccountCommand.NotifyCanExecuteChanged();
            LogoutExternalAccountCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanReload))]
    private async Task ReloadAsync()
    {
        if (IsLoading || _isSaving)
            return;

        ClearSaveStatus();
        await LoadSettingsAsync(clearStatus: false);
        if (HasSaveStatus)
            return;

        SetSaveStatus("已还原为上次保存的设置。", isError: false);
    }

    private async Task LoadSettingsAsync(bool clearStatus = true)
    {
        if (IsLoading)
            return;

        IsLoading = true;
        if (clearStatus)
            ClearSaveStatus();

        try
        {
            var settings = await _settingsService.LoadAsync();
            Apply(settings);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "读取设置失败");
            SetSaveStatus("读取设置失败：" + exception.Message, isError: true);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task DetectJavaAsync()
    {
        // 页面激活、刷新按钮与下载完成后的重新检测可能重叠：只让最新一轮写入列表与文案，
        // 避免旧结果追加到新列表（重复项）、或先完成的新结果被后完成的旧结果覆盖。
        var session = ++_javaDiscoverySession;
        IsDetectingJava = true;
        JavaDiscoveryDetail = "正在检测本机 Java 运行时…";
        DetectedJavaRuntimes.Clear();
        HasDetectedJavaRuntimes = false;

        try
        {
            var runtimes = await _javaRuntimeProvider.DiscoverAsync();
            if (session != _javaDiscoverySession)
                return;

            if (runtimes.Count == 0)
            {
                JavaDiscoveryDetail = "未检测到 Java 运行时。你可以安装 Java，或在上面填写 java 可执行文件的完整路径。";
                return;
            }

            DetectedJavaRuntimes.Clear();
            foreach (var runtime in runtimes)
                DetectedJavaRuntimes.Add(new DetectedJavaRuntimeViewModel(runtime, UseDetectedJava));
            HasDetectedJavaRuntimes = true;
            JavaDiscoveryDetail = $"已检测到 {runtimes.Count} 个 Java 运行时；可点击「使用」把对应路径填入上方 Java 路径（仍可手动编辑）：";
        }
        catch (Exception exception)
        {
            if (session != _javaDiscoverySession)
                return;

            _logger.LogWarning(exception, "检测 Java 失败");
            DetectedJavaRuntimes.Clear();
            HasDetectedJavaRuntimes = false;
            JavaDiscoveryDetail = "检测 Java 时出错：" + exception.Message;
        }
        finally
        {
            if (session == _javaDiscoverySession)
                IsDetectingJava = false;
        }
    }

    /// <summary>点击检测列表中的「使用」：把该 Java 的可执行文件路径填入上方输入框，保存后生效。</summary>
    private void UseDetectedJava(DetectedJavaRuntimeViewModel item)
    {
        JavaExecutablePath = item.ExecutablePath;
        // 只填路径、不自动保存；给出反馈并让旧的“设置已保存”状态失效（保存时仍会校验路径）。
        SetSaveStatus($"已填入 Java 路径：{item.ExecutablePath}。点击「保存设置」后生效。", isError: false);
    }

    private void Apply(LauncherSettings settings)
    {
        GameDirectory = settings.GameDirectory;
        JavaExecutablePath = settings.JavaExecutablePath ?? string.Empty;
        PlayerName = settings.PlayerName;
        SelectedAccountMode = AccountModeOptions.FirstOrDefault(option => option.Mode == settings.AccountMode)
                              ?? AccountModeOptions[0];
        ExternalAuthServer = settings.ExternalAuthServer;
        ExternalEmail = settings.ExternalEmail;
        ExternalPassword = string.Empty;
        UpdateExternalAccountState();
        MinMemoryMb = settings.MinMemoryMb;
        MaxMemoryMb = settings.MaxMemoryMb;
        SelectedVersionIsolation = VersionIsolationOptions.FirstOrDefault(option => option.Mode == settings.VersionIsolationMode)
                                   ?? VersionIsolationOptions[0];
        SelectedDownloadSource = DownloadSourceOptions.FirstOrDefault(option => option.Mode == settings.DownloadSource)
                                 ?? DownloadSourceOptions[0];
        SelectedJavaDownloadSourceOption = JavaDownloadSourceOptions.FirstOrDefault(option => option.Source == settings.JavaDownloadSource)
                                          ?? JavaDownloadSourceOptions[0];
        WindowWidth = settings.WindowWidth;
        WindowHeight = settings.WindowHeight;
        SelectedGcMode = GcModeOptions.FirstOrDefault(option => option.Mode == settings.GcMode) ?? GcModeOptions[0];
        AdditionalJvmArguments = settings.AdditionalJvmArguments ?? string.Empty;
        LaunchFullscreen = settings.LaunchFullscreen;
        AutoRepairBeforeLaunch = settings.AutoRepairBeforeLaunch;
    }

    private LauncherSettings BuildDraft() => new()
    {
        GameDirectory = GameDirectory,
        JavaExecutablePath = string.IsNullOrWhiteSpace(JavaExecutablePath) ? null : JavaExecutablePath,
        JavaDownloadSource = SelectedJavaDownloadSourceOption.Source,
        PlayerName = PlayerName,
        AccountMode = SelectedAccountMode.Mode,
        ExternalAuthServer = ExternalAuthServer,
        ExternalEmail = ExternalEmail,
        MinMemoryMb = ToInt(MinMemoryMb),
        MaxMemoryMb = ToInt(MaxMemoryMb),
        VersionIsolationMode = SelectedVersionIsolation.Mode,
        DownloadSource = SelectedDownloadSource.Mode,
        WindowWidth = ToInt(WindowWidth),
        WindowHeight = ToInt(WindowHeight),
        GcMode = SelectedGcMode.Mode,
        AdditionalJvmArguments = AdditionalJvmArguments ?? string.Empty,
        LaunchFullscreen = LaunchFullscreen,
        AutoRepairBeforeLaunch = AutoRepairBeforeLaunch
    };

    private bool CanLoginExternalAccount() =>
        !IsLoading &&
        !_isSaving &&
        !IsLoggingInExternalAccount &&
        IsExternalAccountSelected &&
        !string.IsNullOrWhiteSpace(ExternalAuthServer) &&
        !string.IsNullOrWhiteSpace(ExternalEmail) &&
        !string.IsNullOrEmpty(ExternalPassword);

    private bool CanLogoutExternalAccount() => IsExternalLoggedIn && !IsLoggingInExternalAccount;

    [RelayCommand(CanExecute = nameof(CanLoginExternalAccount))]
    private async Task LoginExternalAccountAsync()
    {
        if (IsLoggingInExternalAccount)
            return;

        var errors = ExternalAccountRules.ValidateLogin(ExternalAuthServer, ExternalEmail, ExternalPassword);
        if (errors.Count > 0)
        {
            SetExternalAccountStatus(string.Join(" ", errors), isError: true);
            return;
        }

        // 规范化后发请求，避免用户粘贴末尾斜杠导致认证地址拼接为 //authserver。
        ExternalAuthServer = ExternalAccountRules.NormalizeAuthServer(ExternalAuthServer);
        ExternalEmail = ExternalAccountRules.NormalizeEmail(ExternalEmail);
        IsLoggingInExternalAccount = true;
        SetExternalAccountStatus("正在验证外置账号并准备 authlib-injector…", isError: false);
        try
        {
            var result = await _externalAccountService.LoginAsync(ExternalAuthServer, ExternalEmail, ExternalPassword);
            if (!result.Succeeded)
            {
                UpdateExternalAccountState();
                var message = result.ErrorMessage ?? "外置登录失败。";
                SetExternalAccountStatus(message, isError: true);
                _logger.LogWarning("{Message}", SensitiveDataRedactor.RedactAndTruncate(message, 300));
                return;
            }

            ExternalPassword = string.Empty;
            UpdateExternalAccountState();
            var saved = _settingsService.Current;
            var savedMatches = saved is not null &&
                               saved.AccountMode == AccountMode.ExternalYggdrasil &&
                               string.Equals(ExternalAccountRules.NormalizeAuthServer(saved.ExternalAuthServer), ExternalAuthServer, StringComparison.OrdinalIgnoreCase) &&
                               string.Equals(ExternalAccountRules.NormalizeEmail(saved.ExternalEmail), ExternalEmail, StringComparison.OrdinalIgnoreCase);
            SetExternalAccountStatus(
                savedMatches
                    ? $"已登录：{result.PlayerName}。返回首页即可启动。"
                    : $"已登录：{result.PlayerName}。请点击「保存设置」保存账号模式与服务器后再启动。",
                isError: false);
            _logger.LogInformation("外置登录成功：{PlayerName}", result.PlayerName);
        }
        catch (Exception exception)
        {
            UpdateExternalAccountState();
            var message = "外置登录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300);
            SetExternalAccountStatus(message, isError: true);
            _logger.LogWarning("外置登录出现未处理的错误：{ExceptionType}: {Message}", exception.GetType().Name, SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300));
        }
        finally
        {
            IsLoggingInExternalAccount = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanLogoutExternalAccount))]
    private void LogoutExternalAccount()
    {
        _externalAccountService.Logout();
        ExternalPassword = string.Empty;
        UpdateExternalAccountState();
        SetExternalAccountStatus("已退出外置登录；本次运行中的登录状态与密码已清除。", isError: false);
        _logger.LogInformation("已退出外置登录");
    }

    private void UpdateExternalAccountState()
    {
        var session = _externalAccountService.CurrentSession;
        IsExternalLoggedIn = session is not null;
        if (!IsExternalAccountSelected)
        {
            ClearExternalAccountStatus();
            return;
        }

        if (session is null)
        {
            ClearExternalAccountStatus();
            return;
        }

        var expectedServer = ExternalAccountRules.NormalizeAuthServer(ExternalAuthServer);
        var expectedEmail = ExternalAccountRules.NormalizeEmail(ExternalEmail);
        var matches = string.Equals(ExternalAccountRules.NormalizeAuthServer(session.AuthServer), expectedServer, StringComparison.OrdinalIgnoreCase) &&
                      string.Equals(ExternalAccountRules.NormalizeEmail(session.Email), expectedEmail, StringComparison.OrdinalIgnoreCase);
        if (matches)
        {
            SetExternalAccountStatus($"已登录：{session.PlayerName}（{session.AuthServer}）。", isError: false);
        }
        else
        {
            SetExternalAccountStatus("已登录的账号与当前填写的服务器或邮箱不一致；请重新登录，或先退出登录。", isError: true);
        }
    }

    private void SetExternalAccountStatus(string message, bool isError)
    {
        ExternalAccountStatusMessage = SensitiveDataRedactor.RedactAndTruncate(message, 500);
        HasExternalAccountStatus = true;
        ExternalAccountStatusIsError = isError;
        ExternalAccountStatusIsSuccess = !isError;
    }

    private void ClearExternalAccountStatus()
    {
        ExternalAccountStatusMessage = string.Empty;
        HasExternalAccountStatus = false;
        ExternalAccountStatusIsError = false;
        ExternalAccountStatusIsSuccess = false;
    }

    private static int ToInt(decimal value)
    {
        if (value <= 0)
            return 0;

        if (value >= int.MaxValue)
            return int.MaxValue;

        return (int)decimal.Round(value);
    }

    private static string JavaSourceDisplayName(JavaDownloadSource source) =>
        source == JavaDownloadSource.Adoptium ? "Adoptium Temurin" : "Minecraft 官方";

    private void SetJavaDownloadStatus(string message, bool isError)
    {
        JavaDownloadStatusMessage = SensitiveDataRedactor.RedactAndTruncate(message, 700);
        HasJavaDownloadStatus = true;
        JavaDownloadStatusIsError = isError;
        JavaDownloadStatusIsSuccess = !isError;
    }

    private void SetSaveStatus(string message, bool isError)
    {
        SaveStatusMessage = message;
        HasSaveStatus = true;
        SaveStatusIsError = isError;
        SaveStatusIsSuccess = !isError;
    }

    private void ClearSaveStatus()
    {
        SaveStatusMessage = string.Empty;
        HasSaveStatus = false;
        SaveStatusIsError = false;
        SaveStatusIsSuccess = false;
    }
}
