using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;
using FoxesLauncher.Desktop.Services;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>
/// “设置”页：编辑并校验游戏目录、Java、离线玩家名、内存、版本隔离、下载源与启动选项（窗口分辨率、GC、额外 JVM 参数）。
/// 只有点击“保存设置”才会持久化；切换页面会丢弃未保存的修改。
/// </summary>
public sealed partial class SettingsPageViewModel : PageViewModelBase
{
    private readonly ISettingsService _settingsService;
    private readonly IJavaRuntimeProvider _javaRuntimeProvider;
    private readonly IAppPaths _appPaths;
    private readonly ILogger<SettingsPageViewModel> _logger;
    private bool _isSaving;

    public SettingsPageViewModel(
        ISettingsService settingsService,
        IJavaRuntimeProvider javaRuntimeProvider,
        IAppPaths appPaths,
        ILogger<SettingsPageViewModel> logger)
        : base(PageKeys.Settings)
    {
        _settingsService = settingsService;
        _javaRuntimeProvider = javaRuntimeProvider;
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

        GcModeOptions =
        [
            new(
                GameGcMode.G1,
                "G1GC（推荐）",
                "默认选择；吞吐与停顿较均衡，也是启动器此前一直使用的选项。"),
            new(
                GameGcMode.Zgc,
                "ZGC（低延迟）",
                "追求更低的停顿；需要 JDK 17 及以上（Java 21 可用），通常会占用更多内存。"),
            new(
                GameGcMode.Parallel,
                "ParallelGC（吞吐优先）",
                "适合更看重吞吐的场景；旧版 Java 兼容性较好。"),
            new(
                GameGcMode.Serial,
                "SerialGC（小内存/调试）",
                "单线程回收，适合很小内存或调试；现代客户端一般不建议。"),
            new(
                GameGcMode.JvmDefault,
                "不指定（由 JVM 决定）",
                "不额外传递 GC 参数，交给 JVM 默认策略（Java 21 默认通常是 G1）。")
        ];
        SelectedGcMode = GcModeOptions[0];
    }

    [ObservableProperty]
    public partial string GameDirectory { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string JavaExecutablePath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PlayerName { get; set; } = string.Empty;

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

    public IReadOnlyList<VersionIsolationOption> VersionIsolationOptions { get; }

    [ObservableProperty]
    public partial VersionIsolationOption SelectedVersionIsolation { get; set; } = null!;

    public IReadOnlyList<DownloadSourceOption> DownloadSourceOptions { get; }

    [ObservableProperty]
    public partial DownloadSourceOption SelectedDownloadSource { get; set; } = null!;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(ReloadCommand))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsDetectingJava { get; set; }

    [ObservableProperty]
    public partial string JavaDiscoveryDetail { get; set; } = "尚未检测 Java。";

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

    private bool CanSave() => !IsLoading && !_isSaving;

    private bool CanReload() => !IsLoading && !_isSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (_isSaving)
            return;

        _isSaving = true;
        SaveCommand.NotifyCanExecuteChanged();
        ReloadCommand.NotifyCanExecuteChanged();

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
        IsDetectingJava = true;
        JavaDiscoveryDetail = "正在检测本机 Java 运行时…";

        try
        {
            var runtimes = await _javaRuntimeProvider.DiscoverAsync();

            if (runtimes.Count == 0)
            {
                JavaDiscoveryDetail = "未检测到 Java 运行时。你可以安装 Java，或在上面填写 java 可执行文件的完整路径。";
                return;
            }

            var lines = runtimes
                .Take(5)
                .Select(runtime => $"• {runtime.DisplayName} — {runtime.ExecutablePath}")
                .ToList();

            if (runtimes.Count > lines.Count)
                lines.Add($"…以及另外 {runtimes.Count - lines.Count} 个运行时。");

            JavaDiscoveryDetail = $"已检测到 {runtimes.Count} 个 Java 运行时：\n" + string.Join("\n", lines);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "检测 Java 失败");
            JavaDiscoveryDetail = "检测 Java 时出错：" + exception.Message;
        }
        finally
        {
            IsDetectingJava = false;
        }
    }

    private void Apply(LauncherSettings settings)
    {
        GameDirectory = settings.GameDirectory;
        JavaExecutablePath = settings.JavaExecutablePath ?? string.Empty;
        PlayerName = settings.PlayerName;
        MinMemoryMb = settings.MinMemoryMb;
        MaxMemoryMb = settings.MaxMemoryMb;
        SelectedVersionIsolation = VersionIsolationOptions.FirstOrDefault(option => option.Mode == settings.VersionIsolationMode)
                                   ?? VersionIsolationOptions[0];
        SelectedDownloadSource = DownloadSourceOptions.FirstOrDefault(option => option.Mode == settings.DownloadSource)
                                 ?? DownloadSourceOptions[0];
        WindowWidth = settings.WindowWidth;
        WindowHeight = settings.WindowHeight;
        SelectedGcMode = GcModeOptions.FirstOrDefault(option => option.Mode == settings.GcMode) ?? GcModeOptions[0];
        AdditionalJvmArguments = settings.AdditionalJvmArguments ?? string.Empty;
    }

    private LauncherSettings BuildDraft() => new()
    {
        GameDirectory = GameDirectory,
        JavaExecutablePath = string.IsNullOrWhiteSpace(JavaExecutablePath) ? null : JavaExecutablePath,
        PlayerName = PlayerName,
        MinMemoryMb = ToInt(MinMemoryMb),
        MaxMemoryMb = ToInt(MaxMemoryMb),
        VersionIsolationMode = SelectedVersionIsolation.Mode,
        DownloadSource = SelectedDownloadSource.Mode,
        WindowWidth = ToInt(WindowWidth),
        WindowHeight = ToInt(WindowHeight),
        GcMode = SelectedGcMode.Mode,
        AdditionalJvmArguments = AdditionalJvmArguments ?? string.Empty
    };

    private static int ToInt(decimal value)
    {
        if (value <= 0)
            return 0;

        if (value >= int.MaxValue)
            return int.MaxValue;

        return (int)decimal.Round(value);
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
