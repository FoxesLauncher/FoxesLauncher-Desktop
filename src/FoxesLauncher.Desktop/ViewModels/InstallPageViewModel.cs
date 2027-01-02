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
/// “安装版本”页：列出远程版本清单，安装原版版本；为已安装的原版版本安装 Fabric、Quilt、Forge 或 NeoForge 加载器；
/// 并支持导入本地 Modrinth 整合包（.mrpack）。
/// </summary>
public sealed partial class InstallPageViewModel : PageViewModelBase
{
    private readonly IGameInstallService _installService;
    private readonly ILoaderInstallService _loaderInstallService;
    private readonly IModpackImportService _modpackImportService;
    private readonly IGameLauncher _launcher;
    private readonly ISettingsService _settingsService;
    private readonly INavigationService _navigation;
    private readonly ILogger<InstallPageViewModel> _logger;

    private readonly object _progressGate = new();
    private LauncherSettings _settings = LauncherSettings.CreateDefault(string.Empty);
    private IReadOnlyList<RemoteVersion> _allVersions = [];
    private HashSet<string> _installedVersionIds = new(StringComparer.OrdinalIgnoreCase);
    private int _installSessionId;
    private bool _acceptInstallProgress;
    private int _fabricLoaderRequestId;
    private bool _suppressFabricReload;
    private int _forgeLoaderRequestId;
    private bool _suppressForgeReload;
    private int _quiltLoaderRequestId;
    private bool _suppressQuiltReload;
    private int _neoForgeLoaderRequestId;
    private bool _suppressNeoForgeReload;

    public InstallPageViewModel(
        IGameInstallService installService,
        ILoaderInstallService loaderInstallService,
        IModpackImportService modpackImportService,
        IGameLauncher launcher,
        ISettingsService settingsService,
        INavigationService navigation,
        ILogger<InstallPageViewModel> logger)
        : base(PageKeys.Install)
    {
        _installService = installService;
        _loaderInstallService = loaderInstallService;
        _modpackImportService = modpackImportService;
        _launcher = launcher;
        _settingsService = settingsService;
        _navigation = navigation;
        _logger = logger;
    }

    public ObservableCollection<RemoteVersionOptionViewModel> Versions { get; } = [];

    public ObservableCollection<VersionOptionViewModel> FabricBaseVersions { get; } = [];

    public ObservableCollection<LoaderVersionOptionViewModel> FabricLoaderVersions { get; } = [];

    public ObservableCollection<VersionOptionViewModel> ForgeBaseVersions { get; } = [];

    public ObservableCollection<LoaderVersionOptionViewModel> ForgeLoaderVersions { get; } = [];

    public ObservableCollection<VersionOptionViewModel> QuiltBaseVersions { get; } = [];

    public ObservableCollection<LoaderVersionOptionViewModel> QuiltLoaderVersions { get; } = [];

    public ObservableCollection<VersionOptionViewModel> NeoForgeBaseVersions { get; } = [];

