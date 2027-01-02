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
/// 首页：展示本地环境概览，并承载“选择版本 → 离线/外置账号启动 → 查看日志”的纵向切片。
/// </summary>
public sealed partial class HomePageViewModel : PageViewModelBase
{
    private const int MaxLogLines = 400;

    private readonly IGameLauncher _launcher;
    private readonly IGameInstallService _installService;
    private readonly IGameInstanceService _instanceService;
    private readonly IModCatalogService _modCatalogService;
    private readonly IExternalShell _externalShell;
    private readonly IJavaRuntimeProvider _javaRuntimeProvider;
    private readonly IJavaInstallService _javaInstallService;
    private readonly ISettingsService _settingsService;
    private readonly IExternalAccountService _externalAccountService;
    private readonly IVersionLaunchOptionsService _versionLaunchOptionsService;
    private readonly INavigationService _navigation;
    private readonly ILogger<HomePageViewModel> _logger;

    private LauncherSettings _settings = LauncherSettings.CreateDefault(string.Empty);
    private IReadOnlyList<JavaRuntime> _javaRuntimes = [];
    private bool _settingsValid;
    private int _launchSessionId;
    private bool _exitObservedForCurrentLaunch;
    private readonly object _repairProgressGate = new();
    private int _preflightRequestId;
    private bool _preflightWarningShown;
    private bool _acceptRepairProgress;
    private int _modsRequestId;
    private readonly Dictionary<string, VersionLaunchOptions> _versionLaunchOptions = new(StringComparer.OrdinalIgnoreCase);
    private int _modrinthSearchRequestId;
    private int _modrinthVersionsRequestId;
    private int _modrinthUpdateRequestId;
    private int _modrinthDuplicateRequestId;
    private int _modrinthDependencyRequestId;
    private readonly object _javaDownloadProgressGate = new();
    private int _javaDownloadSession;
    private bool _acceptJavaDownloadProgress;
    private CancellationTokenSource? _javaDownloadCts;

    public HomePageViewModel(
        IGameLauncher launcher,
        IGameInstallService installService,
        IGameInstanceService instanceService,
        IModCatalogService modCatalogService,
        IExternalShell externalShell,
        IJavaRuntimeProvider javaRuntimeProvider,
        IJavaInstallService javaInstallService,
        ISettingsService settingsService,
        IExternalAccountService externalAccountService,
        IVersionLaunchOptionsService versionLaunchOptionsService,
        INavigationService navigation,
        ILogger<HomePageViewModel> logger)
        : base(PageKeys.Home)
    {
        _launcher = launcher;
        _installService = installService;
        _instanceService = instanceService;
        _modCatalogService = modCatalogService;
        _externalShell = externalShell;
        _javaRuntimeProvider = javaRuntimeProvider;
        _javaInstallService = javaInstallService;
        _settingsService = settingsService;
        _externalAccountService = externalAccountService;
        _versionLaunchOptionsService = versionLaunchOptionsService;
        _navigation = navigation;
        SelectedVersionLaunchGcMode = GcModeOptions[0];
        _logger = logger;
    }

    public ObservableCollection<VersionOptionViewModel> Versions { get; } = [];

    public ObservableCollection<LogLineViewModel> Logs { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyCanExecuteChangedFor(nameof(RepairResourcesCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenInstanceFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleModsPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenModsFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleVersionLaunchPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveVersionLaunchOptionsCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearVersionLaunchOverrideCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadJavaCommand))]
    [NotifyPropertyChangedFor(nameof(LaunchButtonText))]
    [NotifyPropertyChangedFor(nameof(SelectedVersionMeta))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyCanExecuteChangedFor(nameof(RepairResourcesCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenInstanceFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleModsPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenModsFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleVersionLaunchPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveVersionLaunchOptionsCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearVersionLaunchOverrideCommand))]
    [NotifyCanExecuteChangedFor(nameof(DownloadJavaCommand))]
    [NotifyPropertyChangedFor(nameof(LaunchButtonText))]
    [NotifyPropertyChangedFor(nameof(IsVersionSelectionEnabled))]
    public partial bool IsLaunching { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyCanExecuteChangedFor(nameof(RepairResourcesCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenInstanceFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleModsPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenModsFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleVersionLaunchPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveVersionLaunchOptionsCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearVersionLaunchOverrideCommand))]
    [NotifyPropertyChangedFor(nameof(LaunchButtonText))]
    public partial bool IsGameRunning { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyCanExecuteChangedFor(nameof(RepairResourcesCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenInstanceFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleModsPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenModsFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleVersionLaunchPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveVersionLaunchOptionsCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearVersionLaunchOverrideCommand))]
    [NotifyPropertyChangedFor(nameof(LaunchButtonText))]
    [NotifyPropertyChangedFor(nameof(IsVersionSelectionEnabled))]
    public partial bool IsRepairing { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyCanExecuteChangedFor(nameof(RepairResourcesCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenInstanceFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleModsPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenModsFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleVersionLaunchPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveVersionLaunchOptionsCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearVersionLaunchOverrideCommand))]
    [NotifyPropertyChangedFor(nameof(IsVersionSelectionEnabled))]
    public partial bool IsDeletingVersion { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyCanExecuteChangedFor(nameof(RepairResourcesCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleVersionLaunchPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveVersionLaunchOptionsCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearVersionLaunchOverrideCommand))]
    public partial bool IsConfirmingDelete { get; set; }

