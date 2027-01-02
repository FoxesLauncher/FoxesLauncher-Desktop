using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using FoxesLauncher.Desktop.Services;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>
/// 「资源包」页：管理所选实例 versions/&lt;id&gt;/resourcepacks 中的 zip 与文件夹资源包。
/// 启用/禁用写入该实例 options.txt 的 resourcePacks；导入 zip、删除与打开文件夹。
/// </summary>
public sealed partial class ResourcePacksPageViewModel : PageViewModelBase
{
    private readonly IGameLauncher _launcher;
    private readonly ISettingsService _settingsService;
    private readonly IResourcePackService _resourcePackService;
    private readonly IExternalShell _externalShell;
    private readonly ILogger<ResourcePacksPageViewModel> _logger;
    private bool _loaded;
    private int _packsRequestId;

    public ResourcePacksPageViewModel(
        IGameLauncher launcher,
        ISettingsService settingsService,
        IResourcePackService resourcePackService,
        IExternalShell externalShell,
        ILogger<ResourcePacksPageViewModel> logger)
        : base(PageKeys.ResourcePacks)
    {
        _launcher = launcher;
        _settingsService = settingsService;
        _resourcePackService = resourcePackService;
        _externalShell = externalShell;
        _logger = logger;
    }

    public ObservableCollection<VersionOptionViewModel> Versions { get; } = [];