    public ObservableCollection<LoaderVersionOptionViewModel> NeoForgeLoaderVersions { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallFabricCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallForgeCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallQuiltCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallNeoForgeCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportModpackCommand))]
    [NotifyPropertyChangedFor(nameof(ShowFabricNoBaseHint))]
    [NotifyPropertyChangedFor(nameof(ShowForgeNoBaseHint))]
    [NotifyPropertyChangedFor(nameof(ShowQuiltNoBaseHint))]
    [NotifyPropertyChangedFor(nameof(ShowNeoForgeNoBaseHint))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallFabricCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallForgeCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallQuiltCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallNeoForgeCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportModpackCommand))]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    public partial bool IsInstalling { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallFabricButtonText))]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    public partial bool IsInstallingFabric { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallForgeButtonText))]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    public partial bool IsInstallingForge { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallQuiltButtonText))]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    public partial bool IsInstallingQuilt { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallNeoForgeButtonText))]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    public partial bool IsInstallingNeoForge { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallFabricCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallForgeCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallQuiltCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallNeoForgeCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportModpackCommand))]
    public partial bool IsGameDirectoryValid { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedVersionSummary))]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial RemoteVersionOptionViewModel? SelectedVersion { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallFabricCommand))]
    [NotifyPropertyChangedFor(nameof(FabricTargetLabel))]
    public partial VersionOptionViewModel? SelectedFabricBaseVersion { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallFabricCommand))]
    [NotifyPropertyChangedFor(nameof(FabricTargetLabel))]
    [NotifyPropertyChangedFor(nameof(InstallFabricButtonText))]
    public partial LoaderVersionOptionViewModel? SelectedFabricLoaderVersion { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallForgeCommand))]
    [NotifyPropertyChangedFor(nameof(ForgeTargetLabel))]
    public partial VersionOptionViewModel? SelectedForgeBaseVersion { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallForgeCommand))]
    [NotifyPropertyChangedFor(nameof(ForgeTargetLabel))]
    [NotifyPropertyChangedFor(nameof(InstallForgeButtonText))]
    public partial LoaderVersionOptionViewModel? SelectedForgeLoaderVersion { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallQuiltCommand))]
    [NotifyPropertyChangedFor(nameof(QuiltTargetLabel))]
    public partial VersionOptionViewModel? SelectedQuiltBaseVersion { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallQuiltCommand))]
    [NotifyPropertyChangedFor(nameof(QuiltTargetLabel))]
    [NotifyPropertyChangedFor(nameof(InstallQuiltButtonText))]
    public partial LoaderVersionOptionViewModel? SelectedQuiltLoaderVersion { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallNeoForgeCommand))]
    [NotifyPropertyChangedFor(nameof(NeoForgeTargetLabel))]
    public partial VersionOptionViewModel? SelectedNeoForgeBaseVersion { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallNeoForgeCommand))]
    [NotifyPropertyChangedFor(nameof(NeoForgeTargetLabel))]
    [NotifyPropertyChangedFor(nameof(InstallNeoForgeButtonText))]
    public partial LoaderVersionOptionViewModel? SelectedNeoForgeLoaderVersion { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowFabricNoBaseHint))]
    public partial bool HasFabricBaseVersions { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowForgeNoBaseHint))]
    public partial bool HasForgeBaseVersions { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowQuiltNoBaseHint))]
    public partial bool HasQuiltBaseVersions { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNeoForgeNoBaseHint))]
    public partial bool HasNeoForgeBaseVersions { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingFabricLoaders { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingForgeLoaders { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingQuiltLoaders { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingNeoForgeLoaders { get; set; }

    [ObservableProperty]
    public partial bool HasNeoForgeLoaderHint { get; set; }

    [ObservableProperty]
    public partial string NeoForgeLoaderHint { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasQuiltLoaderHint { get; set; }

    [ObservableProperty]
    public partial string QuiltLoaderHint { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasForgeLoaderHint { get; set; }

    [ObservableProperty]
    public partial string ForgeLoaderHint { get; set; } = string.Empty;


    [ObservableProperty]
    public partial bool HasFabricLoaderHint { get; set; }

    [ObservableProperty]
    public partial string FabricLoaderHint { get; set; } = string.Empty;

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
    [NotifyPropertyChangedFor(nameof(ShowInstallResult))]
    public partial bool HasStatus { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    [ObservableProperty]
    public partial bool StatusIsSuccess { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowInstallResult))]
    public partial bool ShowInstallProgress { get; set; }

    [ObservableProperty]
    public partial double InstallProgressPercent { get; set; }

    [ObservableProperty]
    public partial string InstallProgressMessage { get; set; } = string.Empty;

    // ── 导入 Modrinth 整合包（.mrpack） ──

    [ObservableProperty]
    public partial string ModpackFilePath { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModpackTargetLabel))]
    public partial string ModpackInstanceName { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportModpackCommand))]
    [NotifyPropertyChangedFor(nameof(ImportModpackButtonText))]
    public partial bool IsImportingModpack { get; set; }

    public string ImportModpackButtonText => IsImportingModpack ? "正在导入…" : "导入整合包";

    public string ModpackTargetLabel => string.IsNullOrWhiteSpace(ModpackInstanceName)
        ? "实例名留空：Fabric / Quilt 使用“整合包名 版本”，Forge / NeoForge 使用官方安装器默认版本名。"
        : $"将使用实例名：{ModpackInstanceName.Trim()}（Forge / NeoForge 必须为官方安装器默认版本名）。";

    public bool ShowInstallResult => ShowInstallProgress || HasStatus;

    public bool ShowFabricNoBaseHint => !HasFabricBaseVersions && !IsLoading;

    public bool ShowForgeNoBaseHint => !HasForgeBaseVersions && !IsLoading;

    public bool ShowQuiltNoBaseHint => !HasQuiltBaseVersions && !IsLoading;

    public bool ShowNeoForgeNoBaseHint => !HasNeoForgeBaseVersions && !IsLoading;

    public string SelectedVersionSummary => SelectedVersion is null
        ? "请选择一个要安装的版本。"
        : SelectedVersion.IsInstalled
            ? $"{SelectedVersion.Id} · 已安装，可回到首页启动"
            : $"{SelectedVersion.Id} · {SelectedVersion.RowMeta}";

    public string InstallButtonText => SelectedVersion is { IsInstalled: true }
        ? "已安装"
        : IsInstalling && !IsInstallingFabric && !IsInstallingForge && !IsInstallingQuilt && !IsInstallingNeoForge && !IsImportingModpack
            ? "正在安装…"
            : "安装所选版本";

    public string InstallFabricButtonText => IsInstallingFabric ? "正在安装…" : "安装 Fabric";

    public string InstallForgeButtonText => IsInstallingForge ? "正在安装…" : "安装 Forge";

    public string InstallQuiltButtonText => IsInstallingQuilt ? "正在安装…" : "安装 Quilt";

    public string InstallNeoForgeButtonText => IsInstallingNeoForge ? "正在安装…" : "安装 NeoForge";

    public string ForgeTargetLabel
    {
        get
        {
            if (SelectedForgeBaseVersion is null || SelectedForgeLoaderVersion is null)
                return "请选择要安装的原版版本与 Forge 版本。";

            return $"将创建版本：{SelectedForgeBaseVersion.Id}-forge-{SelectedForgeLoaderVersion.Version}（由 Forge 官方安装器创建）";
        }
    }

    public string FabricTargetLabel
    {
        get
        {
            if (SelectedFabricBaseVersion is null || SelectedFabricLoaderVersion is null)
                return "请选择要安装的原版版本与 Fabric 版本。";

            return $"将创建版本：{SelectedFabricBaseVersion.Id}-fabric-{SelectedFabricLoaderVersion.Version}";
        }
    }

    public string QuiltTargetLabel
    {
        get
        {
            if (SelectedQuiltBaseVersion is null || SelectedQuiltLoaderVersion is null)
                return "请选择要安装的原版版本与 Quilt 版本。";

            return $"将创建版本：{SelectedQuiltBaseVersion.Id}-quilt-{SelectedQuiltLoaderVersion.Version}";
        }
    }

    public string NeoForgeTargetLabel
    {
        get
        {
            if (SelectedNeoForgeBaseVersion is null || SelectedNeoForgeLoaderVersion is null)
                return "请选择要安装的原版版本与 NeoForge 版本。";

            return $"将创建版本：neoforge-{SelectedNeoForgeLoaderVersion.Version}（由 NeoForge 官方安装器创建）";
        }
    }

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

    private bool CanInstallFabric() =>
        !IsLoading &&
        !IsInstalling &&
        IsGameDirectoryValid &&
        SelectedFabricBaseVersion is { IsBroken: false } &&
        SelectedFabricLoaderVersion is not null;

    private bool CanInstallForge() =>
        !IsLoading &&
        !IsInstalling &&
        IsGameDirectoryValid &&
        SelectedForgeBaseVersion is { IsBroken: false } &&
        SelectedForgeLoaderVersion is not null;

    private bool CanInstallQuilt() =>
        !IsLoading &&
        !IsInstalling &&
        IsGameDirectoryValid &&
        SelectedQuiltBaseVersion is { IsBroken: false } &&
        SelectedQuiltLoaderVersion is not null;

    private bool CanInstallNeoForge() =>
        !IsLoading &&
        !IsInstalling &&
        IsGameDirectoryValid &&
        SelectedNeoForgeBaseVersion is { IsBroken: false } &&
        SelectedNeoForgeLoaderVersion is not null;

    private bool CanImportModpack() =>
        !IsLoading &&
        !IsInstalling &&
        IsGameDirectoryValid;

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

            var installedVersions = new List<GameVersion>();
            if (IsGameDirectoryValid)
            {
                try
                {
                    installedVersions = (await _launcher.GetInstalledVersionsAsync(GameDirectory)).ToList();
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
            ApplyInstalledVersions(installedVersions, preferBaseId: null);
            ApplyFilter(selectDefault: true);
            HasStatus = false;
            StatusMessage = string.Empty;

            if (!IsGameDirectoryValid)
                SetStatus("请先在设置中填写有效的游戏目录，再安装版本。", InstallStatusTone.Error);

            await LoadFabricLoadersAsync();
            await LoadQuiltLoadersAsync();
            await LoadForgeLoadersAsync();
            await LoadNeoForgeLoadersAsync();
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

    private void ApplyInstalledVersions(IReadOnlyList<GameVersion> installed, string? preferBaseId)
    {
        _installedVersionIds = new HashSet<string>(installed.Select(version => version.Id), StringComparer.OrdinalIgnoreCase);

        var previousBaseId = preferBaseId ?? SelectedFabricBaseVersion?.Id;
        var bases = installed
            .Where(version => !version.IsBroken && version.Loader == GameLoaderKind.Vanilla)
            .Select(version => new VersionOptionViewModel(version))
            .ToList();

        FabricBaseVersions.Clear();
        QuiltBaseVersions.Clear();
        ForgeBaseVersions.Clear();
        NeoForgeBaseVersions.Clear();
        foreach (var version in bases)
        {
            FabricBaseVersions.Add(version);
            QuiltBaseVersions.Add(new VersionOptionViewModel(version.Version));
            ForgeBaseVersions.Add(new VersionOptionViewModel(version.Version));
            NeoForgeBaseVersions.Add(new VersionOptionViewModel(version.Version));
        }

        HasFabricBaseVersions = bases.Count > 0;
        HasQuiltBaseVersions = bases.Count > 0;
        HasForgeBaseVersions = bases.Count > 0;
        HasNeoForgeBaseVersions = bases.Count > 0;

        // 这里只更新选择；加载器列表由调用方显式刷新，避免属性变化触发重复请求。
        _suppressFabricReload = true;
        _suppressQuiltReload = true;
        _suppressForgeReload = true;
        _suppressNeoForgeReload = true;
        try
        {
            SelectedFabricBaseVersion = FabricBaseVersions.FirstOrDefault(version => version.Id == previousBaseId) ?? FabricBaseVersions.FirstOrDefault();
            SelectedQuiltBaseVersion = QuiltBaseVersions.FirstOrDefault(version => version.Id == previousBaseId) ?? QuiltBaseVersions.FirstOrDefault();
            SelectedForgeBaseVersion = ForgeBaseVersions.FirstOrDefault(version => version.Id == previousBaseId) ?? ForgeBaseVersions.FirstOrDefault();
            SelectedNeoForgeBaseVersion = NeoForgeBaseVersions.FirstOrDefault(version => version.Id == previousBaseId) ?? NeoForgeBaseVersions.FirstOrDefault();
        }
        finally
        {
            _suppressFabricReload = false;
            _suppressQuiltReload = false;
            _suppressForgeReload = false;
            _suppressNeoForgeReload = false;
        }
    }

    private async Task LoadFabricLoadersAsync()
    {
        var baseVersion = SelectedFabricBaseVersion;
        var generation = ++_fabricLoaderRequestId;

        FabricLoaderVersions.Clear();
        SelectedFabricLoaderVersion = null;
        HasFabricLoaderHint = false;
        FabricLoaderHint = string.Empty;

        if (baseVersion is null || baseVersion.IsBroken || !IsGameDirectoryValid)
            return;

        IsLoadingFabricLoaders = true;
        HasFabricLoaderHint = true;
        FabricLoaderHint = "正在读取 Fabric 版本…";

        try
        {
            var options = await _loaderInstallService.GetLoaderVersionsAsync(baseVersion.Id, GameLoaderKind.Fabric);
            if (generation != _fabricLoaderRequestId)
                return;

            foreach (var option in options)
                FabricLoaderVersions.Add(new LoaderVersionOptionViewModel(option));

            if (FabricLoaderVersions.Count == 0)
            {
                HasFabricLoaderHint = true;
                FabricLoaderHint = $"Minecraft {baseVersion.Id} 没有可用的 Fabric 加载器版本。";
                return;
            }

            SelectedFabricLoaderVersion = FabricLoaderVersions.FirstOrDefault(option => option.Option.IsStable)
                                          ?? FabricLoaderVersions[0];
            HasFabricLoaderHint = true;
            FabricLoaderHint = $"共 {FabricLoaderVersions.Count} 个 Fabric 版本（默认选择最新稳定版）。";
        }
        catch (Exception exception)
        {
            if (generation != _fabricLoaderRequestId)
                return;

            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogWarning(
                "获取 Fabric 版本失败：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            HasFabricLoaderHint = true;
            FabricLoaderHint = "获取 Fabric 版本失败：" + safeError;
        }
        finally
        {
            if (generation == _fabricLoaderRequestId)
                IsLoadingFabricLoaders = false;
        }
    }

    private async Task LoadQuiltLoadersAsync()
    {
        var baseVersion = SelectedQuiltBaseVersion;
        var generation = ++_quiltLoaderRequestId;

        QuiltLoaderVersions.Clear();
        SelectedQuiltLoaderVersion = null;
        HasQuiltLoaderHint = false;
        QuiltLoaderHint = string.Empty;

        if (baseVersion is null || baseVersion.IsBroken || !IsGameDirectoryValid)
            return;

        IsLoadingQuiltLoaders = true;
        HasQuiltLoaderHint = true;
        QuiltLoaderHint = "正在读取 Quilt 版本…";

        try
        {
            var options = await _loaderInstallService.GetLoaderVersionsAsync(baseVersion.Id, GameLoaderKind.Quilt);
            if (generation != _quiltLoaderRequestId)
                return;

            foreach (var option in options)
                QuiltLoaderVersions.Add(new LoaderVersionOptionViewModel(option));

            if (QuiltLoaderVersions.Count == 0)
            {
                HasQuiltLoaderHint = true;
                QuiltLoaderHint = $"Minecraft {baseVersion.Id} 没有可用的 Quilt 加载器版本。";
                return;
            }

            SelectedQuiltLoaderVersion = QuiltLoaderVersions.FirstOrDefault(option => option.Option.IsStable)
                                          ?? QuiltLoaderVersions[0];
            HasQuiltLoaderHint = true;
            QuiltLoaderHint = $"共 {QuiltLoaderVersions.Count} 个 Quilt 版本（默认选择最新稳定版）。";
        }
        catch (Exception exception)
        {
            if (generation != _quiltLoaderRequestId)
                return;

            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogWarning(
                "获取 Quilt 版本失败：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            HasQuiltLoaderHint = true;
            QuiltLoaderHint = "获取 Quilt 版本失败：" + safeError;
        }
        finally
        {
            if (generation == _quiltLoaderRequestId)
                IsLoadingQuiltLoaders = false;
        }
    }

    private async Task LoadNeoForgeLoadersAsync()
    {
        var baseVersion = SelectedNeoForgeBaseVersion;
        var generation = ++_neoForgeLoaderRequestId;

        NeoForgeLoaderVersions.Clear();
        SelectedNeoForgeLoaderVersion = null;
        HasNeoForgeLoaderHint = false;
        NeoForgeLoaderHint = string.Empty;

        if (baseVersion is null || baseVersion.IsBroken || !IsGameDirectoryValid)
            return;

        IsLoadingNeoForgeLoaders = true;
        HasNeoForgeLoaderHint = true;
        NeoForgeLoaderHint = "正在读取 NeoForge 版本…";

        try
        {
            var options = await _loaderInstallService.GetLoaderVersionsAsync(baseVersion.Id, GameLoaderKind.NeoForge);
            if (generation != _neoForgeLoaderRequestId)
                return;

            foreach (var option in options)
                NeoForgeLoaderVersions.Add(new LoaderVersionOptionViewModel(option));

            if (NeoForgeLoaderVersions.Count == 0)
            {
                HasNeoForgeLoaderHint = true;
                NeoForgeLoaderHint = $"Minecraft {baseVersion.Id} 没有可用的 NeoForge 版本。";
                return;
            }

            SelectedNeoForgeLoaderVersion = NeoForgeLoaderVersions.FirstOrDefault(option => option.Option.IsStable)
                                             ?? NeoForgeLoaderVersions[0];
            HasNeoForgeLoaderHint = true;
            NeoForgeLoaderHint = $"共 {NeoForgeLoaderVersions.Count} 个 NeoForge 版本（默认选择最新稳定版）。";
        }
        catch (Exception exception)
        {
            if (generation != _neoForgeLoaderRequestId)
                return;

            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogWarning(
                "获取 NeoForge 版本失败：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            HasNeoForgeLoaderHint = true;
            NeoForgeLoaderHint = "获取 NeoForge 版本失败：" + safeError;
        }
        finally
        {
            if (generation == _neoForgeLoaderRequestId)
                IsLoadingNeoForgeLoaders = false;
        }
    }

    private async Task RefreshInstalledAndLoadersAsync(string? preferBaseId)
    {
        if (!IsGameDirectoryValid)
            return;

        try
        {
            var installed = await _launcher.GetInstalledVersionsAsync(GameDirectory);
            ApplyInstalledVersions(installed, preferBaseId);
            await LoadFabricLoadersAsync();
            await LoadQuiltLoadersAsync();
            await LoadForgeLoadersAsync();
            await LoadNeoForgeLoadersAsync();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                "刷新已安装版本失败：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }
    }

    private async Task LoadForgeLoadersAsync()
    {
        var baseVersion = SelectedForgeBaseVersion;
        var generation = ++_forgeLoaderRequestId;

        ForgeLoaderVersions.Clear();
        SelectedForgeLoaderVersion = null;
        HasForgeLoaderHint = false;
        ForgeLoaderHint = string.Empty;

        if (baseVersion is null || baseVersion.IsBroken || !IsGameDirectoryValid)
            return;

        IsLoadingForgeLoaders = true;
        HasForgeLoaderHint = true;
        ForgeLoaderHint = "正在读取 Forge 版本…";

        try
        {
            var options = await _loaderInstallService.GetLoaderVersionsAsync(baseVersion.Id, GameLoaderKind.Forge);
            if (generation != _forgeLoaderRequestId)
                return;

            foreach (var option in options)
                ForgeLoaderVersions.Add(new LoaderVersionOptionViewModel(option));

            if (ForgeLoaderVersions.Count == 0)
            {
                HasForgeLoaderHint = true;
                ForgeLoaderHint = $"Minecraft {baseVersion.Id} 没有可用的 Forge 版本。";
                return;
            }

            SelectedForgeLoaderVersion = ForgeLoaderVersions.FirstOrDefault(option => option.Option.IsStable)
                                         ?? ForgeLoaderVersions[0];
            HasForgeLoaderHint = true;
            ForgeLoaderHint = $"共 {ForgeLoaderVersions.Count} 个 Forge 版本（默认选择最新版本）。";
        }
        catch (Exception exception)
        {
            if (generation != _forgeLoaderRequestId)
                return;

            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogWarning(
                "获取 Forge 版本失败：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            HasForgeLoaderHint = true;
            ForgeLoaderHint = "获取 Forge 版本失败：" + safeError;
        }
        finally
        {
            if (generation == _forgeLoaderRequestId)
                IsLoadingForgeLoaders = false;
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
            // 刷新已安装版本，让新装的原版立即出现在 Fabric “原版版本”下拉框中。
            await RefreshInstalledAndLoadersAsync(selected.Id);
            SetStatus(
                $"已安装 {selected.Id}：新增 {result.DownloadedFiles} 个文件，跳过 {result.SkippedFiles} 个已有文件。可回到首页启动，也可以继续为它安装 Fabric、Quilt、Forge 或 NeoForge。",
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

            IsInstallingFabric = false;
            IsInstalling = false;
            InstallCommand.NotifyCanExecuteChanged();
            InstallFabricCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallFabric))]
    private async Task InstallFabricAsync()
    {
        var baseVersion = SelectedFabricBaseVersion;
        var loaderVersion = SelectedFabricLoaderVersion;
        if (baseVersion is null || loaderVersion is null || IsInstalling || !IsGameDirectoryValid)
            return;

        IsInstalling = true;
        IsInstallingFabric = true;
        ShowInstallProgress = true;
        InstallProgressPercent = 0;
        InstallProgressMessage = "正在准备安装 Fabric…";
        HasStatus = false;
        StatusMessage = string.Empty;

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
            var result = await _loaderInstallService.InstallLoaderAsync(
                new LoaderInstallRequest
                {
                    GameDirectory = _settings.GameDirectory,
                    MinecraftVersion = baseVersion.Id,
                    Loader = GameLoaderKind.Fabric,
                    LoaderVersion = loaderVersion.Version,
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
                SetStatus("安装 Fabric 失败：" + (result.ErrorMessage ?? "未知错误。"), InstallStatusTone.Error);
                _logger.LogWarning(
                    "安装 Fabric {LoaderVersion}（Minecraft {MinecraftVersion}）失败：{ErrorMessage}",
                    loaderVersion.Version,
                    baseVersion.Id,
                    SensitiveDataRedactor.RedactAndTruncate(result.ErrorMessage ?? string.Empty, 300));
                return;
            }

            InstallProgressPercent = 100;
            InstallProgressMessage = "Fabric 安装完成";
            var installedId = string.IsNullOrWhiteSpace(result.VersionId)
                ? $"{baseVersion.Id}-fabric-{loaderVersion.Version}"
                : result.VersionId;
            _installedVersionIds.Add(installedId);
            ApplyFilter();
            SetStatus(
                $"已安装 Fabric {loaderVersion.Version}（版本 {installedId}）：新增 {result.DownloadedFiles} 个文件，跳过 {result.SkippedFiles} 个已有文件。可回到首页启动。",
                InstallStatusTone.Success);
            _logger.LogInformation(
                "已安装 Fabric {LoaderVersion}（{VersionId}）：新增 {DownloadedFiles} 个文件，跳过 {SkippedFiles} 个文件",
                loaderVersion.Version,
                installedId,
                result.DownloadedFiles,
                result.SkippedFiles);
        }
        catch (OperationCanceledException)
        {
            InstallProgressMessage = "安装已取消";
            SetStatus("安装 Fabric 已取消。", InstallStatusTone.Error);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(
                "安装 Fabric 时出现未处理的异常：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            InstallProgressMessage = "安装未完成";
            SetStatus("安装 Fabric 失败：" + safeError, InstallStatusTone.Error);
        }
        finally
        {
            lock (_progressGate)
            {
                _acceptInstallProgress = false;
            }

            IsInstallingFabric = false;
            IsInstalling = false;
            InstallCommand.NotifyCanExecuteChanged();
            InstallFabricCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallQuilt))]
    private async Task InstallQuiltAsync()
    {
        var baseVersion = SelectedQuiltBaseVersion;
        var loaderVersion = SelectedQuiltLoaderVersion;
        if (baseVersion is null || loaderVersion is null || IsInstalling || !IsGameDirectoryValid)
            return;

        IsInstalling = true;
        IsInstallingQuilt = true;
        ShowInstallProgress = true;
        InstallProgressPercent = 0;
        InstallProgressMessage = "正在准备安装 Quilt…";
        HasStatus = false;
        StatusMessage = string.Empty;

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
            var result = await _loaderInstallService.InstallLoaderAsync(
                new LoaderInstallRequest
                {
                    GameDirectory = _settings.GameDirectory,
                    MinecraftVersion = baseVersion.Id,
                    Loader = GameLoaderKind.Quilt,
                    LoaderVersion = loaderVersion.Version,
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
                SetStatus("安装 Quilt 失败：" + (result.ErrorMessage ?? "未知错误。"), InstallStatusTone.Error);
                _logger.LogWarning(
                    "安装 Quilt {LoaderVersion}（Minecraft {MinecraftVersion}）失败：{ErrorMessage}",
                    loaderVersion.Version,
                    baseVersion.Id,
                    SensitiveDataRedactor.RedactAndTruncate(result.ErrorMessage ?? string.Empty, 300));
                return;
            }

            InstallProgressPercent = 100;
            InstallProgressMessage = "Quilt 安装完成";
            var installedId = string.IsNullOrWhiteSpace(result.VersionId)
                ? $"{baseVersion.Id}-quilt-{loaderVersion.Version}"
                : result.VersionId;
            _installedVersionIds.Add(installedId);
            ApplyFilter();
            SetStatus(
                $"已安装 Quilt {loaderVersion.Version}（版本 {installedId}）：新增 {result.DownloadedFiles} 个文件，跳过 {result.SkippedFiles} 个已有文件。可回到首页启动。",
                InstallStatusTone.Success);
            _logger.LogInformation(
                "已安装 Quilt {LoaderVersion}（{VersionId}）：新增 {DownloadedFiles} 个文件，跳过 {SkippedFiles} 个文件",
                loaderVersion.Version,
                installedId,
                result.DownloadedFiles,
                result.SkippedFiles);
        }
        catch (OperationCanceledException)
        {
            InstallProgressMessage = "安装已取消";
            SetStatus("安装 Quilt 已取消。", InstallStatusTone.Error);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(
                "安装 Quilt 时出现未处理的异常：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            InstallProgressMessage = "安装未完成";
            SetStatus("安装 Quilt 失败：" + safeError, InstallStatusTone.Error);
        }
        finally
        {
            lock (_progressGate)
            {
                _acceptInstallProgress = false;
            }

            IsInstallingQuilt = false;
            IsInstalling = false;
            InstallCommand.NotifyCanExecuteChanged();
            InstallFabricCommand.NotifyCanExecuteChanged();
            InstallQuiltCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallForge))]
    private async Task InstallForgeAsync()
    {
        var baseVersion = SelectedForgeBaseVersion;
        var loaderVersion = SelectedForgeLoaderVersion;
        if (baseVersion is null || loaderVersion is null || IsInstalling || !IsGameDirectoryValid)
            return;

        IsInstalling = true;
        IsInstallingForge = true;
        ShowInstallProgress = true;
        InstallProgressPercent = 0;
        InstallProgressMessage = "正在准备安装 Forge…";
        HasStatus = false;
        StatusMessage = string.Empty;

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
            var result = await _loaderInstallService.InstallLoaderAsync(
                new LoaderInstallRequest
                {
                    GameDirectory = _settings.GameDirectory,
                    MinecraftVersion = baseVersion.Id,
                    Loader = GameLoaderKind.Forge,
                    LoaderVersion = loaderVersion.Version,
                    JavaExecutablePath = _settings.JavaExecutablePath,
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
                SetStatus("安装 Forge 失败：" + (result.ErrorMessage ?? "未知错误。"), InstallStatusTone.Error);
                _logger.LogWarning(
                    "安装 Forge {LoaderVersion}（Minecraft {MinecraftVersion}）失败：{ErrorMessage}",
                    loaderVersion.Version,
                    baseVersion.Id,
                    SensitiveDataRedactor.RedactAndTruncate(result.ErrorMessage ?? string.Empty, 300));
                return;
            }

            InstallProgressPercent = 100;
            InstallProgressMessage = "Forge 安装完成";
            var installedId = string.IsNullOrWhiteSpace(result.VersionId)
                ? $"{baseVersion.Id}-forge-{loaderVersion.Version}"
                : result.VersionId;
            _installedVersionIds.Add(installedId);
            ApplyFilter();
            SetStatus(
                $"已安装 Forge {loaderVersion.Version}（版本 {installedId}）：新增 {result.DownloadedFiles} 个文件，跳过 {result.SkippedFiles} 个已有文件。可回到首页启动。",
                InstallStatusTone.Success);
            _logger.LogInformation(
                "已安装 Forge {LoaderVersion}（{VersionId}）：新增 {DownloadedFiles} 个文件，跳过 {SkippedFiles} 个文件",
                loaderVersion.Version,
                installedId,
                result.DownloadedFiles,
                result.SkippedFiles);
        }
        catch (OperationCanceledException)
        {
            InstallProgressMessage = "安装已取消";
            SetStatus("安装 Forge 已取消。", InstallStatusTone.Error);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(
                "安装 Forge 时出现未处理的异常：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            InstallProgressMessage = "安装未完成";
            SetStatus("安装 Forge 失败：" + safeError, InstallStatusTone.Error);
        }
        finally
        {
            lock (_progressGate)
            {
                _acceptInstallProgress = false;
            }

            IsInstallingForge = false;
            IsInstalling = false;
            InstallCommand.NotifyCanExecuteChanged();
            InstallFabricCommand.NotifyCanExecuteChanged();
            InstallForgeCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallNeoForge))]
    private async Task InstallNeoForgeAsync()
    {
        var baseVersion = SelectedNeoForgeBaseVersion;
        var loaderVersion = SelectedNeoForgeLoaderVersion;
        if (baseVersion is null || loaderVersion is null || IsInstalling || !IsGameDirectoryValid)
            return;

        IsInstalling = true;
        IsInstallingNeoForge = true;
        ShowInstallProgress = true;
        InstallProgressPercent = 0;
        InstallProgressMessage = "正在准备安装 NeoForge…";
        HasStatus = false;
        StatusMessage = string.Empty;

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
            var result = await _loaderInstallService.InstallLoaderAsync(
                new LoaderInstallRequest
                {
                    GameDirectory = _settings.GameDirectory,
                    MinecraftVersion = baseVersion.Id,
                    Loader = GameLoaderKind.NeoForge,
                    LoaderVersion = loaderVersion.Version,
                    JavaExecutablePath = _settings.JavaExecutablePath,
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
                SetStatus("安装 NeoForge 失败：" + (result.ErrorMessage ?? "未知错误。"), InstallStatusTone.Error);
                _logger.LogWarning(
                    "安装 NeoForge {LoaderVersion}（Minecraft {MinecraftVersion}）失败：{ErrorMessage}",
                    loaderVersion.Version,
                    baseVersion.Id,
                    SensitiveDataRedactor.RedactAndTruncate(result.ErrorMessage ?? string.Empty, 300));
                return;
            }

            InstallProgressPercent = 100;
            InstallProgressMessage = "NeoForge 安装完成";
            var installedId = string.IsNullOrWhiteSpace(result.VersionId)
                ? $"neoforge-{loaderVersion.Version}"
                : result.VersionId;
            _installedVersionIds.Add(installedId);
            ApplyFilter();
            SetStatus(
                $"已安装 NeoForge {loaderVersion.Version}（版本 {installedId}）：新增 {result.DownloadedFiles} 个文件，跳过 {result.SkippedFiles} 个已有文件。可回到首页启动。",
                InstallStatusTone.Success);
            _logger.LogInformation(
                "已安装 NeoForge {LoaderVersion}（{VersionId}）：新增 {DownloadedFiles} 个文件，跳过 {SkippedFiles} 个文件",
                loaderVersion.Version,
                installedId,
                result.DownloadedFiles,
                result.SkippedFiles);
        }
        catch (OperationCanceledException)
        {
            InstallProgressMessage = "安装已取消";
            SetStatus("安装 NeoForge 已取消。", InstallStatusTone.Error);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(
                "安装 NeoForge 时出现未处理的异常：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            InstallProgressMessage = "安装未完成";
            SetStatus("安装 NeoForge 失败：" + safeError, InstallStatusTone.Error);
        }
        finally
        {
            lock (_progressGate)
            {
                _acceptInstallProgress = false;
            }

            IsInstallingNeoForge = false;
            IsInstalling = false;
            InstallCommand.NotifyCanExecuteChanged();
            InstallFabricCommand.NotifyCanExecuteChanged();
            InstallForgeCommand.NotifyCanExecuteChanged();
            InstallQuiltCommand.NotifyCanExecuteChanged();
            InstallNeoForgeCommand.NotifyCanExecuteChanged();
        }
    }

    partial void OnSelectedFabricBaseVersionChanged(VersionOptionViewModel? value)
    {
        if (!_suppressFabricReload && !IsLoading)
            _ = LoadFabricLoadersAsync();
    }

    partial void OnSelectedQuiltBaseVersionChanged(VersionOptionViewModel? value)
    {
        if (!_suppressQuiltReload && !IsLoading)
            _ = LoadQuiltLoadersAsync();
    }

    partial void OnSelectedForgeBaseVersionChanged(VersionOptionViewModel? value)
    {
        if (!_suppressForgeReload && !IsLoading)
            _ = LoadForgeLoadersAsync();
    }

    partial void OnSelectedNeoForgeBaseVersionChanged(VersionOptionViewModel? value)
    {
        if (!_suppressNeoForgeReload && !IsLoading)
            _ = LoadNeoForgeLoadersAsync();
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

    [RelayCommand(CanExecute = nameof(CanImportModpack))]
    private async Task ImportModpackAsync()
    {
        if (IsInstalling || IsLoading || !IsGameDirectoryValid)
            return;

        var packPath = (ModpackFilePath ?? string.Empty).Trim();
        if (packPath.Length == 0)
        {
            SetStatus("请填写 .mrpack 文件的完整路径。", InstallStatusTone.Error);
            return;
        }

        var instanceName = (ModpackInstanceName ?? string.Empty).Trim();
        IsInstalling = true;
        IsImportingModpack = true;
        ShowInstallProgress = true;
        InstallProgressPercent = 0;
        InstallProgressMessage = "正在读取整合包…";
        HasStatus = false;
        StatusMessage = string.Empty;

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
            var result = await _modpackImportService.ImportAsync(
                new ModpackImportRequest
                {
                    GameDirectory = _settings.GameDirectory,
                    ModpackFilePath = packPath,
                    InstanceName = instanceName.Length == 0 ? null : instanceName,
                    DownloadSource = _settings.DownloadSource,
                    JavaExecutablePath = string.IsNullOrWhiteSpace(_settings.JavaExecutablePath)
                        ? null
                        : _settings.JavaExecutablePath
                },
                progress);
            lock (_progressGate)
            {
                _acceptInstallProgress = false;
            }

            if (!result.Succeeded)
            {
                InstallProgressMessage = "整合包导入未完成";
                SetStatus("导入整合包失败：" + (result.ErrorMessage ?? "未知错误。"), InstallStatusTone.Error);
                _logger.LogWarning(
                    "导入 Modrinth 整合包失败：{ErrorMessage}",
                    SensitiveDataRedactor.RedactAndTruncate(result.ErrorMessage ?? string.Empty, 300));
                return;
            }

            InstallProgressPercent = 100;
            InstallProgressMessage = "整合包导入完成";
            if (!string.IsNullOrWhiteSpace(result.MinecraftVersion))
                _installedVersionIds.Add(result.MinecraftVersion);
            if (!string.IsNullOrWhiteSpace(result.VersionId))
                _installedVersionIds.Add(result.VersionId);
            ApplyFilter();
            await RefreshInstalledAndLoadersAsync(result.MinecraftVersion);

            var loaderName = result.Loader switch
            {
                GameLoaderKind.Fabric => "Fabric",
                GameLoaderKind.Quilt => "Quilt",
                GameLoaderKind.Forge => "Forge",
                GameLoaderKind.NeoForge => "NeoForge",
                _ => result.Loader.ToString()
            };
            var packLabel = string.IsNullOrWhiteSpace(result.ModpackVersion)
                ? result.ModpackName
                : $"{result.ModpackName} {result.ModpackVersion}";
            SetStatus(
                $"已导入整合包「{packLabel}」到实例“{result.VersionId}”（Minecraft {result.MinecraftVersion} · {loaderName} {result.LoaderVersion}）：下载 {result.DownloadedFiles} 个文件（{FormatByteSize(result.DownloadedBytes)}），跳过 {result.SkippedFiles} 个已有文件，忽略 {result.UnsupportedFiles} 个不支持的文件，解压 {result.OverrideFiles} 个覆盖文件。可回到首页选择该实例启动。",
                InstallStatusTone.Success);
            _logger.LogInformation(
                "已导入 Modrinth 整合包「{PackLabel}」到实例 {VersionId}：Minecraft {MinecraftVersion} · {Loader} {LoaderVersion}，下载 {DownloadedFiles} 个文件（{DownloadedBytes} 字节），跳过 {SkippedFiles} 个，忽略 {UnsupportedFiles} 个，解压 {OverrideFiles} 个覆盖文件",
                packLabel,
                result.VersionId,
                result.MinecraftVersion,
                loaderName,
                result.LoaderVersion,
                result.DownloadedFiles,
                result.DownloadedBytes,
                result.SkippedFiles,
                result.UnsupportedFiles,
                result.OverrideFiles);
        }
        catch (OperationCanceledException)
        {
            InstallProgressMessage = "导入已取消";
            SetStatus("导入整合包已取消。", InstallStatusTone.Error);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(
                "导入 Modrinth 整合包时出现未处理的异常：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                safeError);
            InstallProgressMessage = "整合包导入未完成";
            SetStatus("导入整合包失败：" + safeError, InstallStatusTone.Error);
        }
        finally
        {
            lock (_progressGate)
            {
                _acceptInstallProgress = false;
            }

            IsImportingModpack = false;
            IsInstalling = false;
            InstallCommand.NotifyCanExecuteChanged();
            ImportModpackCommand.NotifyCanExecuteChanged();
        }
    }

    private static string FormatByteSize(long bytes) => bytes switch
    {
        >= 1024 * 1024 * 1024 => $"{bytes / 1024d / 1024d / 1024d:F2} GB",
        >= 1024 * 1024 => $"{bytes / 1024d / 1024d:F1} MB",
        >= 1024 => $"{bytes / 1024d:F0} KB",
        _ => $"{bytes} B"
    };

    private void SetStatus(string message, InstallStatusTone tone)
    {
        StatusMessage = SensitiveDataRedactor.RedactAndTruncate(message, 700);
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