    [ObservableProperty]
    public partial string DeleteConfirmationText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyCanExecuteChangedFor(nameof(RepairResourcesCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenInstanceFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleModsPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenModsFolderCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmDeleteVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleVersionLaunchPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveVersionLaunchOptionsCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearVersionLaunchOverrideCommand))]
    [NotifyCanExecuteChangedFor(nameof(SearchModrinthCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDuplicatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDependenciesCommand))]
    [NotifyPropertyChangedFor(nameof(IsModrinthSupported))]
    [NotifyPropertyChangedFor(nameof(IsModrinthUnsupported))]
    [NotifyPropertyChangedFor(nameof(ModrinthLoaderHint))]
    [NotifyPropertyChangedFor(nameof(ModrinthFilterHint))]
    [NotifyPropertyChangedFor(nameof(ShowModrinthEmptyHint))]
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

    // ── 首页 Java 运行时一键下载（自动模式下缺少合适 Java 时显示） ──

    private static readonly int[] JavaDownloadMajors = [8, 17, 21, 25];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadJavaCommand))]
    [NotifyPropertyChangedFor(nameof(ShowJavaDownloadPanel))]
    [NotifyPropertyChangedFor(nameof(JavaDownloadHeadline))]
    [NotifyPropertyChangedFor(nameof(JavaDownloadDetail))]
    [NotifyPropertyChangedFor(nameof(JavaDownloadButtonText))]
    public partial bool NeedsJavaDownload { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadJavaCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelJavaDownloadCommand))]
    [NotifyPropertyChangedFor(nameof(ShowJavaDownloadPanel))]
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
    [NotifyPropertyChangedFor(nameof(ShowJavaDownloadPanel))]
    public partial bool HasJavaDownloadMessage { get; set; }

    [ObservableProperty]
    public partial string JavaDownloadMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool JavaDownloadMessageIsError { get; set; }

    [ObservableProperty]
    public partial bool JavaDownloadMessageIsSuccess { get; set; }

    public bool ShowJavaDownloadPanel => NeedsJavaDownload || IsDownloadingJava || HasJavaDownloadMessage;

    /// <summary>自动模式下缺少的 Java 应为哪个主版本：取版本要求，向上映射到可下载的 8 / 17 / 21 / 25；未知要求默认 21。</summary>
    public int? JavaDownloadTargetMajor
    {
        get
        {
            var required = SelectedVersion is { IsBroken: false } version ? version.Version.RequiredJavaMajor : null;
            if (required is not > 0)
                return 21;
            foreach (var major in JavaDownloadMajors)
            {
                if (major >= required.Value)
                    return major;
            }

            return null;
        }
    }

    public string JavaDownloadHeadline => NeedsJavaDownload ? "缺少可用的 Java 运行时" : "Java 运行时已就绪";

    public string JavaDownloadDetail
    {
        get
        {
            if (!NeedsJavaDownload)
                return "已找到满足当前版本的 Java；如需更换下载版本或手动指定路径，请前往设置。";

            var required = SelectedVersion is { IsBroken: false } version ? version.Version.RequiredJavaMajor : null;
            var target = JavaDownloadTargetMajor ?? 21;
            var source = _settings.JavaDownloadSource;
            var sourceLabel = JavaDownloadSourceLabel(source);
            var sizeLabel = source == JavaDownloadSource.Adoptium ? "约 50 MB" : "约 100 MB";
            return required is > 0
                ? $"所选版本需要 Java {required} 或更高版本，本机未找到合适的运行时。将下载 {sourceLabel} Java {target} 运行时（{sizeLabel}，写入启动器数据目录，不改动系统 Java），完成后自动选用。"
                : $"本机未检测到 Java 运行时。将下载 {sourceLabel} Java {target} 运行时（{sizeLabel}，写入启动器数据目录，不改动系统 Java），完成后自动选用。";
        }
    }

    public string JavaDownloadButtonText => IsDownloadingJava ? "正在下载…" : $"下载 Java {JavaDownloadTargetMajor ?? 21}";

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

    /// <summary>当前账号模式的简短标签，例如“离线模式”或“外置登录”。</summary>
    [ObservableProperty]
    public partial string AccountModeLabel { get; set; } = "离线模式";

    /// <summary>外置账号未登录或与设置不一致时的首页提示；离线模式为空。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAccountHint))]
    public partial string AccountHint { get; set; } = string.Empty;

    public bool HasAccountHint => !string.IsNullOrEmpty(AccountHint);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoLogs))]
    public partial bool HasLogs { get; set; }

    [ObservableProperty]
    public partial bool HasPreflightInfo { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyCanExecuteChangedFor(nameof(RepairResourcesCommand))]
    [NotifyPropertyChangedFor(nameof(ShowAutoRepairHint))]
    public partial bool PreflightHasErrors { get; set; }

    [ObservableProperty]
    public partial bool PreflightHasWarnings { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LaunchCommand))]
    [NotifyCanExecuteChangedFor(nameof(RepairResourcesCommand))]
    [NotifyPropertyChangedFor(nameof(ShowAutoRepairHint))]
    public partial bool PreflightCanRepair { get; set; }

    [ObservableProperty]
    public partial bool PreflightIsChecking { get; set; }

    [ObservableProperty]
    public partial string PreflightHeadline { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PreflightDetail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double RepairProgressPercent { get; set; }

    /// <summary>版本目录 mods 下的启用 jar 数量，例如“mods：53 个”或“mods：无”。</summary>
    [ObservableProperty]
    public partial string SelectedVersionModsLabel { get; set; } = string.Empty;

    public ObservableCollection<ModItemViewModel> Mods { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModsPanelButtonText))]
    [NotifyPropertyChangedFor(nameof(ShowNoModsHint))]
    [NotifyCanExecuteChangedFor(nameof(ToggleModsPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(SearchModrinthCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDuplicatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDependenciesCommand))]
    public partial bool IsModsPanelOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNoModsHint))]
    public partial bool HasMods { get; set; }

    [ObservableProperty]
    public partial string ModsPanelSummary { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNoModsHint))]
    public partial bool HasModsPanelError { get; set; }

    [ObservableProperty]
    public partial string ModsPanelError { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNoModsHint))]
    [NotifyCanExecuteChangedFor(nameof(SearchModrinthCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDuplicatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDependenciesCommand))]
    public partial bool IsLoadingMods { get; set; }

    public string ModsPanelButtonText => IsModsPanelOpen ? "收起 mod 列表" : "管理 mod";

    public bool ShowNoModsHint => IsModsPanelOpen && !HasMods && !IsLoadingMods && !HasModsPanelError;

    /// <summary>预检有可补全错误且开启了启动前自动补全时，在预检卡片中提示会先补全再启动。</summary>
    public bool ShowAutoRepairHint => _settings.AutoRepairBeforeLaunch && PreflightHasErrors && PreflightCanRepair;

    // ── Modrinth 搜索与安装（首页 Mod 管理面板内） ──

    public ObservableCollection<ModrinthProjectViewModel> ModrinthResults { get; } = [];

    [ObservableProperty]
    public partial string ModrinthSearchText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchModrinthCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDuplicatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDependenciesCommand))]
    [NotifyPropertyChangedFor(nameof(ModrinthSearchButtonText))]
    [NotifyPropertyChangedFor(nameof(ShowModrinthEmptyHint))]
    public partial bool IsSearchingModrinth { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchModrinthCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDuplicatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDependenciesCommand))]
    public partial bool IsInstallingModrinthMod { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowModrinthEmptyHint))]
    public partial bool HasSearchedModrinth { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowModrinthEmptyHint))]
    public partial bool HasModrinthResults { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowModrinthEmptyHint))]
    public partial bool HasModrinthSearchError { get; set; }

    [ObservableProperty]
    public partial string ModrinthSearchError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ModrinthMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasModrinthMessage { get; set; }

    [ObservableProperty]
    public partial bool ModrinthMessageIsError { get; set; }

    /// <summary>当前版本是否为支持 Modrinth 的加载器实例（Fabric / Quilt / Forge / NeoForge）。</summary>
    public bool IsModrinthSupported => SelectedVersion is { IsBroken: false } selected && IsSupportedModrinthLoader(selected.Version.Loader);

    public bool IsModrinthUnsupported => !IsModrinthSupported;

    public string ModrinthLoaderHint => IsModrinthSupported
        ? string.Empty
        : "当前版本未识别到受支持的 mod 加载器（Fabric / Quilt / Forge / NeoForge）；原版或其它加载器实例无法按加载器筛选并安装 Modrinth mod。";

    public string ModrinthFilterHint => SelectedVersion is { IsBroken: false } selected && IsSupportedModrinthLoader(selected.Version.Loader)
        ? $"筛选条件：{selected.LoaderLabel} · Minecraft {selected.Version.MinecraftVersion}；安装到 versions/{selected.Id}/mods；会自动安装必需依赖（不安装可选/嵌入依赖），不会覆盖同名文件。"
        : string.Empty;

    public string ModrinthSearchButtonText => IsSearchingModrinth ? "搜索中…" : "搜索";

    public bool ShowModrinthEmptyHint => HasSearchedModrinth && !IsSearchingModrinth && !HasModrinthSearchError && !HasModrinthResults && IsModrinthSupported;

    // ── 已安装 mod 的更新检查与安全更新（首页 Mod 管理面板内） ──

    public ObservableCollection<ModUpdateViewModel> ModrinthUpdates { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchModrinthCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDuplicatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDependenciesCommand))]
    [NotifyPropertyChangedFor(nameof(ModrinthUpdateButtonText))]
    public partial bool IsCheckingModrinthUpdates { get; set; }

    [ObservableProperty]
    public partial bool HasModrinthUpdates { get; set; }

    [ObservableProperty]
    public partial string ModrinthUpdateMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasModrinthUpdateMessage { get; set; }

    [ObservableProperty]
    public partial bool ModrinthUpdateMessageIsError { get; set; }

    public string ModrinthUpdateButtonText => IsCheckingModrinthUpdates ? "检查中…" : "检查更新";

    // ── 重复 mod（同一 Modrinth 项目多版本）检测与清理（首页 Mod 管理面板内） ──

    public ObservableCollection<ModDuplicateGroupViewModel> ModrinthDuplicates { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchModrinthCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDuplicatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDependenciesCommand))]
    [NotifyPropertyChangedFor(nameof(ModrinthDuplicateButtonText))]
    public partial bool IsCheckingModrinthDuplicates { get; set; }

    [ObservableProperty]
    public partial bool HasModrinthDuplicates { get; set; }

    [ObservableProperty]
    public partial string ModrinthDuplicateMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasModrinthDuplicateMessage { get; set; }

    [ObservableProperty]
    public partial bool ModrinthDuplicateMessageIsError { get; set; }

    public string ModrinthDuplicateButtonText => IsCheckingModrinthDuplicates ? "检测中…" : "检测重复 mod";

    // ── Modrinth 缺失依赖检查与补装（首页 Mod 管理面板内） ──

    public ObservableCollection<MissingDependencyViewModel> ModrinthMissingDependencies { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchModrinthCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDuplicatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckModrinthDependenciesCommand))]
    [NotifyPropertyChangedFor(nameof(ModrinthDependencyButtonText))]
    public partial bool IsCheckingModrinthDependencies { get; set; }

    [ObservableProperty]
    public partial bool HasModrinthMissingDependencies { get; set; }

    [ObservableProperty]
    public partial string ModrinthDependencyMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasModrinthDependencyMessage { get; set; }

    [ObservableProperty]
    public partial bool ModrinthDependencyMessageIsError { get; set; }

    public string ModrinthDependencyButtonText => IsCheckingModrinthDependencies ? "检测中…" : "检查依赖";

    public IReadOnlyList<GcModeOption> GcModeOptions { get; } = GcModeOption.CreateDefaults();

    /// <summary>当前版本生效的启动选项摘要（按版本覆盖或跟随全局），显示在快速启动卡片中。</summary>
    [ObservableProperty]
    public partial string SelectedVersionLaunchLabel { get; set; } = "启动选项：未选择版本";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VersionLaunchPanelButtonText))]
    public partial bool IsVersionLaunchPanelOpen { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearVersionLaunchOverrideCommand))]
    public partial bool HasVersionLaunchOverride { get; set; }

    [ObservableProperty]
    public partial string VersionLaunchPanelVersionLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string VersionLaunchPanelGlobalHint { get; set; } = string.Empty;

    [ObservableProperty]
    public partial decimal VersionLaunchMinMemoryMb { get; set; } = LauncherRules.DefaultMinMemoryMb;

    [ObservableProperty]
    public partial decimal VersionLaunchMaxMemoryMb { get; set; } = LauncherRules.DefaultMaxMemoryMb;

    [ObservableProperty]
    public partial decimal VersionLaunchWindowWidth { get; set; }

    [ObservableProperty]
    public partial decimal VersionLaunchWindowHeight { get; set; }

    /// <summary>全屏启动该版本；全屏时忽略窗口宽高。</summary>
    [ObservableProperty]
    public partial bool VersionLaunchFullscreen { get; set; }

    [ObservableProperty]
    public partial GcModeOption SelectedVersionLaunchGcMode { get; set; } = null!;

    [ObservableProperty]
    public partial string VersionLaunchAdditionalJvmArguments { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string VersionLaunchPanelError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasVersionLaunchPanelError { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleVersionLaunchPanelCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveVersionLaunchOptionsCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearVersionLaunchOverrideCommand))]
    [NotifyPropertyChangedFor(nameof(SaveVersionLaunchOptionsButtonText))]
    public partial bool IsSavingVersionLaunchOptions { get; set; }

    public string VersionLaunchPanelButtonText => IsVersionLaunchPanelOpen ? "收起设置" : "启动设置";

    public string SaveVersionLaunchOptionsButtonText => IsSavingVersionLaunchOptions ? "保存中…" : "保存此版本设置";

    public string LaunchButtonText => IsRepairing
        ? "正在补全资源…"
        : IsLaunching
            ? "正在启动…"
            : IsGameRunning
                ? "游戏运行中"
                : "启动游戏";

    public bool IsVersionSelectionEnabled => !IsLaunching && !IsRepairing && !IsDeletingVersion;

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

    [RelayCommand(CanExecute = nameof(CanOpenInstanceFolder))]
    private void OpenInstanceFolder()
    {
        var version = SelectedVersion;
        if (version is null || !_settingsValid)
            return;

        var versionDirectory = Path.Combine(_settings.GameDirectory, "versions", version.Id);
        var target = Directory.Exists(versionDirectory) ? versionDirectory : _settings.GameDirectory;

        try
        {
            _externalShell.OpenDirectory(target);
            _logger.LogInformation("已打开实例目录：{Directory}", target);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogWarning("打开实例目录失败：{ExceptionType}: {ExceptionMessage}", exception.GetType().Name, safeError);
            AddLog("打开实例目录失败：" + safeError, isError: true);
            SetStatus("打开实例目录失败：" + safeError, HomeStatusTone.Error);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRequestDelete))]
    private void RequestDeleteVersion()
    {
        var version = SelectedVersion;
        if (version is null)
            return;

        CloseVersionLaunchPanel();
        DeleteConfirmationText = $"确定删除版本“{version.Name}”吗？将把 versions/{version.Id} 目录移到游戏目录的 trash/ 回收站（可在「游戏版本」页恢复或永久删除），不会删除其它版本或 assets 文件；该版本的启动设置会保留。";
        IsConfirmingDelete = true;
    }

    [RelayCommand]
    private void CancelDeleteVersion()
    {
        IsConfirmingDelete = false;
        DeleteConfirmationText = string.Empty;
    }

    [RelayCommand(CanExecute = nameof(CanConfirmDelete))]
    private async Task ConfirmDeleteVersionAsync()
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken)
            return;

        IsDeletingVersion = true;
        IsConfirmingDelete = false;
        DeleteConfirmationText = string.Empty;
        AddLog($"正在删除版本 {version.Id} 的版本目录（移到回收站）…");

        try
        {
            var result = await _instanceService.TrashVersionAsync(_settings.GameDirectory, version.Id);
            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "删除版本失败。";
                AddLog("删除版本失败：" + message, isError: true);
                SetStatus("删除版本失败：" + message, HomeStatusTone.Error);
                return;
            }

            // 软删除：保留该版本的专属启动设置，恢复后继续生效；永久删除回收站条目时再清理。
            var entryName = string.IsNullOrEmpty(result.EntryName) ? version.Id : result.EntryName!;
            AddLog($"已删除版本 {version.Id}：已移到回收站 trash\\{entryName}（{result.FileCount} 个文件，{result.TotalBytes} 字节），可在「游戏版本」页恢复或永久删除。");
            await LoadAsync(isManualRefresh: false);
            SetStatus($"已删除版本 {version.Id}（已移到回收站，可在「游戏版本」页恢复）。", HomeStatusTone.Success);
        }
        catch (OperationCanceledException)
        {
            SetStatus("删除版本已取消。", HomeStatusTone.Warning);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(
                "删除版本时出现未处理的异常：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            AddLog("删除版本失败：" + safeError, isError: true);
            SetStatus("删除版本失败：" + safeError, HomeStatusTone.Error);
        }
        finally
        {
            IsDeletingVersion = false;
            LaunchCommand.NotifyCanExecuteChanged();
            RepairResourcesCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanToggleModsPanel))]
    private async Task ToggleModsPanelAsync()
    {
        if (IsModsPanelOpen)
        {
            CloseModsPanel();
            return;
        }

        CloseVersionLaunchPanel();
        IsModsPanelOpen = true;
        await ReloadModsAsync();
    }

    [RelayCommand(CanExecute = nameof(CanOpenModsFolder))]
    private void OpenModsFolder()
    {
        var version = SelectedVersion;
        if (version is null || !_settingsValid)
            return;

        var modsDirectory = Path.Combine(_settings.GameDirectory, "versions", version.Id, "mods");
        try
        {
            Directory.CreateDirectory(modsDirectory);
            _externalShell.OpenDirectory(modsDirectory);
            _logger.LogInformation("已打开 mods 目录：{Directory}", modsDirectory);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogWarning("打开 mods 目录失败：{ExceptionType}: {ExceptionMessage}", exception.GetType().Name, safeError);
            SetModsError("打开 mods 目录失败：" + safeError);
            SetStatus("打开 mods 目录失败：" + safeError, HomeStatusTone.Error);
        }
    }

    private bool CanToggleModsPanel() => CanOpenInstanceFolder();

    private bool CanOpenModsFolder() => CanOpenInstanceFolder();

    private async Task ReloadModsAsync()
    {
        var version = SelectedVersion;
        if (version is null || !_settingsValid)
        {
            ClearMods();
            return;
        }

        var generation = ++_modsRequestId;
        IsLoadingMods = true;
        ClearModsError();

        try
        {
            var mods = await _instanceService.ListModsAsync(_settings.GameDirectory, version.Id);
            if (generation != _modsRequestId || !IsModsPanelOpen)
                return;

            Mods.Clear();
            foreach (var mod in mods)
                Mods.Add(new ModItemViewModel(mod, ToggleModAsync, RequestDeleteModAsync, ConfirmDeleteModAsync, CancelDeleteMod));

            HasMods = Mods.Count > 0;
            var enabled = Mods.Count(mod => mod.IsEnabled);
            var disabled = Mods.Count - enabled;
            ModsPanelSummary = Mods.Count == 0
                ? string.Empty
                : $"共 {Mods.Count} 个 mod：{enabled} 个已启用，{disabled} 个已禁用。";
        }
        catch (Exception exception)
        {
            if (generation != _modsRequestId || !IsModsPanelOpen)
                return;

            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogWarning("读取 mod 列表失败：{ExceptionType}: {ExceptionMessage}", exception.GetType().Name, safeError);
            Mods.Clear();
            HasMods = false;
            ModsPanelSummary = string.Empty;
            SetModsError("读取 mod 列表失败：" + safeError);
        }
        finally
        {
            if (generation == _modsRequestId)
                IsLoadingMods = false;
        }
    }

    private async Task ToggleModAsync(ModItemViewModel item)
    {
        if (IsGameRunning || IsLaunching || IsRepairing || IsDeletingVersion || IsInstallingModrinthMod || IsCheckingModrinthUpdates || IsCheckingModrinthDuplicates || IsCheckingModrinthDependencies || SelectedVersion is null || !_settingsValid)
        {
            SetStatus("游戏运行中或正在处理其它操作，暂不能修改 mod。", HomeStatusTone.Warning);
            return;
        }

        var enabled = !item.IsEnabled;
        var versionId = SelectedVersion.Id;
        try
        {
            var result = await _instanceService.SetModEnabledAsync(_settings.GameDirectory, versionId, item.FileName, enabled);
            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "修改 mod 状态失败。";
                SetModsError(message);
                AddLog("修改 mod 失败：" + message, isError: true);
                SetStatus("修改 mod 失败：" + message, HomeStatusTone.Error);
                return;
            }

            ClearModsError();
            ResetModrinthUpdateState();
            ResetModrinthDuplicateState();
            ResetModrinthDependencyState();
            AddLog($"已{(enabled ? "启用" : "禁用")} mod：{item.DisplayName}（{result.FileName}）。");
            await ReloadModsAsync();
            await RefreshModsCountAsync(versionId);
            SetStatus($"已{(enabled ? "启用" : "禁用")} mod {item.DisplayName}。", HomeStatusTone.Success);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "修改 mod 状态时出现未处理的异常");
            SetModsError("修改 mod 失败：" + safeError);
            AddLog("修改 mod 失败：" + safeError, isError: true);
            SetStatus("修改 mod 失败：" + safeError, HomeStatusTone.Error);
        }
    }

    private Task RequestDeleteModAsync(ModItemViewModel item)
    {
        foreach (var mod in Mods)
            mod.IsConfirmingDelete = ReferenceEquals(mod, item);
        return Task.CompletedTask;
    }

    private async Task ConfirmDeleteModAsync(ModItemViewModel item)
    {
        if (IsGameRunning || IsLaunching || IsRepairing || IsDeletingVersion || IsInstallingModrinthMod || IsCheckingModrinthUpdates || IsCheckingModrinthDuplicates || IsCheckingModrinthDependencies || SelectedVersion is null || !_settingsValid)
        {
            item.IsConfirmingDelete = false;
            SetStatus("游戏运行中或正在处理其它操作，暂不能删除 mod。", HomeStatusTone.Warning);
            return;
        }

        var versionId = SelectedVersion.Id;
        try
        {
            var result = await _instanceService.DeleteModAsync(_settings.GameDirectory, versionId, item.FileName);
            if (!result.Succeeded)
            {
                item.IsConfirmingDelete = false;
                var message = result.ErrorMessage ?? "删除 mod 失败。";
                SetModsError(message);
                AddLog("删除 mod 失败：" + message, isError: true);
                SetStatus("删除 mod 失败：" + message, HomeStatusTone.Error);
                return;
            }

            ClearModsError();
            ResetModrinthUpdateState();
            ResetModrinthDuplicateState();
            ResetModrinthDependencyState();
            AddLog($"已删除 mod：{item.DisplayName}（{item.FileName}）。");
            await ReloadModsAsync();
            await RefreshModsCountAsync(versionId);
            SetStatus($"已删除 mod {item.DisplayName}。", HomeStatusTone.Success);
        }
        catch (Exception exception)
        {
            item.IsConfirmingDelete = false;
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "删除 mod 时出现未处理的异常");
            SetModsError("删除 mod 失败：" + safeError);
            AddLog("删除 mod 失败：" + safeError, isError: true);
            SetStatus("删除 mod 失败：" + safeError, HomeStatusTone.Error);
        }
    }

    private void CancelDeleteMod(ModItemViewModel item)
    {
        item.IsConfirmingDelete = false;
    }

    private async Task RefreshModsCountAsync(string versionId)
    {
        try
        {
            var count = await _instanceService.CountModsAsync(_settings.GameDirectory, versionId);
            if (SelectedVersion is not null && SelectedVersion.Id == versionId)
                SelectedVersionModsLabel = count > 0 ? $"mods：{count} 个" : "mods：无";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _logger.LogDebug("刷新 mod 数量失败：{ErrorType}", exception.GetType().Name);
        }
    }

    private void CloseModsPanel()
    {
        _modsRequestId++;
        IsModsPanelOpen = false;
        IsLoadingMods = false;
        ClearMods();
        ClearModsError();
        ResetModrinthSearchState();
        ResetModrinthUpdateState();
        ResetModrinthDuplicateState();
        ResetModrinthDependencyState();
    }

    private void ClearMods()
    {
        Mods.Clear();
        HasMods = false;
        ModsPanelSummary = string.Empty;
    }

    private void SetModsError(string message)
    {
        ModsPanelError = SensitiveDataRedactor.RedactAndTruncate(message, 400);
        HasModsPanelError = true;
    }

    private void ClearModsError()
    {
        ModsPanelError = string.Empty;
        HasModsPanelError = false;
    }

    private static bool IsSupportedModrinthLoader(GameLoaderKind loader) =>
        loader is GameLoaderKind.Fabric or GameLoaderKind.Quilt or GameLoaderKind.Forge or GameLoaderKind.NeoForge;

    private bool CanSearchModrinth() =>
        IsModsPanelOpen &&
        IsModrinthSupported &&
        !IsLoadingMods &&
        !IsSearchingModrinth &&
        !IsInstallingModrinthMod &&
        !IsCheckingModrinthUpdates &&
        !IsCheckingModrinthDuplicates &&
        !IsCheckingModrinthDependencies &&
        _settingsValid &&
        SelectedVersion is { IsBroken: false };

    [RelayCommand(CanExecute = nameof(CanSearchModrinth))]
    private async Task SearchModrinthAsync()
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsModrinthSupported || IsSearchingModrinth || IsInstallingModrinthMod || IsCheckingModrinthUpdates || IsCheckingModrinthDuplicates || IsCheckingModrinthDependencies)
            return;

        var query = (ModrinthSearchText ?? string.Empty).Trim();
        if (query.Length == 0)
        {
            SetModrinthMessage("请输入要搜索的 mod 名称或关键词（英文名通常更准确）。", isError: true);
            return;
        }

        if (query.Length > 80)
            query = query[..80];

        var generation = ++_modrinthSearchRequestId;
        _modrinthVersionsRequestId++;
        IsSearchingModrinth = true;
        HasModrinthSearchError = false;
        ModrinthSearchError = string.Empty;
        HasSearchedModrinth = false;
        ResetModrinthVersionItems();
        ModrinthResults.Clear();
        HasModrinthResults = false;
        ClearModrinthMessage();

        try
        {
            var projects = await _modCatalogService.SearchModsAsync(
                query,
                version.Version.MinecraftVersion,
                version.Version.Loader,
                limit: 8);
            if (generation != _modrinthSearchRequestId || !IsModsPanelOpen || SelectedVersion?.Id != version.Id)
                return;

            foreach (var project in projects)
                ModrinthResults.Add(new ModrinthProjectViewModel(project, InstallModrinthProjectAsync, ToggleModrinthVersionsAsync));

            HasModrinthResults = ModrinthResults.Count > 0;
            HasSearchedModrinth = true;
            _logger.LogInformation(
                "Modrinth 搜索完成：{Query}，加载器 {Loader}，Minecraft {MinecraftVersion}，结果 {Count} 项",
                query,
                version.Version.Loader,
                version.Version.MinecraftVersion,
                ModrinthResults.Count);
        }
        catch (Exception exception)
        {
            if (generation != _modrinthSearchRequestId || !IsModsPanelOpen || SelectedVersion?.Id != version.Id)
                return;

            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300);
            _logger.LogWarning("搜索 Modrinth 失败：{ExceptionType}: {ExceptionMessage}", exception.GetType().Name, safeError);
            ModrinthSearchError = safeError.StartsWith("搜索 Modrinth", StringComparison.Ordinal)
                ? safeError
                : "搜索 Modrinth 失败：" + safeError;
            HasModrinthSearchError = true;
            HasSearchedModrinth = false;
            HasModrinthResults = false;
        }
        finally
        {
            if (generation == _modrinthSearchRequestId)
                IsSearchingModrinth = false;
        }
    }

    private async Task InstallModrinthProjectAsync(ModrinthProjectViewModel item)
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsModrinthSupported || !IsModsPanelOpen)
            return;

        if (IsGameRunning || IsLaunching || IsRepairing || IsDeletingVersion || IsInstallingModrinthMod || IsCheckingModrinthUpdates || IsCheckingModrinthDuplicates || IsCheckingModrinthDependencies)
        {
            SetStatus("游戏运行中或正在处理其它操作，暂不能安装 mod。", HomeStatusTone.Warning);
            return;
        }

        if (item.IsInstalling || item.IsInstalled)
            return;

        item.IsInstalling = true;
        IsInstallingModrinthMod = true;
        ClearModrinthMessage();
        try
        {
            var result = await _modCatalogService.InstallLatestAsync(new ModInstallRequest
            {
                GameDirectory = _settings.GameDirectory,
                VersionId = version.Id,
                MinecraftVersion = version.Version.MinecraftVersion,
                Loader = version.Version.Loader,
                ProjectId = item.ProjectId,
                ProjectTitle = item.Title
            });

            if (SelectedVersion?.Id != version.Id || !IsModsPanelOpen)
                return;

            if (!result.Succeeded)
            {
                await ApplyModrinthInstallFailureAsync(version, item.Title, result);
                return;
            }

            item.IsInstalled = true;
            await ApplyModrinthInstallSuccessAsync(version, item.Title, result);
        }
        catch (Exception exception)
        {
            ApplyModrinthInstallException(item.Title, item.ProjectId, exception);
        }
        finally
        {
            item.IsInstalling = false;
            IsInstallingModrinthMod = false;
        }
    }

    private async Task InstallModrinthVersionAsync(ModrinthProjectViewModel project, ModrinthVersionViewModel versionItem)
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsModrinthSupported || !IsModsPanelOpen)
            return;

        if (IsGameRunning || IsLaunching || IsRepairing || IsDeletingVersion || IsInstallingModrinthMod || IsCheckingModrinthUpdates || IsCheckingModrinthDuplicates || IsCheckingModrinthDependencies)
        {
            SetStatus("游戏运行中或正在处理其它操作，暂不能安装 mod。", HomeStatusTone.Warning);
            return;
        }

        if (versionItem.IsInstalling || versionItem.IsInstalled)
            return;

        versionItem.IsInstalling = true;
        IsInstallingModrinthMod = true;
        ClearModrinthMessage();
        try
        {
            var result = await _modCatalogService.InstallSpecificVersionAsync(new ModVersionInstallRequest
            {
                GameDirectory = _settings.GameDirectory,
                VersionId = version.Id,
                MinecraftVersion = version.Version.MinecraftVersion,
                Loader = version.Version.Loader,
                ProjectId = project.ProjectId,
                ProjectTitle = project.Title,
                ModVersionId = versionItem.VersionId
            });

            if (SelectedVersion?.Id != version.Id || !IsModsPanelOpen)
                return;

            if (!result.Succeeded)
            {
                await ApplyModrinthInstallFailureAsync(version, project.Title, result);
                return;
            }

            versionItem.IsInstalled = true;
            await ApplyModrinthInstallSuccessAsync(version, project.Title, result);
        }
        catch (Exception exception)
        {
            ApplyModrinthInstallException(project.Title, project.ProjectId, exception);
        }
        finally
        {
            versionItem.IsInstalling = false;
            IsInstallingModrinthMod = false;
        }
    }

    /// <summary>展开/收起某个搜索结果的兼容历史版本列表；切换项目、关闭面板或重新搜索会丢弃过期结果。</summary>
    private async Task ToggleModrinthVersionsAsync(ModrinthProjectViewModel item)
    {
        if (item.IsVersionListOpen)
        {
            item.IsVersionListOpen = false;
            item.IsLoadingVersions = false;
            _modrinthVersionsRequestId++;
            return;
        }

        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsModrinthSupported || !IsModsPanelOpen)
            return;

        foreach (var other in ModrinthResults)
        {
            if (!ReferenceEquals(other, item))
            {
                other.IsVersionListOpen = false;
                other.IsLoadingVersions = false;
            }
        }

        var generation = ++_modrinthVersionsRequestId;
        item.IsVersionListOpen = true;
        item.IsLoadingVersions = true;
        item.HasVersionError = false;
        item.VersionError = string.Empty;
        item.Versions.Clear();
        item.HasVersions = false;

        try
        {
            var versions = await _modCatalogService.GetVersionsAsync(
                item.ProjectId,
                version.Version.MinecraftVersion,
                version.Version.Loader,
                limit: 10);
            if (generation != _modrinthVersionsRequestId || !IsModsPanelOpen || SelectedVersion?.Id != version.Id || !ModrinthResults.Contains(item))
                return;

            foreach (var summary in versions)
                item.Versions.Add(new ModrinthVersionViewModel(summary, vm => InstallModrinthVersionAsync(item, vm)));
            item.HasVersions = item.Versions.Count > 0;
            _logger.LogInformation(
                "Modrinth 版本列表：{Project}，加载器 {Loader}，Minecraft {MinecraftVersion}，共 {Count} 项",
                item.Title,
                version.Version.Loader,
                version.Version.MinecraftVersion,
                item.Versions.Count);
        }
        catch (Exception exception)
        {
            if (generation != _modrinthVersionsRequestId || !IsModsPanelOpen || SelectedVersion?.Id != version.Id || !ModrinthResults.Contains(item))
                return;

            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300);
            _logger.LogWarning(
                "获取 Modrinth 版本列表失败：{ProjectId}：{ExceptionType}: {ExceptionMessage}",
                item.ProjectId,
                exception.GetType().Name,
                safeError);
            item.VersionError = safeError.StartsWith("获取 Modrinth 版本列表", StringComparison.Ordinal) ||
                                safeError.StartsWith("Modrinth", StringComparison.Ordinal)
                ? safeError
                : "获取 Modrinth 版本列表失败：" + safeError;
            item.HasVersionError = true;
            item.HasVersions = false;
        }
        finally
        {
            if (generation == _modrinthVersionsRequestId)
                item.IsLoadingVersions = false;
        }
    }

    private async Task ApplyModrinthInstallFailureAsync(VersionOptionViewModel version, string title, ModInstallResult result)
    {
        var message = result.ErrorMessage ?? "安装 mod 失败。";
        var installedDependencies = result.Dependencies.Where(dependency => dependency.Succeeded).ToList();
        var dependencyNote = installedDependencies.Count == 0
            ? string.Empty
            : " 已安装的必需依赖：" + string.Join("、", installedDependencies.Select(dependency => dependency.AlreadyInstalled
                ? $"{dependency.Title}（已存在）"
                : $"{dependency.Title} {dependency.VersionNumber}")) + "。";
        SetModrinthMessage($"安装 {title} 失败：{message}{dependencyNote}", isError: true);
        AddLog($"安装 Modrinth mod 失败：{title}：{message}", isError: true);
        SetStatus("安装 mod 失败：" + message, HomeStatusTone.Error);
        if (installedDependencies.Count > 0)
        {
            // 根 mod 失败或某个依赖失败时，之前已成功安装的依赖仍保留；刷新列表与数量以反映磁盘状态。
            ResetModrinthUpdateState();
            ResetModrinthDuplicateState();
            ResetModrinthDependencyState();
            await ReloadModsAsync();
            await RefreshModsCountAsync(version.Id);
        }
    }

    private async Task ApplyModrinthInstallSuccessAsync(VersionOptionViewModel version, string title, ModInstallResult result)
    {
        ResetModrinthUpdateState();
        ResetModrinthDuplicateState();
        ResetModrinthDependencyState();
        var dependencySummary = BuildModrinthDependencySummary(result.Dependencies);
        var summary = result.AlreadyInstalled
            ? $"mods 目录中已存在相同文件 {result.FileName}，未重复下载。"
            : $"已安装 {title} {result.VersionNumber}（{result.FileName}，{FormatModByteSize(result.BytesDownloaded)}）。";
        SetModrinthMessage(summary + dependencySummary, isError: false);
        if (result.AlreadyInstalled)
            AddLog($"Modrinth：{title} 已存在相同文件 {result.FileName}，跳过下载。");
        else
            AddLog($"已从 Modrinth 安装 mod：{title} {result.VersionNumber}（{result.FileName}，{result.BytesDownloaded} 字节）。");
        foreach (var dependency in result.Dependencies)
        {
            AddLog(dependency.AlreadyInstalled
                ? $"Modrinth 必需依赖 {dependency.Title} 已存在，跳过下载：{dependency.FileName}。"
                : $"已从 Modrinth 安装必需依赖：{dependency.Title} {dependency.VersionNumber}（{dependency.FileName}）。");
        }

        var dependencyCount = result.Dependencies.Count;
        SetStatus(
            result.AlreadyInstalled
                ? (dependencyCount > 0
                    ? $"mod {title} 已存在；必需依赖 {dependencyCount} 个已就绪。"
                    : $"mod {title} 已存在，未重复下载。")
                : (dependencyCount > 0
                    ? $"已安装 mod：{title} {result.VersionNumber}（含 {dependencyCount} 个必需依赖）。"
                    : $"已安装 mod：{title} {result.VersionNumber}。"),
            HomeStatusTone.Success);
        await ReloadModsAsync();
        await RefreshModsCountAsync(version.Id);
    }

    private void ApplyModrinthInstallException(string title, string projectId, Exception exception)
    {
        var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
        _logger.LogError(exception, "安装 Modrinth mod 时出现未处理的异常：{ProjectId}", projectId);
        SetModrinthMessage($"安装 {title} 失败：{safeError}", isError: true);
        AddLog("安装 Modrinth mod 失败：" + safeError, isError: true);
        SetStatus("安装 mod 失败：" + safeError, HomeStatusTone.Error);
    }

    private static string BuildModrinthDependencySummary(IReadOnlyList<ModDependencyInstallResult> dependencies)
    {
        if (dependencies.Count == 0)
            return string.Empty;

        var parts = dependencies.Select(dependency => dependency.AlreadyInstalled
            ? $"{dependency.Title}（已存在）"
            : $"{dependency.Title} {dependency.VersionNumber}");
        return " 必需依赖：" + string.Join("、", parts) + "；可选/嵌入依赖不会自动安装，请按 mod 说明处理。";
    }

    private void SetModrinthMessage(string message, bool isError)
    {
        ModrinthMessage = SensitiveDataRedactor.RedactAndTruncate(message, 400);
        ModrinthMessageIsError = isError;
        HasModrinthMessage = true;
    }

    private void ClearModrinthMessage()
    {
        ModrinthMessage = string.Empty;
        ModrinthMessageIsError = false;
        HasModrinthMessage = false;
    }

    private void ResetModrinthSearchState()
    {
        _modrinthSearchRequestId++;
        _modrinthVersionsRequestId++;
        ResetModrinthVersionItems();
        ModrinthResults.Clear();
        HasModrinthResults = false;
        HasSearchedModrinth = false;
        HasModrinthSearchError = false;
        ModrinthSearchError = string.Empty;
        IsSearchingModrinth = false;
        ModrinthSearchText = string.Empty;
        ClearModrinthMessage();
    }

    /// <summary>收起并停止所有搜索结果的历史版本加载；配合请求编号丢弃在途结果。</summary>
    private void ResetModrinthVersionItems()
    {
        foreach (var item in ModrinthResults)
        {
            item.IsVersionListOpen = false;
            item.IsLoadingVersions = false;
        }
    }

    private bool CanCheckModrinthUpdates() =>
        IsModsPanelOpen &&
        IsModrinthSupported &&
        !IsLoadingMods &&
        !IsSearchingModrinth &&
        !IsInstallingModrinthMod &&
        !IsCheckingModrinthUpdates &&
        !IsCheckingModrinthDuplicates &&
        !IsCheckingModrinthDependencies &&
        _settingsValid &&
        SelectedVersion is { IsBroken: false };

    private bool CanCheckModrinthDuplicates() =>
        IsModsPanelOpen &&
        IsModrinthSupported &&
        !IsLoadingMods &&
        !IsSearchingModrinth &&
        !IsInstallingModrinthMod &&
        !IsCheckingModrinthUpdates &&
        !IsCheckingModrinthDuplicates &&
        !IsCheckingModrinthDependencies &&
        _settingsValid &&
        SelectedVersion is { IsBroken: false };

    private bool CanCheckModrinthDependencies() =>
        IsModsPanelOpen &&
        IsModrinthSupported &&
        !IsLoadingMods &&
        !IsSearchingModrinth &&
        !IsInstallingModrinthMod &&
        !IsCheckingModrinthUpdates &&
        !IsCheckingModrinthDuplicates &&
        !IsCheckingModrinthDependencies &&
        _settingsValid &&
        SelectedVersion is { IsBroken: false };

    [RelayCommand(CanExecute = nameof(CanCheckModrinthUpdates))]
    private async Task CheckModrinthUpdatesAsync()
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsModrinthSupported || !IsModsPanelOpen || IsSearchingModrinth || IsInstallingModrinthMod || IsCheckingModrinthUpdates || IsCheckingModrinthDuplicates || IsCheckingModrinthDependencies)
            return;

        var generation = ++_modrinthUpdateRequestId;
        IsCheckingModrinthUpdates = true;
        ModrinthUpdates.Clear();
        HasModrinthUpdates = false;
        ClearModrinthUpdateMessage();

        try
        {
            var result = await _modCatalogService.CheckUpdatesAsync(new ModUpdateCheckRequest
            {
                GameDirectory = _settings.GameDirectory,
                VersionId = version.Id,
                MinecraftVersion = version.Version.MinecraftVersion,
                Loader = version.Version.Loader
            });
            if (generation != _modrinthUpdateRequestId || !IsModsPanelOpen || SelectedVersion?.Id != version.Id)
                return;

            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "检查 Modrinth 更新失败。";
                SetModrinthUpdateMessage(message, isError: true);
                AddLog("检查 Modrinth 更新失败：" + message, isError: true);
                SetStatus("检查 Modrinth 更新失败：" + message, HomeStatusTone.Error);
                return;
            }

            foreach (var update in result.Updates)
                ModrinthUpdates.Add(new ModUpdateViewModel(update, UpdateModrinthAsync));

            HasModrinthUpdates = ModrinthUpdates.Count > 0;
            var counts = $"已检查 {result.ScannedCount} 个已启用 jar，识别 {result.IdentifiedCount} 个 Modrinth mod";
            if (HasModrinthUpdates)
            {
                SetModrinthUpdateMessage($"发现 {ModrinthUpdates.Count} 个可用更新（{counts}）。", isError: false);
                AddLog($"Modrinth 更新检查完成：发现 {ModrinthUpdates.Count} 个可用更新（{counts}）。");
                SetStatus($"发现 {ModrinthUpdates.Count} 个 mod 可用更新。", HomeStatusTone.Success);
            }
            else
            {
                SetModrinthUpdateMessage($"未发现可用更新：{counts}。", isError: false);
                AddLog($"Modrinth 更新检查完成：未发现可用更新（{counts}）。");
                SetStatus("未发现 Modrinth mod 可用更新。", HomeStatusTone.Success);
            }
        }
        catch (Exception exception)
        {
            if (generation != _modrinthUpdateRequestId || !IsModsPanelOpen || SelectedVersion?.Id != version.Id)
                return;

            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300);
            _logger.LogWarning("检查 Modrinth 更新失败：{ExceptionType}: {ExceptionMessage}", exception.GetType().Name, safeError);
            var message = safeError.StartsWith("检查 Modrinth 更新", StringComparison.Ordinal)
                ? safeError
                : "检查 Modrinth 更新失败：" + safeError;
            SetModrinthUpdateMessage(message, isError: true);
            AddLog("检查 Modrinth 更新失败：" + safeError, isError: true);
            SetStatus(message, HomeStatusTone.Error);
        }
        finally
        {
            if (generation == _modrinthUpdateRequestId)
                IsCheckingModrinthUpdates = false;
        }
    }

    private async Task UpdateModrinthAsync(ModUpdateViewModel item)
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsModrinthSupported || !IsModsPanelOpen)
            return;

        if (IsGameRunning || IsLaunching || IsRepairing || IsDeletingVersion || IsInstallingModrinthMod || IsCheckingModrinthUpdates || IsCheckingModrinthDuplicates || IsCheckingModrinthDependencies)
        {
            SetStatus("游戏运行中或正在处理其它操作，暂不能更新 mod。", HomeStatusTone.Warning);
            return;
        }

        if (item.IsUpdating || item.IsUpdated)
            return;

        item.IsUpdating = true;
        IsInstallingModrinthMod = true;
        try
        {
            var result = await _modCatalogService.UpdateInstalledAsync(new ModUpdateRequest
            {
                GameDirectory = _settings.GameDirectory,
                VersionId = version.Id,
                MinecraftVersion = version.Version.MinecraftVersion,
                Loader = version.Version.Loader,
                ProjectId = item.ProjectId,
                ProjectTitle = item.Title,
                CurrentFileName = item.CurrentFileName,
                CurrentSha1 = item.CurrentSha1,
                ExpectedLatestSha1 = item.LatestFileSha1
            });

            if (SelectedVersion?.Id != version.Id || !IsModsPanelOpen)
                return;

            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "更新 mod 失败。";
                SetModrinthUpdateMessage($"更新 {item.Title} 失败：{message}", isError: true);
                AddLog($"更新 Modrinth mod 失败：{item.Title}：{message}", isError: true);
                SetStatus("更新 mod 失败：" + message, HomeStatusTone.Error);
                ResetModrinthDuplicateState();
                ResetModrinthDependencyState();
                // 更新可能已替换或移除部分文件，刷新列表与数量以反映磁盘状态；保留条目以便重试或重新检查。
                await ReloadModsAsync();
                await RefreshModsCountAsync(version.Id);
                return;
            }

            item.IsUpdated = true;
            var summary = result.NewFileAlreadyPresent
                ? $"已更新 {item.Title} 至 {result.VersionNumber}：mods 目录中已存在新文件 {result.NewFileName}，旧文件 {result.OldFileName} 已移除。"
                : $"已更新 {item.Title} 至 {result.VersionNumber}（{result.NewFileName}，{FormatModByteSize(result.BytesDownloaded)}），旧文件 {result.OldFileName} 已移除。";
            SetModrinthUpdateMessage(summary, isError: false);
            AddLog($"已更新 Modrinth mod：{item.Title}：{result.OldFileName} → {result.NewFileName}（{result.VersionNumber}，{result.BytesDownloaded} 字节）。");
            SetStatus($"已更新 mod {item.Title} 至 {result.VersionNumber}。", HomeStatusTone.Success);
            ResetModrinthDuplicateState();
            ResetModrinthDependencyState();
            await ReloadModsAsync();
            await RefreshModsCountAsync(version.Id);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "更新 Modrinth mod 时出现未处理的异常：{ProjectId}", item.ProjectId);
            SetModrinthUpdateMessage($"更新 {item.Title} 失败：{safeError}", isError: true);
            AddLog("更新 Modrinth mod 失败：" + safeError, isError: true);
            SetStatus("更新 mod 失败：" + safeError, HomeStatusTone.Error);
        }
        finally
        {
            item.IsUpdating = false;
            IsInstallingModrinthMod = false;
        }
    }

    private void SetModrinthUpdateMessage(string message, bool isError)
    {
        ModrinthUpdateMessage = SensitiveDataRedactor.RedactAndTruncate(message, 400);
        ModrinthUpdateMessageIsError = isError;
        HasModrinthUpdateMessage = true;
    }

    private void ClearModrinthUpdateMessage()
    {
        ModrinthUpdateMessage = string.Empty;
        ModrinthUpdateMessageIsError = false;
        HasModrinthUpdateMessage = false;
    }

    private void ResetModrinthUpdateState()
    {
        _modrinthUpdateRequestId++;
        ModrinthUpdates.Clear();
        HasModrinthUpdates = false;
        IsCheckingModrinthUpdates = false;
        ClearModrinthUpdateMessage();
    }

    [RelayCommand(CanExecute = nameof(CanCheckModrinthDuplicates))]
    private async Task CheckModrinthDuplicatesAsync()
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsModrinthSupported || !IsModsPanelOpen || IsSearchingModrinth || IsInstallingModrinthMod || IsCheckingModrinthUpdates || IsCheckingModrinthDuplicates || IsCheckingModrinthDependencies)
            return;

        var generation = ++_modrinthDuplicateRequestId;
        IsCheckingModrinthDuplicates = true;
        ModrinthDuplicates.Clear();
        HasModrinthDuplicates = false;
        ClearModrinthDuplicateMessage();

        try
        {
            var result = await _modCatalogService.CheckDuplicatesAsync(new ModDuplicateCheckRequest
            {
                GameDirectory = _settings.GameDirectory,
                VersionId = version.Id
            });
            if (generation != _modrinthDuplicateRequestId || !IsModsPanelOpen || SelectedVersion?.Id != version.Id)
                return;

            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "检查 Modrinth 重复 mod 失败。";
                SetModrinthDuplicateMessage(message, isError: true);
                AddLog("检查 Modrinth 重复 mod 失败：" + message, isError: true);
                SetStatus("检查重复 mod 失败：" + message, HomeStatusTone.Error);
                return;
            }

            foreach (var group in result.Groups)
                ModrinthDuplicates.Add(new ModDuplicateGroupViewModel(group, RequestDeleteDuplicateModAsync, ConfirmDeleteDuplicateModAsync, CancelDeleteDuplicateMod));

            HasModrinthDuplicates = ModrinthDuplicates.Count > 0;
            var counts = $"已扫描 {result.ScannedCount} 个已启用 jar，识别 {result.IdentifiedCount} 个 Modrinth mod";
            if (HasModrinthDuplicates)
            {
                SetModrinthDuplicateMessage($"发现 {ModrinthDuplicates.Count} 组重复 mod（{counts}）：同一 mod 的多个版本可能让加载器报重复 mod 错误，建议每组只保留一个版本。", isError: false);
                AddLog($"Modrinth 重复 mod 检查完成：发现 {ModrinthDuplicates.Count} 组重复（{counts}）。");
                SetStatus($"发现 {ModrinthDuplicates.Count} 组重复 mod。", HomeStatusTone.Warning);
            }
            else
            {
                SetModrinthDuplicateMessage($"未发现重复 mod：{counts}。", isError: false);
                AddLog($"Modrinth 重复 mod 检查完成：未发现重复（{counts}）。");
                SetStatus("未发现重复 mod。", HomeStatusTone.Success);
            }
        }
        catch (Exception exception)
        {
            if (generation != _modrinthDuplicateRequestId || !IsModsPanelOpen || SelectedVersion?.Id != version.Id)
                return;

            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300);
            _logger.LogWarning("检查 Modrinth 重复 mod 失败：{ExceptionType}: {ExceptionMessage}", exception.GetType().Name, safeError);
            var message = safeError.StartsWith("检查 Modrinth 重复 mod", StringComparison.Ordinal) || safeError.StartsWith("Modrinth", StringComparison.Ordinal)
                ? safeError
                : "检查 Modrinth 重复 mod 失败：" + safeError;
            SetModrinthDuplicateMessage(message, isError: true);
            AddLog("检查 Modrinth 重复 mod 失败：" + safeError, isError: true);
            SetStatus(message, HomeStatusTone.Error);
        }
        finally
        {
            if (generation == _modrinthDuplicateRequestId)
                IsCheckingModrinthDuplicates = false;
        }
    }

    private Task RequestDeleteDuplicateModAsync(ModDuplicateFileViewModel item)
    {
        foreach (var group in ModrinthDuplicates)
            foreach (var file in group.Files)
                file.IsConfirmingDelete = ReferenceEquals(file, item);
        return Task.CompletedTask;
    }

    private async Task ConfirmDeleteDuplicateModAsync(ModDuplicateFileViewModel item)
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsModrinthSupported || !IsModsPanelOpen)
            return;

        if (IsGameRunning || IsLaunching || IsRepairing || IsDeletingVersion || IsInstallingModrinthMod || IsCheckingModrinthUpdates || IsCheckingModrinthDuplicates || IsCheckingModrinthDependencies)
        {
            item.IsConfirmingDelete = false;
            SetStatus("游戏运行中或正在处理其它操作，暂不能删除 mod。", HomeStatusTone.Warning);
            return;
        }

        var group = ModrinthDuplicates.FirstOrDefault(candidate => candidate.Files.Contains(item));
        if (group is null)
            return;

        try
        {
            var result = await _instanceService.DeleteModAsync(_settings.GameDirectory, version.Id, item.FileName);
            if (SelectedVersion?.Id != version.Id || !IsModsPanelOpen)
                return;

            if (!result.Succeeded)
            {
                item.IsConfirmingDelete = false;
                var message = result.ErrorMessage ?? "删除 mod 失败。";
                SetModrinthDuplicateMessage($"删除重复 mod 文件 {item.FileName} 失败：{message}", isError: true);
                AddLog("删除重复 mod 文件失败：" + message, isError: true);
                SetStatus("删除 mod 失败：" + message, HomeStatusTone.Error);
                return;
            }

            ClearModsError();
            ResetModrinthUpdateState();
            ResetModrinthDependencyState();
            group.Files.Remove(item);
            var remaining = group.Files.Count;
            if (remaining < 2)
            {
                ModrinthDuplicates.Remove(group);
                HasModrinthDuplicates = ModrinthDuplicates.Count > 0;
            }
            else
            {
                group.RefreshSummary();
            }

            if (remaining == 1)
                SetModrinthDuplicateMessage($"已删除重复 mod 文件 {item.FileName}；{group.Title} 仅保留 {group.Files[0].FileName}。", isError: false);
            else if (remaining >= 2)
                SetModrinthDuplicateMessage($"已删除重复 mod 文件 {item.FileName}；{group.Title} 仍有 {remaining} 个版本。", isError: false);
            else
                SetModrinthDuplicateMessage($"已删除重复 mod 文件 {item.FileName}。", isError: false);
            AddLog($"已删除重复 mod 文件：{item.FileName}（{group.Title}）。");
            await ReloadModsAsync();
            await RefreshModsCountAsync(version.Id);
            SetStatus($"已删除重复 mod 文件 {item.FileName}。", HomeStatusTone.Success);
        }
        catch (Exception exception)
        {
            if (SelectedVersion?.Id != version.Id || !IsModsPanelOpen)
                return;
            item.IsConfirmingDelete = false;
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "删除重复 mod 文件时出现未处理的异常");
            SetModrinthDuplicateMessage($"删除重复 mod 文件 {item.FileName} 失败：{safeError}", isError: true);
            AddLog("删除重复 mod 文件失败：" + safeError, isError: true);
            SetStatus("删除 mod 失败：" + safeError, HomeStatusTone.Error);
        }
    }

    private void CancelDeleteDuplicateMod(ModDuplicateFileViewModel item)
    {
        item.IsConfirmingDelete = false;
    }

    private void SetModrinthDuplicateMessage(string message, bool isError)
    {
        ModrinthDuplicateMessage = SensitiveDataRedactor.RedactAndTruncate(message, 400);
        ModrinthDuplicateMessageIsError = isError;
        HasModrinthDuplicateMessage = true;
    }

    private void ClearModrinthDuplicateMessage()
    {
        ModrinthDuplicateMessage = string.Empty;
        ModrinthDuplicateMessageIsError = false;
        HasModrinthDuplicateMessage = false;
    }

    private void ResetModrinthDuplicateState()
    {
        _modrinthDuplicateRequestId++;
        ModrinthDuplicates.Clear();
        HasModrinthDuplicates = false;
        IsCheckingModrinthDuplicates = false;
        ClearModrinthDuplicateMessage();
    }

    [RelayCommand(CanExecute = nameof(CanCheckModrinthDependencies))]
    private async Task CheckModrinthDependenciesAsync()
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsModrinthSupported || !IsModsPanelOpen || IsSearchingModrinth || IsInstallingModrinthMod || IsCheckingModrinthUpdates || IsCheckingModrinthDuplicates || IsCheckingModrinthDependencies)
            return;

        var generation = ++_modrinthDependencyRequestId;
        IsCheckingModrinthDependencies = true;
        ModrinthMissingDependencies.Clear();
        HasModrinthMissingDependencies = false;
        ClearModrinthDependencyMessage();

        try
        {
            var result = await _modCatalogService.CheckDependenciesAsync(new ModDependencyCheckRequest
            {
                GameDirectory = _settings.GameDirectory,
                VersionId = version.Id,
                MinecraftVersion = version.Version.MinecraftVersion,
                Loader = version.Version.Loader
            });
            if (generation != _modrinthDependencyRequestId || !IsModsPanelOpen || SelectedVersion?.Id != version.Id)
                return;

            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "检查 Modrinth 依赖失败。";
                SetModrinthDependencyMessage(message, isError: true);
                AddLog("检查 Modrinth 依赖失败：" + message, isError: true);
                SetStatus("检查依赖失败：" + message, HomeStatusTone.Error);
                return;
            }

            foreach (var missing in result.MissingDependencies)
                ModrinthMissingDependencies.Add(new MissingDependencyViewModel(missing, InstallMissingDependencyAsync));

            HasModrinthMissingDependencies = ModrinthMissingDependencies.Count > 0;
            var counts = $"已扫描 {result.ScannedCount} 个已启用 jar，识别 {result.IdentifiedCount} 个 Modrinth mod";
            if (HasModrinthMissingDependencies)
            {
                SetModrinthDependencyMessage($"发现 {ModrinthMissingDependencies.Count} 个缺失的必需依赖（{counts}）：缺少依赖的 mod 可能无法正常加载，建议补装。", isError: false);
                AddLog($"Modrinth 依赖检查完成：发现 {ModrinthMissingDependencies.Count} 个缺失的必需依赖（{counts}）。");
                SetStatus($"发现 {ModrinthMissingDependencies.Count} 个缺失的必需依赖。", HomeStatusTone.Warning);
            }
            else
            {
                SetModrinthDependencyMessage($"未发现缺失的必需依赖：{counts}。", isError: false);
                AddLog($"Modrinth 依赖检查完成：未发现缺失的必需依赖（{counts}）。");
                SetStatus("未发现缺失的依赖。", HomeStatusTone.Success);
            }
        }
        catch (Exception exception)
        {
            if (generation != _modrinthDependencyRequestId || !IsModsPanelOpen || SelectedVersion?.Id != version.Id)
                return;

            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300);
            _logger.LogWarning("检查 Modrinth 依赖失败：{ExceptionType}: {ExceptionMessage}", exception.GetType().Name, safeError);
            var message = safeError.StartsWith("检查 Modrinth 依赖", StringComparison.Ordinal) || safeError.StartsWith("Modrinth", StringComparison.Ordinal)
                ? safeError
                : "检查 Modrinth 依赖失败：" + safeError;
            SetModrinthDependencyMessage(message, isError: true);
            AddLog("检查 Modrinth 依赖失败：" + safeError, isError: true);
            SetStatus(message, HomeStatusTone.Error);
        }
        finally
        {
            if (generation == _modrinthDependencyRequestId)
                IsCheckingModrinthDependencies = false;
        }
    }

    private async Task InstallMissingDependencyAsync(MissingDependencyViewModel item)
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsModrinthSupported || !IsModsPanelOpen)
            return;

        if (IsGameRunning || IsLaunching || IsRepairing || IsDeletingVersion || IsInstallingModrinthMod || IsCheckingModrinthUpdates || IsCheckingModrinthDuplicates || IsCheckingModrinthDependencies)
        {
            SetStatus("游戏运行中或正在处理其它操作，暂不能安装 mod。", HomeStatusTone.Warning);
            return;
        }

        if (item.IsInstalling || item.IsInstalled)
            return;

        item.IsInstalling = true;
        IsInstallingModrinthMod = true;
        ClearModrinthDependencyMessage();
        try
        {
            var result = await _modCatalogService.InstallMissingDependencyAsync(new ModMissingDependencyInstallRequest
            {
                GameDirectory = _settings.GameDirectory,
                VersionId = version.Id,
                MinecraftVersion = version.Version.MinecraftVersion,
                Loader = version.Version.Loader,
                ProjectId = item.ProjectId,
                ProjectTitle = item.Title,
                PinnedVersionId = item.PinnedVersionId
            });
            if (SelectedVersion?.Id != version.Id || !IsModsPanelOpen)
                return;

            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "安装缺失依赖失败。";
                var installedDependencies = result.Dependencies.Where(dependency => dependency.Succeeded).ToList();
                var dependencyNote = installedDependencies.Count == 0
                    ? string.Empty
                    : " 已安装的必需依赖：" + string.Join("、", installedDependencies.Select(dependency => dependency.AlreadyInstalled
                        ? $"{dependency.Title}（已存在）"
                        : $"{dependency.Title} {dependency.VersionNumber}")) + "。";
                SetModrinthDependencyMessage($"安装缺失依赖 {item.Title} 失败：{message}{dependencyNote}", isError: true);
                AddLog($"安装缺失依赖失败：{item.Title}：{message}", isError: true);
                SetStatus("安装 mod 失败：" + message, HomeStatusTone.Error);
                if (installedDependencies.Count > 0)
                {
                    // 根依赖失败但部分必需依赖已安装：刷新列表/数量并清理过期的重复与更新状态。
                    ResetModrinthUpdateState();
                    ResetModrinthDuplicateState();
                    await ReloadModsAsync();
                    await RefreshModsCountAsync(version.Id);
                }
                return;
            }

            item.IsInstalled = true;
            var dependencySummary = BuildModrinthDependencySummary(result.Dependencies);
            var summary = result.AlreadyInstalled
                ? $"mods 目录中已存在相同文件 {result.FileName}，未重复下载。"
                : $"已安装缺失依赖 {item.Title} {result.VersionNumber}（{result.FileName}，{FormatModByteSize(result.BytesDownloaded)}）。";
            SetModrinthDependencyMessage(summary + dependencySummary, isError: false);
            if (result.AlreadyInstalled)
                AddLog($"缺失依赖 {item.Title} 已存在相同文件 {result.FileName}，跳过下载。");
            else
                AddLog($"已从 Modrinth 安装缺失依赖：{item.Title} {result.VersionNumber}（{result.FileName}，{result.BytesDownloaded} 字节）。");
            foreach (var dependency in result.Dependencies)
            {
                AddLog(dependency.AlreadyInstalled
                    ? $"Modrinth 必需依赖 {dependency.Title} 已存在，跳过下载：{dependency.FileName}。"
                    : $"已从 Modrinth 安装必需依赖：{dependency.Title} {dependency.VersionNumber}（{dependency.FileName}）。");
            }

            var dependencyCount = result.Dependencies.Count;
            SetStatus(
                result.AlreadyInstalled
                    ? (dependencyCount > 0
                        ? $"缺失依赖 {item.Title} 已存在；必需依赖 {dependencyCount} 个已就绪。"
                        : $"缺失依赖 {item.Title} 已存在，未重复下载。")
                    : (dependencyCount > 0
                        ? $"已安装缺失依赖：{item.Title} {result.VersionNumber}（含 {dependencyCount} 个必需依赖）。"
                        : $"已安装缺失依赖：{item.Title} {result.VersionNumber}。"),
                HomeStatusTone.Success);
            ResetModrinthUpdateState();
            ResetModrinthDuplicateState();
            await ReloadModsAsync();
            await RefreshModsCountAsync(version.Id);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "安装缺失依赖时出现未处理的异常：{ProjectId}", item.ProjectId);
            SetModrinthDependencyMessage($"安装缺失依赖 {item.Title} 失败：{safeError}", isError: true);
            AddLog("安装缺失依赖失败：" + safeError, isError: true);
            SetStatus("安装 mod 失败：" + safeError, HomeStatusTone.Error);
        }
        finally
        {
            item.IsInstalling = false;
            IsInstallingModrinthMod = false;
        }
    }

    private void SetModrinthDependencyMessage(string message, bool isError)
    {
        ModrinthDependencyMessage = SensitiveDataRedactor.RedactAndTruncate(message, 400);
        ModrinthDependencyMessageIsError = isError;
        HasModrinthDependencyMessage = true;
    }

    private void ClearModrinthDependencyMessage()
    {
        ModrinthDependencyMessage = string.Empty;
        ModrinthDependencyMessageIsError = false;
        HasModrinthDependencyMessage = false;
    }

    private void ResetModrinthDependencyState()
    {
        _modrinthDependencyRequestId++;
        ModrinthMissingDependencies.Clear();
        HasModrinthMissingDependencies = false;
        IsCheckingModrinthDependencies = false;
        ClearModrinthDependencyMessage();
    }

    private static string FormatModByteSize(long bytes) => bytes switch
    {
        >= 1024 * 1024 => $"{bytes / 1024d / 1024d:F1} MB",
        >= 1024 => $"{bytes / 1024d:F0} KB",
        _ => $"{bytes} B"
    };

    private bool CanEditVersionLaunchOptions() =>
        !IsLoading &&
        !IsLaunching &&
        !IsRepairing &&
        !IsDeletingVersion &&
        _settingsValid &&
        SelectedVersion is { IsBroken: false } selected &&
        InstallRequestValidator.IsSafeVersionId(selected.Id);

    private bool CanSaveVersionLaunchOptions() => CanEditVersionLaunchOptions() && !IsSavingVersionLaunchOptions;

    private bool CanClearVersionLaunchOverride() => CanSaveVersionLaunchOptions() && HasVersionLaunchOverride;

    [RelayCommand(CanExecute = nameof(CanEditVersionLaunchOptions))]
    private void ToggleVersionLaunchPanel()
    {
        if (IsVersionLaunchPanelOpen)
        {
            CloseVersionLaunchPanel();
            return;
        }

        OpenVersionLaunchPanel();
    }

    [RelayCommand(CanExecute = nameof(CanSaveVersionLaunchOptions))]
    private async Task SaveVersionLaunchOptionsAsync()
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken)
            return;

        var draft = VersionLaunchOptionsValidator.Normalize(BuildVersionLaunchDraft());
        var errors = VersionLaunchOptionsValidator.Validate(draft);
        if (errors.Count > 0)
        {
            SetVersionLaunchPanelError(string.Join(" ", errors));
            return;
        }

        IsSavingVersionLaunchOptions = true;
        try
        {
            await _versionLaunchOptionsService.SaveAsync(version.Id, draft);
            if (SelectedVersion?.Id != version.Id)
                return;

            _versionLaunchOptions[version.Id] = draft;
            ApplyVersionLaunchFields(draft);
            ClearVersionLaunchPanelError();
            UpdateVersionLaunchState();
            SetStatus($"已为版本 {version.Id} 保存启动设置。", HomeStatusTone.Success);
            AddLog($"已为版本 {version.Id} 保存启动设置：{DescribeLaunchOptions(draft)}。");
            _logger.LogInformation(
                "已保存版本 {VersionId} 的启动设置：内存 {MinMemoryMb}–{MaxMemoryMb} MB，GC {GcMode}，窗口 {WindowWidth}×{WindowHeight}，额外 JVM 参数 {ArgumentCount} 项",
                version.Id,
                draft.MinMemoryMb,
                draft.MaxMemoryMb,
                draft.GcMode,
                draft.WindowWidth,
                draft.WindowHeight,
                LauncherRules.ParseAdditionalJvmArguments(draft.AdditionalJvmArguments).Count);
        }
        catch (SettingsValidationException exception)
        {
            SetVersionLaunchPanelError(string.Join(" ", exception.Errors));
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogWarning(
                "保存版本 {VersionId} 的启动设置失败：{ExceptionType}: {ExceptionMessage}",
                version.Id,
                exception.GetType().Name,
                safeError);
            SetVersionLaunchPanelError("保存启动设置失败：" + safeError);
            SetStatus("保存启动设置失败：" + safeError, HomeStatusTone.Error);
        }
        finally
        {
            IsSavingVersionLaunchOptions = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanClearVersionLaunchOverride))]
    private async Task ClearVersionLaunchOverrideAsync()
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken)
            return;

        IsSavingVersionLaunchOptions = true;
        try
        {
            await _versionLaunchOptionsService.DeleteAsync(version.Id);
            if (SelectedVersion?.Id != version.Id)
                return;

            _versionLaunchOptions.Remove(version.Id);
            ApplyVersionLaunchFields(VersionLaunchOptions.FromSettings(_settings));
            ClearVersionLaunchPanelError();
            UpdateVersionLaunchState();
            SetStatus($"已清除版本 {version.Id} 的启动设置，恢复为全局设置。", HomeStatusTone.Success);
            AddLog($"已清除版本 {version.Id} 的启动设置，恢复使用全局启动选项。");
            _logger.LogInformation("已清除版本 {VersionId} 的启动设置，恢复使用全局启动选项", version.Id);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogWarning(
                "清除版本 {VersionId} 的启动设置失败：{ExceptionType}: {ExceptionMessage}",
                version.Id,
                exception.GetType().Name,
                safeError);
            SetVersionLaunchPanelError("清除启动设置失败：" + safeError);
            SetStatus("清除启动设置失败：" + safeError, HomeStatusTone.Error);
        }
        finally
        {
            IsSavingVersionLaunchOptions = false;
        }
    }

    private async Task LoadVersionLaunchOptionsAsync()
    {
        try
        {
            var loaded = await _versionLaunchOptionsService.LoadAsync();
            _versionLaunchOptions.Clear();
            foreach (var (versionId, options) in loaded)
                _versionLaunchOptions[versionId] = options;
        }
        catch (Exception exception)
        {
            // 读取按版本设置失败不应阻止首页加载；按没有覆盖处理。
            _versionLaunchOptions.Clear();
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogWarning(
                "读取按版本启动设置失败：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
        }
    }

    private void UpdateVersionLaunchState()
    {
        var global = VersionLaunchOptions.FromSettings(_settings);
        VersionLaunchPanelGlobalHint = "全局启动选项：" + DescribeLaunchOptions(global) + "。";

        var selected = SelectedVersion;
        if (selected is null)
        {
            HasVersionLaunchOverride = false;
            SelectedVersionLaunchLabel = "启动选项：未选择版本";
            return;
        }

        if (_versionLaunchOptions.TryGetValue(selected.Id, out var overrideOptions))
        {
            HasVersionLaunchOverride = true;
            SelectedVersionLaunchLabel = "启动选项：按版本覆盖 · " + DescribeLaunchOptions(overrideOptions);
        }
        else
        {
            HasVersionLaunchOverride = false;
            SelectedVersionLaunchLabel = "启动选项：跟随全局 · " + DescribeLaunchOptions(global);
        }
    }

    private void OpenVersionLaunchPanel()
    {
        var version = SelectedVersion;
        if (version is null || version.IsBroken)
            return;

        IsConfirmingDelete = false;
        DeleteConfirmationText = string.Empty;
        CloseModsPanel();

        var options = _versionLaunchOptions.TryGetValue(version.Id, out var stored)
            ? stored
            : VersionLaunchOptions.FromSettings(_settings);

        ApplyVersionLaunchFields(options);
        ClearVersionLaunchPanelError();
        VersionLaunchPanelVersionLabel = $"当前版本：{version.Id}";
        UpdateVersionLaunchState();
        IsVersionLaunchPanelOpen = true;
    }

    private void CloseVersionLaunchPanel()
    {
        IsVersionLaunchPanelOpen = false;
        ClearVersionLaunchPanelError();
        VersionLaunchPanelVersionLabel = string.Empty;
    }

    private void ApplyVersionLaunchFields(VersionLaunchOptions options)
    {
        VersionLaunchMinMemoryMb = options.MinMemoryMb;
        VersionLaunchMaxMemoryMb = options.MaxMemoryMb;
        VersionLaunchWindowWidth = options.WindowWidth;
        VersionLaunchWindowHeight = options.WindowHeight;
        VersionLaunchFullscreen = options.LaunchFullscreen;
        SelectedVersionLaunchGcMode = GcModeOptions.FirstOrDefault(option => option.Mode == options.GcMode) ?? GcModeOptions[0];
        VersionLaunchAdditionalJvmArguments = options.AdditionalJvmArguments ?? string.Empty;
    }

    private VersionLaunchOptions BuildVersionLaunchDraft() => new()
    {
        MinMemoryMb = ToInt(VersionLaunchMinMemoryMb),
        MaxMemoryMb = ToInt(VersionLaunchMaxMemoryMb),
        WindowWidth = ToInt(VersionLaunchWindowWidth),
        WindowHeight = ToInt(VersionLaunchWindowHeight),
        LaunchFullscreen = VersionLaunchFullscreen,
        GcMode = SelectedVersionLaunchGcMode.Mode,
        AdditionalJvmArguments = VersionLaunchAdditionalJvmArguments ?? string.Empty
    };

    private void SetVersionLaunchPanelError(string message)
    {
        VersionLaunchPanelError = SensitiveDataRedactor.RedactAndTruncate(message, 400);
        HasVersionLaunchPanelError = true;
    }

    private void ClearVersionLaunchPanelError()
    {
        VersionLaunchPanelError = string.Empty;
        HasVersionLaunchPanelError = false;
    }

    private VersionLaunchOptions ResolveEffectiveLaunchOptions(string versionId) =>
        _versionLaunchOptions.TryGetValue(versionId, out var stored)
            ? stored
            : VersionLaunchOptions.FromSettings(_settings);

    private static string DescribeLaunchOptions(VersionLaunchOptions options)
    {
        var window = options.LaunchFullscreen
            ? "全屏"
            : options.WindowWidth > 0 && options.WindowHeight > 0
                ? $"{options.WindowWidth}×{options.WindowHeight}"
                : "游戏默认";
        var argumentCount = LauncherRules.ParseAdditionalJvmArguments(options.AdditionalJvmArguments).Count;
        return $"内存 {options.MinMemoryMb}–{options.MaxMemoryMb} MB，GC {DescribeGcMode(options.GcMode)}，窗口 {window}，额外 JVM 参数 {argumentCount} 项";
    }

    private static string DescribeGcMode(GameGcMode mode) => mode switch
    {
        GameGcMode.G1 => "G1",
        GameGcMode.Zgc => "ZGC",
        GameGcMode.Parallel => "Parallel",
        GameGcMode.Serial => "Serial",
        GameGcMode.JvmDefault => "不指定",
        _ => mode.ToString()
    };

    private static int ToInt(decimal value)
    {
        if (value <= 0)
            return 0;
        if (value >= int.MaxValue)
            return int.MaxValue;
        return (int)decimal.Round(value);
    }

    private bool CanLaunch() =>
        !IsLoading &&
        IsAccountReady() &&
        !IsLaunching &&
        !IsGameRunning &&
        !IsRepairing &&
        !IsDeletingVersion &&
        !IsConfirmingDelete &&
        _settingsValid &&
        (!PreflightHasErrors || (_settings.AutoRepairBeforeLaunch && PreflightCanRepair)) &&
        SelectedVersion is { IsBroken: false };

    private bool IsAccountReady() =>
        _settings.AccountMode != AccountMode.ExternalYggdrasil || IsExternalAccountSessionMatching();

    private bool IsExternalAccountSessionMatching()
    {
        var session = _externalAccountService.CurrentSession;
        return session is not null &&
               string.Equals(
                   ExternalAccountRules.NormalizeAuthServer(session.AuthServer),
                   ExternalAccountRules.NormalizeAuthServer(_settings.ExternalAuthServer),
                   StringComparison.OrdinalIgnoreCase) &&
               string.Equals(
                   ExternalAccountRules.NormalizeEmail(session.Email),
                   ExternalAccountRules.NormalizeEmail(_settings.ExternalEmail),
                   StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateAccountState()
    {
        var session = _externalAccountService.CurrentSession;
        if (_settings.AccountMode == AccountMode.ExternalYggdrasil)
        {
            AccountModeLabel = "外置登录";
            if (session is null)
            {
                PlayerNameLabel = "外置账号 · 未登录";
                AccountHint = "外置账号尚未登录：请到「设置」→「账号」登录后再启动。";
            }
            else if (!IsExternalAccountSessionMatching())
            {
                PlayerNameLabel = "外置账号 · 未就绪";
                AccountHint = "外置账号信息已变更：请到「设置」→「账号」重新登录后再启动。";
            }
            else
            {
                PlayerNameLabel = $"外置账号 · {session.PlayerName}";
                AccountHint = string.Empty;
            }
        }
        else
        {
            AccountModeLabel = "离线模式";
            PlayerNameLabel = $"离线玩家 · {_settings.PlayerName}";
            AccountHint = string.Empty;
        }
    }

    private bool CanRepair() =>
        !IsLoading &&
        !IsLaunching &&
        !IsGameRunning &&
        !IsRepairing &&
        !IsDeletingVersion &&
        !IsConfirmingDelete &&
        _settingsValid &&
        PreflightCanRepair &&
        SelectedVersion is { IsBroken: false };

    private bool CanOpenInstanceFolder() =>
        !IsLoading &&
        !IsLaunching &&
        !IsRepairing &&
        !IsDeletingVersion &&
        _settingsValid &&
        SelectedVersion is not null;

    private bool CanRequestDelete() =>
        !IsLoading &&
        !IsLaunching &&
        !IsGameRunning &&
        !IsRepairing &&
        !IsDeletingVersion &&
        _settingsValid &&
        SelectedVersion is { IsBroken: false };

    private bool CanConfirmDelete() => CanRequestDelete() && IsConfirmingDelete;

    private async Task LoadAsync(bool isManualRefresh)
    {
        if (IsLoading)
            return;

        IsLoading = true;
        ClearJavaDownloadMessage();
        CloseModsPanel();
        CloseVersionLaunchPanel();

        if (!IsLaunching && !IsGameRunning)
            SetStatus("正在读取本地环境…", HomeStatusTone.Neutral);

        try
        {
            _settings = await _settingsService.LoadAsync();
            OnPropertyChanged(nameof(ShowAutoRepairHint));
            await LoadVersionLaunchOptionsAsync();
            var errors = LauncherSettingsValidator.Validate(_settings);
            _settingsValid = errors.Count == 0;

            UpdateAccountState();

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

            _javaRuntimes = await ProbeConfiguredJavaAsync(await javaTask);
            var versions = await versionsTask;

            var newVersions = versions.Select(version => new VersionOptionViewModel(version)).ToList();
            Versions.Clear();
            foreach (var version in newVersions)
                Versions.Add(version);

            HasVersions = Versions.Count > 0;

            var selected = newVersions.FirstOrDefault(version => version.Id == previousId && !version.IsBroken)
                           ?? newVersions.FirstOrDefault(version => !version.IsBroken)
                           ?? newVersions.FirstOrDefault();
            SelectedVersion = selected;
            UpdateVersionLaunchState();

            VersionsHeadline = $"{newVersions.Count} 个版本";
            var brokenCount = newVersions.Count(version => version.IsBroken);
            VersionsDetail = newVersions.Count == 0
                ? "未发现已安装版本"
                : brokenCount > 0
                    ? $"其中 {brokenCount} 个版本无法启动"
                    : "已安装并可启动";

            UpdateJavaDisplay();

            _preflightWarningShown = false;

            if (!_settingsValid)
            {
                SetStatus("设置需要修正：" + string.Join(" ", errors), HomeStatusTone.Error);
                ClearPreflightState();
            }
            else if (!IsLaunching && !IsGameRunning && !IsRepairing)
            {
                var selectedJava = ResolveSelectedJava();
                var javaTooOld = selectedJava is not null &&
                                 SelectedVersion?.Version.RequiredJavaMajor is int required &&
                                 selectedJava.MajorVersion < required;

                if (_javaRuntimes.Count == 0)
                {
                    SetStatus(
                        NeedsJavaDownload
                            ? $"未检测到 Java 运行时，可点击「下载 Java {JavaDownloadTargetMajor ?? 21}」安装托管 Java 运行时后再启动。"
                            : "未检测到 Java 运行时，请在设置中指定 Java 路径后再启动。",
                        HomeStatusTone.Warning);
                }
                else if (javaTooOld)
                {
                    SetStatus(
                        NeedsJavaDownload
                            ? $"当前 Java 版本低于所选版本的要求，可点击「下载 Java {JavaDownloadTargetMajor ?? 21}」安装托管 Java 运行时，或在设置中指定合适的 Java。"
                            : "当前 Java 版本低于所选版本的要求，请在设置中指定合适的 Java。",
                        HomeStatusTone.Warning);
                }
                else if (Versions.Count == 0)
                    SetStatus("未发现已安装的游戏版本，请检查游戏目录后重新检测。", HomeStatusTone.Warning);
                else if (SelectedVersion is { IsBroken: true })
                    SetStatus("选中的版本文件不完整，无法启动。请修复版本文件或重新安装该版本。", HomeStatusTone.Warning);
                else if (isManualRefresh)
                    SetStatus("环境已重新检测，选择版本后即可启动。", HomeStatusTone.Success);
                else
                    SetStatus("环境已就绪，选择版本后即可启动。", HomeStatusTone.Success);

                if (gameDirectoryValid && SelectedVersion is { IsBroken: false })
                {
                    await RefreshPreflightAsync(updateStatus: false);
                    if (PreflightHasErrors)
                    {
                        SetStatus(
                            PreflightCanRepair
                                ? BuildRepairablePreflightStatusMessage()
                                : "启动前检查未通过，请根据提示处理后再启动。",
                            HomeStatusTone.Warning);
                        _preflightWarningShown = true;
                    }
                }
                else
                {
                    ClearPreflightState();
                }

                if (!IsAccountReady())
                    SetStatus(AccountHint, HomeStatusTone.Warning);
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
            _versionLaunchOptions.Clear();
            CloseVersionLaunchPanel();
            UpdateVersionLaunchState();
            ClearPreflightState();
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
            RepairResourcesCommand.NotifyCanExecuteChanged();
            OpenInstanceFolderCommand.NotifyCanExecuteChanged();
            RequestDeleteVersionCommand.NotifyCanExecuteChanged();
            ConfirmDeleteVersionCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanRepair))]
    private async Task RepairResourcesAsync()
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

        await RunRepairAsync(selected, autoRepair: false);
    }

    /// <summary>启动流程中尝试自动补全；返回是否可以继续启动。</summary>
    private async Task<bool> TryAutoRepairBeforeLaunchAsync(VersionOptionViewModel selected)
    {
        // 重新做一次预检，避免使用可能过期的首页状态（例如文件在界面外被删除或损坏）。
        await RefreshPreflightAsync(updateStatus: false);
        if (!PreflightHasErrors)
            return true;

        if (!PreflightCanRepair)
        {
            SetStatus("启动前检查未通过，请根据提示处理后再启动。", HomeStatusTone.Error);
            return false;
        }

        AddLog("启动前检查发现缺少运行文件，已开启自动补全：先补全资源，再启动游戏。");
        var repaired = await RunRepairAsync(selected, autoRepair: true);
        if (!repaired)
        {
            if (!StatusIsError)
            {
                SetStatus(
                    "资源自动补全后仍未通过启动前检查：" + (PreflightDetail.Length > 0 ? PreflightDetail : "请检查启动前检查结果。"),
                    HomeStatusTone.Warning);
            }

            return false;
        }

        SetStatus("资源已自动补全，正在启动游戏…", HomeStatusTone.Neutral);
        return true;
    }

    /// <summary>
    /// 补全缺失或损坏的资源并重新预检。手动按钮与启动前自动补全共用；
    /// 返回是否补全成功且预检通过。
    /// </summary>
    private async Task<bool> RunRepairAsync(VersionOptionViewModel selected, bool autoRepair)
    {
        IsRepairing = true;
        RepairProgressPercent = 0;
        PreflightIsChecking = false;
        PreflightHeadline = "正在补全资源…";
        PreflightDetail = "正在准备下载缺失或损坏的文件…";
        AddLog(autoRepair
            ? $"启动前自动补全 {selected.Id} 的缺失资源…"
            : $"开始补全 {selected.Id} 的缺失资源…");

        // Progress<T> 异步投递，甚至可能与完成代码并发；补全结束后迟到的进度不能覆盖重新检查的结果。
        lock (_repairProgressGate)
        {
            _acceptRepairProgress = true;
        }

        var progress = new Progress<InstallProgress>(entry =>
        {
            lock (_repairProgressGate)
            {
                if (!_acceptRepairProgress || !IsRepairing)
                    return;

                RepairProgressPercent = Math.Clamp(entry.Fraction * 100, 0, 100);
                PreflightHeadline = "正在补全资源…";
                PreflightDetail = entry.Message;
            }
        });

        try
        {
            var result = await _installService.CompleteResourcesAsync(
                new CompleteResourcesRequest
                {
                    GameDirectory = _settings.GameDirectory,
                    VersionId = selected.Id,
                    DownloadSource = _settings.DownloadSource
                },
                progress);
            lock (_repairProgressGate)
            {
                _acceptRepairProgress = false;
            }

            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "补全资源失败。";
                AddLog((autoRepair ? "启动前自动补全失败：" : "补全资源失败：") + message, isError: true);
                SetStatus((autoRepair ? "启动前自动补全失败：" : "补全资源失败：") + message, HomeStatusTone.Error);
                return false;
            }

            AddLog($"资源补全完成：新增 {result.DownloadedFiles} 个文件，跳过 {result.SkippedFiles} 个已有文件。");
            await RefreshPreflightAsync(updateStatus: false);

            if (PreflightHasErrors)
            {
                if (!autoRepair)
                {
                    SetStatus(
                        "资源补全后仍有问题：" + (PreflightDetail.Length > 0 ? PreflightDetail : "请检查启动前检查结果。"),
                        HomeStatusTone.Warning);
                }

                return false;
            }

            if (!autoRepair)
            {
                SetStatus(
                    $"资源已补全（新增 {result.DownloadedFiles} 个文件），可以启动游戏了。",
                    HomeStatusTone.Success);
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            SetStatus(autoRepair ? "启动前自动补全已取消，未启动游戏。" : "资源补全已取消。", HomeStatusTone.Warning);
            return false;
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(
                "补全资源时出现未处理的异常：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            AddLog((autoRepair ? "启动前自动补全失败：" : "补全资源失败：") + safeError, isError: true);
            SetStatus((autoRepair ? "启动前自动补全失败：" : "补全资源失败：") + safeError, HomeStatusTone.Error);
            return false;
        }
        finally
        {
            lock (_repairProgressGate)
            {
                _acceptRepairProgress = false;
            }

            IsRepairing = false;
            RepairProgressPercent = 0;
            LaunchCommand.NotifyCanExecuteChanged();
            RepairResourcesCommand.NotifyCanExecuteChanged();
        }
    }

    private async Task RefreshPreflightAsync(bool updateStatus = true)
    {
        var version = SelectedVersion;
        var generation = ++_preflightRequestId;

        if (version is null ||
            version.IsBroken ||
            !_settingsValid ||
            string.IsNullOrWhiteSpace(_settings.GameDirectory) ||
            !Path.IsPathFullyQualified(_settings.GameDirectory))
        {
            ClearPreflightState();
            return;
        }

        PreflightIsChecking = true;
        PreflightHasErrors = false;
        PreflightHasWarnings = false;
        PreflightCanRepair = false;
        PreflightHeadline = "正在检查启动环境…";
        PreflightDetail = "核对客户端、运行库与资源索引";

        var modsTask = _instanceService.CountModsAsync(_settings.GameDirectory, version.Id);

        try
        {
            var result = await _launcher.CheckPreflightAsync(new LaunchPreflightRequest
            {
                GameDirectory = _settings.GameDirectory,
                VersionId = version.Id,
                VersionIsolationMode = _settings.VersionIsolationMode
            });

            if (generation != _preflightRequestId)
                return;

            HasPreflightInfo = true;
            PreflightHasErrors = result.HasErrors;
            PreflightHasWarnings = result.HasWarnings;
            PreflightCanRepair = result.CanRepair;
            PreflightHeadline = BuildPreflightHeadline(result);
            PreflightDetail = BuildPreflightDetail(result);
            _logger.LogDebug(
                "启动前检查完成：{VersionId}，错误 {ErrorCount} 项，提示 {WarningCount} 项，可补全 {CanRepair}",
                version.Id,
                result.Errors.Count,
                result.Warnings.Count,
                result.CanRepair);

            if (updateStatus && !IsLaunching && !IsGameRunning && !IsRepairing)
                UpdateStatusForPreflight(result);
        }
        catch (Exception exception)
        {
            if (generation != _preflightRequestId)
                return;

            _logger.LogWarning(
                "启动前检查失败：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            HasPreflightInfo = true;
            PreflightHasErrors = false;
            PreflightHasWarnings = false;
            PreflightCanRepair = false;
            PreflightHeadline = "无法完成启动前检查";
            PreflightDetail = "仍可尝试启动；启动时会再次检查并给出具体原因。";
        }
        finally
        {
            var modCount = 0;
            try
            {
                modCount = await modsTask;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                _logger.LogDebug("统计 mod 数量失败：{ErrorType}", exception.GetType().Name);
            }

            if (generation == _preflightRequestId)
            {
                SelectedVersionModsLabel = modCount > 0 ? $"mods：{modCount} 个" : "mods：无";
                PreflightIsChecking = false;
            }
        }
    }

    private static string BuildPreflightHeadline(LaunchPreflightResult result)
    {
        if (result.HasErrors)
        {
            return result.CanRepair
                ? $"启动前检查：发现 {result.Errors.Count} 个问题，可补全资源"
                : $"启动前检查：发现 {result.Errors.Count} 个问题";
        }

        if (result.HasWarnings)
        {
            return result.CanRepair
                ? $"启动前检查：{result.Warnings.Count} 条提示，可补全资源"
                : $"启动前检查：{result.Warnings.Count} 条提示";
        }

        return "启动前检查通过";
    }

    private static string BuildPreflightDetail(LaunchPreflightResult result)
    {
        var items = result.Errors.Concat(result.Warnings).ToList();
        if (items.Count == 0)
            return "客户端、运行库与资源索引均已就绪。";

        var detail = items[0];
        if (items.Count > 1)
            detail += $"（另有 {items.Count - 1} 项）";
        return detail;
    }

    private string BuildRepairablePreflightStatusMessage() => _settings.AutoRepairBeforeLaunch
        ? "启动前检查发现缺少运行文件；已开启启动前自动补全，点击“启动游戏”会先补全再启动。"
        : "启动前检查发现缺少运行文件，可点击“补全资源”修复。";

    private void UpdateStatusForPreflight(LaunchPreflightResult result)
    {
        if (result.HasErrors)
        {
            SetStatus(
                result.CanRepair
                    ? BuildRepairablePreflightStatusMessage()
                    : "启动前检查未通过，请根据提示处理后再启动。",
                HomeStatusTone.Warning);
            _preflightWarningShown = true;
        }
        else if (_preflightWarningShown)
        {
            _preflightWarningShown = false;
            if (_javaRuntimes.Count > 0)
                SetStatus("启动前检查通过，可以启动游戏。", HomeStatusTone.Success);
        }
    }

    private void ClearPreflightState()
    {
        _preflightRequestId++;
        HasPreflightInfo = false;
        PreflightIsChecking = false;
        PreflightHasErrors = false;
        PreflightHasWarnings = false;
        PreflightCanRepair = false;
        PreflightHeadline = string.Empty;
        PreflightDetail = string.Empty;
        SelectedVersionModsLabel = string.Empty;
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

        var launchOptions = ResolveEffectiveLaunchOptions(selected.Id);
        var launchOptionErrors = VersionLaunchOptionsValidator.Validate(launchOptions);
        if (launchOptionErrors.Count > 0)
        {
            SetStatus("该版本的启动设置需要修正：" + string.Join(" ", launchOptionErrors), HomeStatusTone.Error);
            return;
        }

        UpdateAccountState();
        if (!IsAccountReady())
        {
            SetStatus(AccountHint, HomeStatusTone.Error);
            return;
        }

        CloseVersionLaunchPanel();
        Logs.Clear();
        HasLogs = false;
        AddLog("正在准备启动环境…");
        AddLog(_versionLaunchOptions.ContainsKey(selected.Id)
            ? $"启动选项：使用版本 {selected.Id} 的专属设置。"
            : "启动选项：使用全局设置。");
        AddLog(_settings.AccountMode == AccountMode.ExternalYggdrasil
            ? $"账号：外置登录（{_externalAccountService.CurrentSession?.PlayerName}）。"
            : $"账号：离线（{_settings.PlayerName}）。");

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
            AccountMode = _settings.AccountMode,
            ExternalAuthServer = _settings.ExternalAuthServer,
            ExternalEmail = _settings.ExternalEmail,
            MinMemoryMb = launchOptions.MinMemoryMb,
            MaxMemoryMb = launchOptions.MaxMemoryMb,
            VersionIsolationMode = _settings.VersionIsolationMode,
            WindowWidth = launchOptions.WindowWidth,
            WindowHeight = launchOptions.WindowHeight,
            GcMode = launchOptions.GcMode,
            AdditionalJvmArguments = launchOptions.AdditionalJvmArguments,
            LaunchFullscreen = launchOptions.LaunchFullscreen
        };

        var progress = new Progress<LaunchLogEntry>(entry => OnLaunchLog(sessionId, entry));

        try
        {
            if (_settings.AutoRepairBeforeLaunch)
            {
                var canContinue = await TryAutoRepairBeforeLaunchAsync(selected);
                if (!canContinue)
                    return;
            }

            var result = await _launcher.LaunchAsync(request, progress);

            if (!result.Succeeded)
            {
                SetStatus(result.ErrorMessage ?? "游戏启动失败。", HomeStatusTone.Error);
                await RefreshPreflightAsync(updateStatus: false);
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
        IsConfirmingDelete = false;
        DeleteConfirmationText = string.Empty;
        ClearJavaDownloadMessage();
        CloseModsPanel();
        CloseVersionLaunchPanel();
        UpdateVersionLaunchState();
        UpdateJavaDisplay();

        if (!IsLoading)
            _ = RefreshPreflightAsync();
    }

    private void UpdateJavaDisplay()
    {
        var required = SelectedVersion?.Version.RequiredJavaMajor;
        var configuredPath = _settings.JavaExecutablePath;
        var selected = ResolveSelectedJava();

        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var configured = _javaRuntimes.FirstOrDefault(runtime => PathsEqual(runtime.ExecutablePath, configuredPath));
            if (configured is null)
            {
                JavaHeadline = "Java 不可用";
                JavaDetail = "设置中指定的 Java 路径无法识别，可在设置中重新选择或下载";
            }
            else
            {
                JavaHeadline = $"Java {configured.MajorVersion}";
                JavaDetail = required is > 0 && configured.MajorVersion < required
                    ? $"手动指定 · 低于版本要求 Java {required}+"
                    : $"手动指定 · {configured.DisplayName}";
            }
        }
        else if (selected is null)
        {
            JavaHeadline = "未检测到 Java";
            JavaDetail = JavaDownloadTargetMajor is not null
                ? "未找到可用的 Java；可下载托管 Java 运行时或前往设置"
                : "请在设置中填写 Java 路径";
        }
        else
        {
            JavaHeadline = $"Java {selected.MajorVersion}";
            JavaDetail = required is > 0 && selected.MajorVersion < required
                ? $"低于版本要求（需要 Java {required}+）"
                : $"自动选择 · {selected.DisplayName}";
        }

        UpdateJavaDownloadState();
    }

    /// <summary>更新首页 Java 下载提示的可见性：仅在未手动指定 Java 且当前版本没有合适运行时时提示下载。</summary>
    private void UpdateJavaDownloadState()
    {
        var required = SelectedVersion is { IsBroken: false } version ? version.Version.RequiredJavaMajor : null;
        var selected = ResolveSelectedJava();
        NeedsJavaDownload =
            _settingsValid &&
            string.IsNullOrWhiteSpace(_settings.JavaExecutablePath) &&
            SelectedVersion is { IsBroken: false } &&
            JavaDownloadTargetMajor is not null &&
            (selected is null || (required is > 0 && selected.MajorVersion < required.Value));

        // 版本要求变化时 NeedsJavaDownload 可能仍为 true，衍生文案与命令可执行性必须显式刷新。
        OnPropertyChanged(nameof(JavaDownloadHeadline));
        OnPropertyChanged(nameof(JavaDownloadDetail));
        OnPropertyChanged(nameof(JavaDownloadButtonText));
        OnPropertyChanged(nameof(ShowJavaDownloadPanel));
        DownloadJavaCommand.NotifyCanExecuteChanged();
    }

    private static string JavaDownloadSourceLabel(JavaDownloadSource source) =>
        source == JavaDownloadSource.Adoptium ? "Adoptium Temurin" : "Minecraft 官方";

    private bool CanDownloadJavaRuntime() =>
        NeedsJavaDownload &&
        !IsDownloadingJava &&
        !IsLoading &&
        !IsLaunching &&
        _settingsValid;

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

    [RelayCommand(CanExecute = nameof(CanDownloadJavaRuntime))]
    private async Task DownloadJavaAsync()
    {
        if (!NeedsJavaDownload || IsDownloadingJava || IsLoading || IsLaunching || !_settingsValid)
            return;

        var major = JavaDownloadTargetMajor;
        if (major is null)
            return;

        var source = _settings.JavaDownloadSource;
        var sourceLabel = JavaDownloadSourceLabel(source);

        IsDownloadingJava = true;
        ShowJavaDownloadProgress = true;
        JavaDownloadProgressPercent = 0;
        JavaDownloadMessageIsError = false;
        JavaDownloadMessageIsSuccess = false;
        HasJavaDownloadMessage = true;
        JavaDownloadMessage = $"正在准备下载 Java {major}（{sourceLabel}）运行时…";

        int session;
        lock (_javaDownloadProgressGate)
        {
            session = ++_javaDownloadSession;
            _acceptJavaDownloadProgress = true;
        }

        // 与设置页一致：进度回调与终态写入互斥，迟到的回调不得覆盖最终结果。
        var progress = new Progress<JavaInstallProgress>(entry =>
        {
            lock (_javaDownloadProgressGate)
            {
                if (!IsDownloadingJava || !_acceptJavaDownloadProgress || session != _javaDownloadSession)
                    return;

                JavaDownloadProgressPercent = Math.Clamp(entry.Fraction * 100, 0, 100);
                JavaDownloadMessage = SensitiveDataRedactor.RedactAndTruncate(entry.Message, 400);
                HasJavaDownloadMessage = true;
                JavaDownloadMessageIsError = false;
                JavaDownloadMessageIsSuccess = false;
            }
        });

        var downloadCts = new CancellationTokenSource();
        _javaDownloadCts = downloadCts;
        IsJavaDownloadCancellable = true;
        try
        {
            var result = await _javaInstallService.InstallAsync(major.Value, source, progress, downloadCts.Token);
            // 安装已结束：随后的重新探测属于收尾阶段，不再允许取消（以完成为准）。
            IsJavaDownloadCancellable = false;
            EndJavaDownloadProgress(0);
            if (!result.Succeeded)
            {
                var error = result.ErrorMessage ?? "未知错误。";
                SetJavaDownloadMessage("下载 Java 失败：" + error, isError: true);
                _logger.LogWarning(
                    "首页下载 Java {Major} 失败：{ErrorMessage}",
                    major.Value,
                    SensitiveDataRedactor.RedactAndTruncate(error, 300));
                AddLog("下载 Java 失败：" + error, isError: true);
                SetStatus("下载 Java 失败：" + error, HomeStatusTone.Error);
                return;
            }

            EndJavaDownloadProgress(100);
            _logger.LogInformation(
                "已下载 {Source} Java {Major} 运行时：{Path}",
                sourceLabel,
                result.MajorVersion,
                result.ExecutablePath);
            AddLog($"已下载 {sourceLabel} Java {result.MajorVersion} 运行时：{result.ExecutablePath}");

            // 重新探测（不写设置）：自动模式会按版本要求选择新下载的运行时，启动后端同样通过探测选择它。
            _javaRuntimes = await ProbeConfiguredJavaAsync(await _javaRuntimeProvider.DiscoverAsync());
            UpdateJavaDisplay();
            if (NeedsJavaDownload)
            {
                SetJavaDownloadMessage(
                    $"已下载 Java {result.MajorVersion} 运行时，但仍未找到满足所选版本要求的 Java。请检查版本要求，或前往设置手动指定 Java。",
                    isError: true);
                SetStatus("Java 已下载，但仍不满足所选版本的要求。", HomeStatusTone.Warning);
                return;
            }

            SetJavaDownloadMessage(
                $"已下载并安装 Java {result.MajorVersion}（{result.DisplayName}）：{result.ExecutablePath}。已自动选用，现在可以启动游戏。",
                isError: false);
            SetStatus($"Java {result.MajorVersion} 已就绪，现在可以启动游戏。", HomeStatusTone.Success);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("已取消下载 Java {Major} 运行时", major);
            EndJavaDownloadProgress(0);
            SetJavaDownloadMessage("Java 下载已取消。", isError: true);
            AddLog($"已取消下载 Java {major} 运行时。");
            SetStatus("Java 下载已取消。", HomeStatusTone.Warning);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "首页下载 Java 时出现未处理的异常");
            EndJavaDownloadProgress(0);
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300);
            SetJavaDownloadMessage("下载 Java 时出错：" + safeError, isError: true);
            AddLog("下载 Java 失败：" + safeError, isError: true);
            SetStatus("下载 Java 失败：" + safeError, HomeStatusTone.Error);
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

    private void SetJavaDownloadMessage(string message, bool isError)
    {
        JavaDownloadMessage = SensitiveDataRedactor.RedactAndTruncate(message, 700);
        HasJavaDownloadMessage = true;
        JavaDownloadMessageIsError = isError;
        JavaDownloadMessageIsSuccess = !isError;
    }

    private void ClearJavaDownloadMessage()
    {
        JavaDownloadMessage = string.Empty;
        HasJavaDownloadMessage = false;
        JavaDownloadMessageIsError = false;
        JavaDownloadMessageIsSuccess = false;
    }

    /// <summary>找不到指定 Java 时单独探测手动路径；让环境卡片与启动后端使用同一份运行时信息。</summary>
    private async Task<IReadOnlyList<JavaRuntime>> ProbeConfiguredJavaAsync(IReadOnlyList<JavaRuntime> runtimes)
    {
        if (string.IsNullOrWhiteSpace(_settings.JavaExecutablePath) ||
            runtimes.Any(runtime => PathsEqual(runtime.ExecutablePath, _settings.JavaExecutablePath)))
        {
            return runtimes;
        }

        var configuredRuntime = await _javaRuntimeProvider.ProbeAsync(_settings.JavaExecutablePath);
        return configuredRuntime is null ? runtimes : [.. runtimes, configuredRuntime];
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