    public ObservableCollection<ResourcePackItemViewModel> Packs { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportResourcePackCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand))]
    [NotifyPropertyChangedFor(nameof(IsVersionSelectionEnabled))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportResourcePackCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand))]
    [NotifyPropertyChangedFor(nameof(IsVersionSelectionEnabled))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportResourcePackCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand))]
    public partial bool IsLoadingPacks { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportResourcePackCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand))]
    public partial bool HasVersions { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportResourcePackCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand))]
    public partial VersionOptionViewModel? SelectedVersion { get; set; }

    [ObservableProperty]
    public partial bool ShowEmptyState { get; set; }

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string GameDirectory { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasPacks { get; set; }

    [ObservableProperty]
    public partial bool ShowEmptyPacks { get; set; }

    [ObservableProperty]
    public partial bool ShowBrokenVersion { get; set; }

    [ObservableProperty]
    public partial string PackCountLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string InstanceHint { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ImportPackPath { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportResourcePackCommand))]
    [NotifyPropertyChangedFor(nameof(ImportPackButtonText))]
    public partial bool IsImporting { get; set; }

    [ObservableProperty]
    public partial bool HasMessage { get; set; }

    [ObservableProperty]
    public partial string Message { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool MessageIsError { get; set; }

    public string ImportPackButtonText => IsImporting ? "正在导入…" : "导入资源包";

    public bool IsVersionSelectionEnabled => !IsLoading && !IsBusy;

    public override Task OnNavigatedToAsync() => LoadAsync(clearMessage: true);

    partial void OnSelectedVersionChanged(VersionOptionViewModel? value)
    {
        if (!_loaded)
            return;

        _ = ReloadPacksAsync(value, resetMessage: true);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsLoading || IsBusy)
            return;

        await LoadAsync(clearMessage: true);
    }

    private bool CanOperateOnPacks() =>
        !IsLoading &&
        !IsLoadingPacks &&
        !IsBusy &&
        HasVersions &&
        SelectedVersion is { IsBroken: false } selected &&
        InstallRequestValidator.IsSafeVersionId(selected.Id);

    private bool CanImportResourcePack() => CanOperateOnPacks() && !IsImporting;

    [RelayCommand(CanExecute = nameof(CanOperateOnPacks))]
    private void OpenFolder()
    {
        if (!CanOperateOnPacks())
            return;

        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsValidGameDirectory(GameDirectory) ||
            !InstallRequestValidator.IsSafeVersionId(version.Id))
            return;

        var directory = Path.Combine(GameDirectory, "versions", version.Id, "resourcepacks");
        try
        {
            Directory.CreateDirectory(directory);
            _externalShell.OpenDirectory(directory);
            _logger.LogInformation("已打开资源包目录：{Directory}", directory);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogWarning("打开资源包目录失败：{ExceptionType}: {ExceptionMessage}", exception.GetType().Name, safeError);
            SetMessage("打开资源包目录失败：" + safeError, isError: true);
        }
    }

    [RelayCommand(CanExecute = nameof(CanImportResourcePack))]
    private async Task ImportResourcePackAsync()
    {
        if (!CanImportResourcePack())
            return;

        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsValidGameDirectory(GameDirectory))
            return;

        IsImporting = true;
        IsBusy = true;
        ClearMessage();
        try
        {
            var sourcePath = (ImportPackPath ?? string.Empty).Trim();
            var result = await _resourcePackService.ImportAsync(GameDirectory, version.Id, sourcePath);
            if (!result.Succeeded)
            {
                SetMessage(result.ErrorMessage ?? "导入资源包失败。", isError: true);
                _logger.LogWarning("导入资源包失败：{VersionId}：{Message}", version.Id, result.ErrorMessage);
                return;
            }

            var name = result.PackName ?? Path.GetFileName(sourcePath);
            ImportPackPath = string.Empty;
            SetMessage(
                $"已导入资源包 {name}（{FormatSize(result.SizeBytes ?? 0)}）。可点击「启用」使其随游戏加载。",
                isError: false);
            _logger.LogInformation("已导入资源包：{PackName} → 版本 {VersionId}", name, version.Id);
            await ReloadPacksAsync(version, resetMessage: false);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "导入资源包时出现未处理的异常：{VersionId}", version.Id);
            SetMessage("导入资源包失败：" + safeError, isError: true);
        }
        finally
        {
            IsImporting = false;
            IsBusy = false;
        }
    }

    private async Task TogglePackAsync(ResourcePackItemViewModel item)
    {
        if (IsBusy || IsLoading || IsLoadingPacks)
            return;

        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsValidGameDirectory(GameDirectory))
            return;

        var enable = !item.IsEnabled;
        IsBusy = true;
        item.IsBusy = true;
        ClearMessage();
        try
        {
            var result = await _resourcePackService.SetEnabledAsync(GameDirectory, version.Id, item.Name, enable);
            if (!result.Succeeded)
            {
                SetMessage(result.ErrorMessage ?? "修改资源包启用状态失败。", isError: true);
                _logger.LogWarning("修改资源包启用状态失败：{PackName}：{Message}", item.Name, result.ErrorMessage);
                return;
            }

            SetMessage(enable ? $"已启用资源包 {item.Name}。" : $"已禁用资源包 {item.Name}。", isError: false);
            _logger.LogInformation("已{Action}资源包：{PackName}", enable ? "启用" : "禁用", item.Name);
            await ReloadPacksAsync(version, resetMessage: false);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "修改资源包启用状态时出现未处理的异常：{PackName}", item.Name);
            SetMessage("修改资源包启用状态失败：" + safeError, isError: true);
        }
        finally
        {
            item.IsBusy = false;
            IsBusy = false;
        }
    }

    private Task RequestDeletePack(ResourcePackItemViewModel item)
    {
        if (IsBusy || IsLoading || IsLoadingPacks)
            return Task.CompletedTask;

        foreach (var pack in Packs)
            pack.IsConfirmingDelete = ReferenceEquals(pack, item);
        return Task.CompletedTask;
    }

    private void CancelDeletePack(ResourcePackItemViewModel item)
    {
        item.IsConfirmingDelete = false;
    }

    private async Task ConfirmDeletePackAsync(ResourcePackItemViewModel item)
    {
        if (IsBusy || IsLoading || IsLoadingPacks)
            return;

        var version = SelectedVersion;
        if (version is null || version.IsBroken || !IsValidGameDirectory(GameDirectory))
            return;

        IsBusy = true;
        item.IsBusy = true;
        ClearMessage();
        try
        {
            var result = await _resourcePackService.DeleteAsync(GameDirectory, version.Id, item.Name);
            if (!result.Succeeded)
            {
                SetMessage(result.ErrorMessage ?? "删除资源包失败。", isError: true);
                _logger.LogWarning("删除资源包失败：{PackName}：{Message}", item.Name, result.ErrorMessage);
                return;
            }

            SetMessage($"已删除资源包 {item.Name}。", isError: false);
            _logger.LogInformation("已删除资源包：{PackName}", item.Name);
            await ReloadPacksAsync(version, resetMessage: false);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "删除资源包时出现未处理的异常：{PackName}", item.Name);
            SetMessage("删除资源包失败：" + safeError, isError: true);
        }
        finally
        {
            item.IsBusy = false;
            IsBusy = false;
        }
    }

    private async Task LoadAsync(bool clearMessage)
    {
        if (IsLoading)
            return;

        _loaded = false;
        IsLoading = true;
        HasError = false;
        ErrorMessage = string.Empty;
        ShowEmptyState = false;
        HasVersions = false;
        SelectedVersion = null;
        Packs.Clear();
        HasPacks = false;
        ShowEmptyPacks = false;
        ShowBrokenVersion = false;
        PackCountLabel = string.Empty;
        InstanceHint = string.Empty;
        _packsRequestId++;
        IsLoadingPacks = false;
        if (clearMessage)
            ClearMessage();

        try
        {
            var settings = await _settingsService.LoadAsync();
            GameDirectory = settings.GameDirectory;
            if (!IsValidGameDirectory(GameDirectory))
            {
                ErrorMessage = "游戏目录尚未设置为有效的绝对路径。请前往设置填写 .minecraft 目录后再回来管理资源包。";
                HasError = true;
                Versions.Clear();
                HasVersions = false;
                return;
            }

            var versions = await _launcher.GetInstalledVersionsAsync(GameDirectory);
            var mapped = versions.Select(version => new VersionOptionViewModel(version)).ToList();
            Versions.Clear();
            foreach (var version in mapped)
                Versions.Add(version);
            HasVersions = mapped.Count > 0;
            ShowEmptyState = mapped.Count == 0;
            SelectedVersion = mapped.FirstOrDefault(version => !version.IsBroken) ?? mapped.FirstOrDefault();
            if (SelectedVersion is not null)
                await ReloadPacksAsync(SelectedVersion, resetMessage: false);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "读取游戏版本失败（资源包页）");
            Versions.Clear();
            HasVersions = false;
            Packs.Clear();
            HasPacks = false;
            ShowEmptyPacks = false;
            PackCountLabel = string.Empty;
            InstanceHint = string.Empty;
            HasError = true;
            ErrorMessage = "读取游戏版本失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message);
        }
        finally
        {
            IsLoading = false;
            _loaded = true;
        }
    }

    private async Task ReloadPacksAsync(VersionOptionViewModel? version, bool resetMessage)
    {
        var requestId = ++_packsRequestId;
        if (resetMessage)
            ClearMessage();
        Packs.Clear();
        HasPacks = false;
        ShowEmptyPacks = false;
        PackCountLabel = string.Empty;
        InstanceHint = string.Empty;
        if (version is null)
        {
            if (requestId == _packsRequestId)
                IsLoadingPacks = false;
            return;
        }

        ShowBrokenVersion = version.IsBroken;
        InstanceHint = version.IsBroken
            ? $"实例 {version.Id} 已损坏，无法管理资源包。"
            : $"实例 versions\\{version.Id} 的 resourcepacks/ 与 options.txt（只修改该实例，不修改共享 .minecraft 根目录）。";
        if (version.IsBroken || !InstallRequestValidator.IsSafeVersionId(version.Id))
        {
            if (requestId == _packsRequestId)
            {
                IsLoadingPacks = false;
                PackCountLabel = version.IsBroken ? "版本已损坏" : "版本 ID 无效";
            }

            return;
        }

        IsLoadingPacks = true;
        try
        {
            var result = await _resourcePackService.ListAsync(GameDirectory, version.Id);
            if (requestId != _packsRequestId)
                return;

            if (!result.Succeeded)
            {
                SetMessage(result.ErrorMessage ?? "读取资源包列表失败。", isError: true);
                PackCountLabel = "读取失败";
                return;
            }

            foreach (var info in result.Packs)
            {
                Packs.Add(new ResourcePackItemViewModel(
                    info,
                    TogglePackAsync,
                    RequestDeletePack,
                    ConfirmDeletePackAsync,
                    CancelDeletePack));
            }

            HasPacks = Packs.Count > 0;
            ShowEmptyPacks = !HasPacks;
            var enabledCount = Packs.Count(pack => pack.IsEnabled);
            PackCountLabel = Packs.Count == 0 ? "暂无资源包" : $"共 {Packs.Count} 个资源包（{enabledCount} 个已启用）";
            if (result.OptionsWarning is not null)
                SetMessage(result.OptionsWarning, isError: true);
        }
        catch (Exception exception)
        {
            if (requestId != _packsRequestId)
                return;

            _logger.LogError(exception, "读取资源包列表失败：{VersionId}", version.Id);
            SetMessage("读取资源包列表失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message), isError: true);
        }
        finally
        {
            if (requestId == _packsRequestId)
                IsLoadingPacks = false;
        }
    }

    private void SetMessage(string message, bool isError)
    {
        Message = SensitiveDataRedactor.RedactAndTruncate(message, 500);
        MessageIsError = isError;
        HasMessage = true;
    }

    private void ClearMessage()
    {
        Message = string.Empty;
        MessageIsError = false;
        HasMessage = false;
    }

    private static bool IsValidGameDirectory(string? gameDirectory) =>
        !string.IsNullOrWhiteSpace(gameDirectory) && Path.IsPathFullyQualified(gameDirectory);

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1024 * 1024 * 1024 => $"{bytes / 1024d / 1024d / 1024d:F1} GB",
        >= 1024 * 1024 => $"{bytes / 1024d / 1024d:F1} MB",
        >= 1024 => $"{bytes / 1024d:F0} KB",
        _ => $"{bytes} B"
    };
}
