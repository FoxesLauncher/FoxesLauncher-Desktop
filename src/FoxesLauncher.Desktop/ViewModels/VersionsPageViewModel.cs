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
/// “游戏版本”页：扫描当前游戏目录中由 ProjBobcat 能识别到的版本，并展示加载器、Java 要求与损坏原因；
/// 同时提供实例 zip 备份与从备份恢复（恢复只新建版本目录，不覆盖已有版本）、导出 Modrinth 整合包、重命名版本、批量备份与批量移到回收站。
/// </summary>
public sealed partial class VersionsPageViewModel : PageViewModelBase
{
    private readonly IGameLauncher _launcher;
    private readonly ISettingsService _settingsService;
    private readonly INavigationService _navigation;
    private readonly IInstanceBackupService _backupService;
    private readonly IModpackExportService _modpackExportService;
    private readonly IGameInstanceService _instanceService;
    private readonly IVersionLaunchOptionsService _versionLaunchOptionsService;
    private readonly ILogger<VersionsPageViewModel> _logger;
    private readonly List<VersionOptionViewModel> _pendingBatchTrashVersions = [];

    public VersionsPageViewModel(
        IGameLauncher launcher,
        ISettingsService settingsService,
        INavigationService navigation,
        IInstanceBackupService backupService,
        IModpackExportService modpackExportService,
        IGameInstanceService instanceService,
        IVersionLaunchOptionsService versionLaunchOptionsService,
        ILogger<VersionsPageViewModel> logger)
        : base(PageKeys.Versions)
    {
        _launcher = launcher;
        _settingsService = settingsService;
        _navigation = navigation;
        _backupService = backupService;
        _modpackExportService = modpackExportService;
        _instanceService = instanceService;
        _versionLaunchOptionsService = versionLaunchOptionsService;
        _logger = logger;
    }

    public ObservableCollection<VersionOptionViewModel> Versions { get; } = [];

    public ObservableCollection<BackupEntryViewModel> Backups { get; } = [];

    public ObservableCollection<TrashEntryViewModel> TrashEntries { get; } = [];

    public ObservableCollection<BatchVersionOptionViewModel> BatchVersions { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(BatchBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(BatchBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelBatchTrashCommand))]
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

    // ── 备份与恢复 ──

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    public partial VersionOptionViewModel? SelectedBackupVersion { get; set; }

    [ObservableProperty]
    public partial string RestoreTargetName { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameVersionCommand))]
    [NotifyPropertyChangedFor(nameof(BackupButtonText))]
    [NotifyCanExecuteChangedFor(nameof(BatchBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsBackingUp { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(BatchBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsRestoring { get; set; }

    [ObservableProperty]
    public partial bool HasBackups { get; set; }

    [ObservableProperty]
    public partial bool HasBackupMessage { get; set; }

    [ObservableProperty]
    public partial string BackupMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool BackupMessageIsError { get; set; }

    public string BackupButtonText => IsBackingUp ? "正在备份…" : "备份所选版本";

    // ── 导出 Modrinth 整合包（.mrpack） ──

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
    public partial VersionOptionViewModel? SelectedExportVersion { get; set; }

    [ObservableProperty]
    public partial string ExportPackName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ExportPackVersion { get; set; } = "1.0.0";

    [ObservableProperty]
    public partial string ExportPackPath { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyPropertyChangedFor(nameof(ExportModpackButtonText))]
    [NotifyCanExecuteChangedFor(nameof(BatchBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsExportingModpack { get; set; }

    [ObservableProperty]
    public partial bool HasExportMessage { get; set; }

    [ObservableProperty]
    public partial string ExportMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ExportMessageIsError { get; set; }

    public string ExportModpackButtonText => IsExportingModpack ? "正在导出…" : "导出整合包";

    // ── 重命名版本 ──

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameVersionCommand))]
    public partial VersionOptionViewModel? SelectedRenameVersion { get; set; }

    [ObservableProperty]
    public partial string RenameVersionName { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
    [NotifyPropertyChangedFor(nameof(RenameVersionButtonText))]
    [NotifyCanExecuteChangedFor(nameof(BatchBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsRenamingVersion { get; set; }

    [ObservableProperty]
    public partial bool HasRenameMessage { get; set; }

    [ObservableProperty]
    public partial string RenameMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool RenameMessageIsError { get; set; }

    public string RenameVersionButtonText => IsRenamingVersion ? "正在重命名…" : "重命名版本";

    // ── 回收站 ──

    [ObservableProperty]
    public partial bool HasTrash { get; set; }

    [ObservableProperty]
    public partial bool HasTrashMessage { get; set; }

    [ObservableProperty]
    public partial string TrashMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool TrashMessageIsError { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(BatchBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsOperatingTrash { get; set; }

    // ── 批量操作 ──

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameVersionCommand))]
    [NotifyPropertyChangedFor(nameof(IsOperatingBatch))]
    [NotifyPropertyChangedFor(nameof(BatchBackupButtonText))]
    [NotifyCanExecuteChangedFor(nameof(BatchBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsBackingUpBatch { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameVersionCommand))]
    [NotifyPropertyChangedFor(nameof(IsOperatingBatch))]
    [NotifyPropertyChangedFor(nameof(BatchTrashButtonText))]
    [NotifyCanExecuteChangedFor(nameof(BatchBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsDeletingBatch { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBatchCardVisible))]
    public partial bool HasBatchVersions { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBatchCardVisible))]
    public partial bool HasBatchMessage { get; set; }

    [ObservableProperty]
    public partial string BatchMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool BatchMessageIsError { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelBatchTrashCommand))]
    [NotifyCanExecuteChangedFor(nameof(BatchBackupCommand))]
    public partial bool IsConfirmingBatchTrash { get; set; }

    [ObservableProperty]
    public partial string BatchTrashConfirmationText { get; set; } = string.Empty;

    public bool IsOperatingBatch => IsBackingUpBatch || IsDeletingBatch;

    public int SelectedBatchCount => BatchVersions.Count(item => item.IsSelected);

    public bool HasBatchSelection => SelectedBatchCount > 0;

    /// <summary>全部可选版本被移走后仍显示卡片，确保批量结果汇总可见。</summary>
    public bool IsBatchCardVisible => HasBatchVersions || HasBatchMessage;

    public string BatchSelectionLabel => SelectedBatchCount == 0 ? "尚未勾选版本" : $"已勾选 {SelectedBatchCount} 个版本";

    public string BatchBackupButtonText => IsBackingUpBatch ? "正在备份…" : "批量备份所选版本";

    public string BatchTrashButtonText => IsDeletingBatch ? "正在移到回收站…" : "批量移到回收站";

    public override Task OnNavigatedToAsync() => LoadAsync();

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync()
    {
        if (!CanRefresh())
            return;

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

    private bool CanBackupSelectedVersion() =>
        !IsLoading &&
        !IsBackingUp &&
        !IsRestoring &&
        !IsExportingModpack &&
        !IsRenamingVersion &&
        !IsOperatingTrash &&
        !IsOperatingBatch &&
        !IsConfirmingBatchTrash &&
        HasVersions &&
        SelectedBackupVersion is { IsBroken: false } selected &&
        InstallRequestValidator.IsSafeVersionId(selected.Id);

    [RelayCommand(CanExecute = nameof(CanBackupSelectedVersion))]
    private async Task BackupSelectedVersionAsync()
    {
        var selected = SelectedBackupVersion;
        if (selected is null || selected.IsBroken || IsLoading || IsBackingUp || IsRestoring || IsExportingModpack || IsRenamingVersion || IsOperatingTrash || IsOperatingBatch || IsConfirmingBatchTrash)
            return;

        var gameDirectory = GameDirectory;
        if (!IsValidGameDirectory(gameDirectory))
        {
            SetBackupMessage("游戏目录尚未设置为有效的绝对路径，无法备份。", isError: true);
            return;
        }

        IsBackingUp = true;
        ClearBackupMessage();
        try
        {
            var result = await _backupService.BackupAsync(new InstanceBackupRequest
            {
                GameDirectory = gameDirectory,
                VersionId = selected.Id
            });
            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "备份实例失败。";
                SetBackupMessage(message, isError: true);
                _logger.LogWarning("备份实例失败：{VersionId}：{Message}", selected.Id, message);
                return;
            }

            SetBackupMessage(
                $"已备份版本 {selected.Id} 到 backups\\{Path.GetFileName(result.BackupFilePath)}（{result.FileCount} 个文件，源大小 {FormatSize(result.SourceBytes)}，压缩包 {FormatSize(result.ArchiveBytes)}）。",
                isError: false);
            _logger.LogInformation("已备份实例：{VersionId} → {BackupPath}", selected.Id, result.BackupFilePath);
            await LoadBackupsAsync(gameDirectory);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "备份实例时出现未处理的异常：{VersionId}", selected.Id);
            SetBackupMessage("备份实例失败：" + safeError, isError: true);
        }
        finally
        {
            IsBackingUp = false;
        }
    }

    private bool CanExportModpack() =>
        !IsLoading &&
        !IsBackingUp &&
        !IsRestoring &&
        !IsExportingModpack &&
        !IsRenamingVersion &&
        !IsOperatingTrash &&
        !IsOperatingBatch &&
        !IsConfirmingBatchTrash &&
        HasVersions &&
        SelectedExportVersion is { IsBroken: false } selected &&
        InstallRequestValidator.IsSafeVersionId(selected.Id);

    [RelayCommand(CanExecute = nameof(CanExportModpack))]
    private async Task ExportModpackAsync()
    {
        var selected = SelectedExportVersion;
        if (selected is null || selected.IsBroken || IsLoading || IsBackingUp || IsRestoring || IsExportingModpack || IsRenamingVersion || IsOperatingTrash || IsOperatingBatch || IsConfirmingBatchTrash)
            return;

        var gameDirectory = GameDirectory;
        if (!IsValidGameDirectory(gameDirectory))
        {
            SetExportMessage("游戏目录尚未设置为有效的绝对路径，无法导出整合包。", isError: true);
            return;
        }

        var name = (ExportPackName ?? string.Empty).Trim();
        var version = (ExportPackVersion ?? string.Empty).Trim();
        var outputPath = (ExportPackPath ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            SetExportMessage("请填写整合包名称。", isError: true);
            return;
        }
        if (outputPath.Length == 0 || !Path.IsPathFullyQualified(outputPath) ||
            !outputPath.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase))
        {
            SetExportMessage("输出路径必须是绝对路径的 .mrpack 文件。", isError: true);
            return;
        }

        IsExportingModpack = true;
        ClearExportMessage();
        try
        {
            var result = await _modpackExportService.ExportAsync(new ModpackExportRequest
            {
                GameDirectory = gameDirectory,
                VersionId = selected.Id,
                OutputPath = outputPath,
                Name = name,
                Version = version
            });
            if (!result.Succeeded)
            {
                SetExportMessage(result.ErrorMessage ?? "导出整合包失败。", isError: true);
                _logger.LogWarning("导出整合包失败：{VersionId}：{Message}", selected.Id, result.ErrorMessage);
                return;
            }

            SetExportMessage(
                $"已导出整合包「{result.Name} {result.Version}」到 {result.OutputPath}：{result.ModrinthFileCount} 个 Modrinth 文件，{result.BundledModCount} 个随包 mod，{result.OverrideFileCount} 个覆盖文件（压缩包 {FormatSize(result.ArchiveBytes)}）。",
                isError: false);
            _logger.LogInformation("已导出整合包：{VersionId} → {OutputPath}", selected.Id, result.OutputPath);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "导出整合包时出现未处理的异常：{VersionId}", selected.Id);
            SetExportMessage("导出整合包失败：" + safeError, isError: true);
        }
        finally
        {
            IsExportingModpack = false;
        }
    }

    private bool CanRenameVersion() =>
        !IsLoading &&
        !IsBackingUp &&
        !IsRestoring &&
        !IsExportingModpack &&
        !IsRenamingVersion &&
        !IsOperatingTrash &&
        !IsOperatingBatch &&
        !IsConfirmingBatchTrash &&
        HasVersions &&
        SelectedRenameVersion is { IsBroken: false } selected &&
        InstallRequestValidator.IsSafeVersionId(selected.Id);

    [RelayCommand(CanExecute = nameof(CanRenameVersion))]
    private async Task RenameVersionAsync()
    {
        var selected = SelectedRenameVersion;
        if (selected is null || selected.IsBroken || IsLoading || IsBackingUp || IsRestoring || IsExportingModpack || IsRenamingVersion || IsOperatingTrash || IsOperatingBatch || IsConfirmingBatchTrash)
            return;

        var gameDirectory = GameDirectory;
        if (!IsValidGameDirectory(gameDirectory))
        {
            SetRenameMessage("游戏目录尚未设置为有效的绝对路径，无法重命名版本。", isError: true);
            return;
        }

        var newName = (RenameVersionName ?? string.Empty).Trim();
        if (newName.Length == 0)
        {
            SetRenameMessage("请填写新的版本名。", isError: true);
            return;
        }

        IsRenamingVersion = true;
        ClearRenameMessage();
        try
        {
            var result = await _instanceService.RenameVersionAsync(gameDirectory, selected.Id, newName);
            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "重命名版本失败。";
                SetRenameMessage(message, isError: true);
                _logger.LogWarning("重命名版本失败：{VersionId}：{Message}", selected.Id, message);
                return;
            }

            var targetId = result.NewVersionId ?? newName;
            var migrationNote = await MigrateLaunchOptionsAsync(selected.Id, targetId);

            await LoadAsync();
            SelectedRenameVersion = Versions.FirstOrDefault(version => version.Id == targetId) ?? SelectedRenameVersion;
            RenameVersionName = string.Empty;
            SetRenameMessage(
                $"已把版本 {selected.Id} 重命名为 {targetId}（versions/{targetId}），已刷新版本列表。" + migrationNote,
                isError: false);
            _logger.LogInformation("已重命名版本：{OldVersionId} → {NewVersionId}", selected.Id, targetId);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "重命名版本时出现未处理的异常：{VersionId}", selected.Id);
            SetRenameMessage("重命名版本失败：" + safeError, isError: true);
        }
        finally
        {
            IsRenamingVersion = false;
        }
    }

    /// <summary>把旧版本 ID 的按版本启动设置迁移到新版本 ID；失败只记日志并在成功消息里提示，不阻断重命名。</summary>
    private async Task<string> MigrateLaunchOptionsAsync(string oldVersionId, string newVersionId)
    {
        try
        {
            var overrides = await _versionLaunchOptionsService.LoadAsync();
            if (!overrides.TryGetValue(oldVersionId, out var stored))
                return string.Empty;

            await _versionLaunchOptionsService.SaveAsync(newVersionId, stored);
            try
            {
                await _versionLaunchOptionsService.DeleteAsync(oldVersionId);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    "迁移版本 {OldVersionId} 的启动设置后清理旧条目失败：{ExceptionType}: {ExceptionMessage}",
                    oldVersionId,
                    exception.GetType().Name,
                    SensitiveDataRedactor.RedactAndTruncate(exception.Message));
            }

            return "该版本的专属启动设置已一并迁移。";
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                "迁移版本 {OldVersionId} 的启动设置失败：{ExceptionType}: {ExceptionMessage}",
                oldVersionId,
                exception.GetType().Name,
                SensitiveDataRedactor.RedactAndTruncate(exception.Message));
            return "该版本的专属启动设置未迁移，请在首页「启动设置」重新保存。";
        }
    }

    private async Task RestoreBackupAsync(BackupEntryViewModel item)
    {
        if (IsLoading || IsBackingUp || IsRestoring || IsExportingModpack || IsRenamingVersion || IsOperatingTrash || IsOperatingBatch || IsConfirmingBatchTrash || item.IsRestoring)
            return;

        var gameDirectory = GameDirectory;
        if (!IsValidGameDirectory(gameDirectory))
        {
            SetBackupMessage("游戏目录尚未设置为有效的绝对路径，无法恢复。", isError: true);
            return;
        }

        var targetName = (RestoreTargetName ?? string.Empty).Trim();
        IsRestoring = true;
        item.IsRestoring = true;
        ClearBackupMessage();
        try
        {
            var result = await _backupService.RestoreAsync(new InstanceRestoreRequest
            {
                GameDirectory = gameDirectory,
                BackupFilePath = item.FilePath,
                TargetVersionId = targetName.Length == 0 ? null : targetName
            });
            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "恢复备份失败。";
                SetBackupMessage(message, isError: true);
                _logger.LogWarning("恢复备份失败：{BackupPath}：{Message}", item.FilePath, message);
                return;
            }

            SetBackupMessage(
                $"已从备份 {item.FileName} 恢复为版本 {result.VersionId}（{result.FileCount} 个文件，{FormatSize(result.TotalBytes)}），已刷新版本列表。",
                isError: false);
            _logger.LogInformation("已从备份恢复实例：{BackupPath} → {VersionId}", item.FilePath, result.VersionId);
            await LoadAsync();
            SelectedBackupVersion = Versions.FirstOrDefault(version => version.Id == result.VersionId) ?? SelectedBackupVersion;
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "恢复备份时出现未处理的异常：{BackupPath}", item.FilePath);
            SetBackupMessage("恢复备份失败：" + safeError, isError: true);
        }
        finally
        {
            item.IsRestoring = false;
            IsRestoring = false;
        }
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
        SelectedBackupVersion = null;
        SelectedExportVersion = null;
        SelectedRenameVersion = null;
        ClearExportMessage();
        ClearRenameMessage();
        Backups.Clear();
        HasBackups = false;
        TrashEntries.Clear();
        HasTrash = false;
        BatchVersions.Clear();
        HasBatchVersions = false;
        _pendingBatchTrashVersions.Clear();
        IsConfirmingBatchTrash = false;
        BatchTrashConfirmationText = string.Empty;
        ClearBatchMessage();
        OnBatchSelectionChanged();

        try
        {
            var settings = await _settingsService.LoadAsync();
            GameDirectory = settings.GameDirectory;

            if (!IsValidGameDirectory(GameDirectory))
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
            SelectedBackupVersion = mapped.FirstOrDefault(version => !version.IsBroken) ?? mapped.FirstOrDefault();
            SelectedExportVersion = mapped.FirstOrDefault(version => !version.IsBroken) ?? mapped.FirstOrDefault();
            SelectedRenameVersion = mapped.FirstOrDefault(version => !version.IsBroken) ?? mapped.FirstOrDefault();
            BatchVersions.Clear();
            foreach (var version in mapped)
                BatchVersions.Add(new BatchVersionOptionViewModel(version, OnBatchSelectionChanged));
            HasBatchVersions = BatchVersions.Any(item => item.IsSelectable);
            OnBatchSelectionChanged();
            UpdateBatchSelectionEnabled();
            await LoadBackupsAsync(GameDirectory);
            await LoadTrashAsync(GameDirectory);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "扫描游戏版本失败");
            Versions.Clear();
            HasVersions = false;
            CountLabel = string.Empty;
            TrashEntries.Clear();
            HasTrash = false;
            BatchVersions.Clear();
            HasBatchVersions = false;
            OnBatchSelectionChanged();
            HasError = true;
            ErrorMessage = "扫描游戏版本失败：" + exception.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadBackupsAsync(string gameDirectory)
    {
        try
        {
            var backups = await _backupService.ListBackupsAsync(gameDirectory);
            Backups.Clear();
            foreach (var info in backups)
                Backups.Add(new BackupEntryViewModel(info, RestoreBackupAsync));
            HasBackups = Backups.Count > 0;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                "读取备份列表失败：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            Backups.Clear();
            HasBackups = false;
            SetBackupMessage("读取备份列表失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200), isError: true);
        }
    }

    private async Task LoadTrashAsync(string gameDirectory)
    {
        try
        {
            var entries = await _instanceService.ListTrashAsync(gameDirectory);
            TrashEntries.Clear();
            foreach (var info in entries)
            {
                TrashEntries.Add(new TrashEntryViewModel(
                    info,
                    RestoreTrashAsync,
                    RequestDeleteTrash,
                    ConfirmDeleteTrashAsync,
                    CancelDeleteTrash));
            }

            HasTrash = TrashEntries.Count > 0;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                "读取回收站失败：{ExceptionType}: {ExceptionMessage}",
                exception.GetType().Name,
                SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            TrashEntries.Clear();
            HasTrash = false;
            SetTrashMessage("读取回收站失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200), isError: true);
        }
    }

    private async Task RestoreTrashAsync(TrashEntryViewModel item)
    {
        if (IsLoading || IsBackingUp || IsRestoring || IsExportingModpack || IsRenamingVersion || IsOperatingTrash || IsOperatingBatch || IsConfirmingBatchTrash || item.IsBusy)
            return;

        var gameDirectory = GameDirectory;
        if (!IsValidGameDirectory(gameDirectory))
        {
            SetTrashMessage("游戏目录尚未设置为有效的绝对路径，无法恢复版本。", isError: true);
            return;
        }

        IsOperatingTrash = true;
        item.IsBusy = true;
        ClearTrashMessage();
        try
        {
            var result = await _instanceService.RestoreTrashAsync(gameDirectory, item.EntryName);
            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "从回收站恢复版本失败。";
                SetTrashMessage(message, isError: true);
                _logger.LogWarning("从回收站恢复版本失败：{EntryName}：{Message}", item.EntryName, message);
                return;
            }

            var restoredId = result.VersionId;
            _logger.LogInformation("已从回收站恢复版本：{EntryName} → {VersionId}", item.EntryName, restoredId);
            await LoadAsync();
            var restored = Versions.FirstOrDefault(version => string.Equals(version.Id, restoredId, StringComparison.OrdinalIgnoreCase));
            if (restored is not null)
            {
                SelectedBackupVersion = restored;
                SelectedExportVersion = restored;
                SelectedRenameVersion = restored;
            }

            SetTrashMessage(
                $"已从回收站恢复版本 {restoredId}（{result.FileCount} 个文件，{FormatSize(result.TotalBytes)}），已刷新版本列表。",
                isError: false);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "从回收站恢复版本时出现未处理的异常：{EntryName}", item.EntryName);
            SetTrashMessage("从回收站恢复版本失败：" + safeError, isError: true);
        }
        finally
        {
            item.IsBusy = false;
            IsOperatingTrash = false;
        }
    }

    private Task RequestDeleteTrash(TrashEntryViewModel item)
    {
        if (IsLoading || IsBackingUp || IsRestoring || IsExportingModpack || IsRenamingVersion || IsOperatingTrash || IsOperatingBatch || IsConfirmingBatchTrash || item.IsBusy)
            return Task.CompletedTask;

        foreach (var entry in TrashEntries)
            entry.IsConfirmingDelete = ReferenceEquals(entry, item);
        return Task.CompletedTask;
    }

    private void CancelDeleteTrash(TrashEntryViewModel item)
    {
        item.IsConfirmingDelete = false;
    }

    private async Task ConfirmDeleteTrashAsync(TrashEntryViewModel item)
    {
        if (IsLoading || IsBackingUp || IsRestoring || IsExportingModpack || IsRenamingVersion || IsOperatingTrash || IsOperatingBatch || IsConfirmingBatchTrash || item.IsBusy)
            return;

        var gameDirectory = GameDirectory;
        if (!IsValidGameDirectory(gameDirectory))
        {
            SetTrashMessage("游戏目录尚未设置为有效的绝对路径，无法永久删除回收站条目。", isError: true);
            return;
        }

        var hasInstalledSameId = Versions.Any(version => string.Equals(version.Id, item.VersionId, StringComparison.OrdinalIgnoreCase));
        var hasOtherTrashSameId = TrashEntries.Any(entry => !ReferenceEquals(entry, item) && string.Equals(entry.VersionId, item.VersionId, StringComparison.OrdinalIgnoreCase));

        IsOperatingTrash = true;
        item.IsBusy = true;
        ClearTrashMessage();
        try
        {
            var result = await _instanceService.DeleteTrashEntryAsync(gameDirectory, item.EntryName);
            if (!result.Succeeded)
            {
                var message = result.ErrorMessage ?? "永久删除回收站条目失败。";
                SetTrashMessage(message, isError: true);
                _logger.LogWarning("永久删除回收站条目失败：{EntryName}：{Message}", item.EntryName, message);
                return;
            }

            if (!hasInstalledSameId && !hasOtherTrashSameId)
            {
                try
                {
                    await _versionLaunchOptionsService.DeleteAsync(item.VersionId);
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(
                        "永久删除回收站条目 {EntryName} 后清理版本 {VersionId} 的启动设置失败：{ExceptionType}: {ExceptionMessage}",
                        item.EntryName,
                        item.VersionId,
                        exception.GetType().Name,
                        SensitiveDataRedactor.RedactAndTruncate(exception.Message));
                }
            }

            _logger.LogInformation("已永久删除回收站条目：{EntryName}（版本 {VersionId}）", item.EntryName, item.VersionId);
            await LoadAsync();
            SetTrashMessage($"已永久删除回收站条目 {item.EntryName}（版本 {item.VersionId}）。", isError: false);
        }
        catch (Exception exception)
        {
            var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message);
            _logger.LogError(exception, "永久删除回收站条目时出现未处理的异常：{EntryName}", item.EntryName);
            SetTrashMessage("永久删除回收站条目失败：" + safeError, isError: true);
        }
        finally
        {
            item.IsBusy = false;
            IsOperatingTrash = false;
        }
    }

    private void SetTrashMessage(string message, bool isError)
    {
        TrashMessage = SensitiveDataRedactor.RedactAndTruncate(message, 500);
        TrashMessageIsError = isError;
        HasTrashMessage = true;
    }

    private void ClearTrashMessage()
    {
        TrashMessage = string.Empty;
        TrashMessageIsError = false;
        HasTrashMessage = false;
    }

    [RelayCommand(CanExecute = nameof(CanBatchBackup))]
    private async Task BatchBackupAsync()
    {
        var selected = GetSelectedBatchVersions();
        if (!CanBatchBackup() || selected.Count == 0)
            return;

        var gameDirectory = GameDirectory;
        if (!IsValidGameDirectory(gameDirectory))
        {
            SetBatchMessage("游戏目录尚未设置为有效的绝对路径，无法批量备份。", isError: true);
            return;
        }

        IsBackingUpBatch = true;
        ClearBatchMessage();
        var succeeded = new List<string>();
        var failures = new List<string>();
        try
        {
            foreach (var version in selected)
            {
                try
                {
                    var result = await _backupService.BackupAsync(new InstanceBackupRequest
                    {
                        GameDirectory = gameDirectory,
                        VersionId = version.Id
                    });
                    if (result.Succeeded)
                    {
                        succeeded.Add(version.Id);
                        _logger.LogInformation("已备份实例（批量）：{VersionId} → {BackupPath}", version.Id, result.BackupFilePath);
                    }
                    else
                    {
                        var message = SensitiveDataRedactor.RedactAndTruncate(result.ErrorMessage ?? "备份实例失败。", 120);
                        failures.Add($"{version.Id}（{message}）");
                        _logger.LogWarning("批量备份实例失败：{VersionId}：{Message}", version.Id, message);
                    }
                }
                catch (Exception exception)
                {
                    var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message, 120);
                    failures.Add($"{version.Id}（{safeError}）");
                    _logger.LogError(exception, "批量备份实例时出现未处理的异常：{VersionId}", version.Id);
                }
            }

            if (succeeded.Count > 0)
                await LoadBackupsAsync(gameDirectory);

            if (failures.Count == 0)
            {
                SetBatchMessage(
                    $"已批量备份 {succeeded.Count} 个版本：{string.Join("、", succeeded)}；备份文件已写入 backups/。",
                    isError: false);
            }
            else if (succeeded.Count == 0)
            {
                SetBatchMessage($"批量备份失败：{string.Join("；", failures)}", isError: true);
            }
            else
            {
                SetBatchMessage(
                    $"批量备份完成：成功 {succeeded.Count} 个（{string.Join("、", succeeded)}），失败 {failures.Count} 个：{string.Join("；", failures)}。",
                    isError: true);
            }
        }
        finally
        {
            IsBackingUpBatch = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRequestBatchTrash))]
    private void RequestBatchTrash()
    {
        if (!CanRequestBatchTrash())
            return;

        var selected = GetSelectedBatchVersions();
        if (selected.Count == 0)
            return;

        _pendingBatchTrashVersions.Clear();
        _pendingBatchTrashVersions.AddRange(selected);
        BatchTrashConfirmationText =
            $"将把所选 {selected.Count} 个版本移到游戏目录的 trash/ 回收站：{string.Join("、", selected.Select(version => version.Id))}（含 mods、config、saves 等全部文件；专属启动设置保留，可在下方「回收站」恢复或永久删除）。";
        IsConfirmingBatchTrash = true;
    }

    [RelayCommand(CanExecute = nameof(CanCancelBatchTrash))]
    private void CancelBatchTrash()
    {
        _pendingBatchTrashVersions.Clear();
        IsConfirmingBatchTrash = false;
        BatchTrashConfirmationText = string.Empty;
    }

    [RelayCommand(CanExecute = nameof(CanConfirmBatchTrash))]
    private async Task ConfirmBatchTrashAsync()
    {
        if (!CanConfirmBatchTrash() || _pendingBatchTrashVersions.Count == 0)
            return;

        var versions = _pendingBatchTrashVersions.ToList();
        _pendingBatchTrashVersions.Clear();
        var gameDirectory = GameDirectory;
        if (!IsValidGameDirectory(gameDirectory))
        {
            IsConfirmingBatchTrash = false;
            BatchTrashConfirmationText = string.Empty;
            SetBatchMessage("游戏目录尚未设置为有效的绝对路径，无法批量移到回收站。", isError: true);
            return;
        }

        IsDeletingBatch = true;
        IsConfirmingBatchTrash = false;
        BatchTrashConfirmationText = string.Empty;
        ClearBatchMessage();
        var succeeded = new List<string>();
        var failures = new List<string>();
        var totalFiles = 0;
        long totalBytes = 0;
        try
        {
            foreach (var version in versions)
            {
                try
                {
                    var result = await _instanceService.TrashVersionAsync(gameDirectory, version.Id);
                    if (result.Succeeded)
                    {
                        var entryName = string.IsNullOrEmpty(result.EntryName) ? version.Id : result.EntryName!;
                        succeeded.Add($"{version.Id} → trash\\{entryName}");
                        totalFiles += result.FileCount;
                        totalBytes += result.TotalBytes;
                        _logger.LogInformation(
                            "已把版本移到回收站（批量）：{VersionId} → trash/{EntryName}（{FileCount} 个文件，{TotalBytes} 字节）",
                            version.Id,
                            entryName,
                            result.FileCount,
                            result.TotalBytes);
                    }
                    else
                    {
                        var message = SensitiveDataRedactor.RedactAndTruncate(result.ErrorMessage ?? "删除版本失败。", 120);
                        failures.Add($"{version.Id}（{message}）");
                        _logger.LogWarning("批量移到回收站失败：{VersionId}：{Message}", version.Id, message);
                    }
                }
                catch (Exception exception)
                {
                    var safeError = SensitiveDataRedactor.RedactAndTruncate(exception.Message, 120);
                    failures.Add($"{version.Id}（{safeError}）");
                    _logger.LogError(exception, "批量移到回收站时出现未处理的异常：{VersionId}", version.Id);
                }
            }

            await LoadAsync();

            if (failures.Count == 0)
            {
                SetBatchMessage(
                    $"已把 {succeeded.Count} 个版本移到回收站（共 {totalFiles} 个文件，{FormatSize(totalBytes)}）：{string.Join("；", succeeded)}。可在下方「回收站」恢复或永久删除。",
                    isError: false);
            }
            else if (succeeded.Count == 0)
            {
                SetBatchMessage($"批量移到回收站失败：{string.Join("；", failures)}", isError: true);
            }
            else
            {
                SetBatchMessage(
                    $"批量移到回收站完成：成功 {succeeded.Count} 个（{string.Join("；", succeeded)}），失败 {failures.Count} 个：{string.Join("；", failures)}。",
                    isError: true);
            }
        }
        finally
        {
            IsDeletingBatch = false;
        }
    }

    private bool CanRefresh() =>
        !IsLoading &&
        !IsBackingUp &&
        !IsRestoring &&
        !IsExportingModpack &&
        !IsRenamingVersion &&
        !IsOperatingTrash &&
        !IsOperatingBatch;

    private bool CanBatchBackup() => CanBatchOperate();

    private bool CanRequestBatchTrash() => CanBatchOperate();

    private bool CanConfirmBatchTrash() =>
        IsConfirmingBatchTrash &&
        !IsLoading &&
        !IsBackingUp &&
        !IsRestoring &&
        !IsExportingModpack &&
        !IsRenamingVersion &&
        !IsOperatingTrash &&
        !IsOperatingBatch;

    private bool CanCancelBatchTrash() => IsConfirmingBatchTrash && !IsOperatingBatch;

    private bool CanBatchOperate() =>
        !IsLoading &&
        !IsBackingUp &&
        !IsRestoring &&
        !IsExportingModpack &&
        !IsRenamingVersion &&
        !IsOperatingTrash &&
        !IsOperatingBatch &&
        !IsConfirmingBatchTrash &&
        HasVersions &&
        BatchSelectionIsValid();

    private bool BatchSelectionIsValid()
    {
        var selected = GetSelectedBatchVersions();
        return selected.Count > 0 &&
               selected.Count == SelectedBatchCount &&
               selected.All(version => InstallRequestValidator.IsSafeVersionId(version.Id));
    }

    private List<VersionOptionViewModel> GetSelectedBatchVersions() =>
        BatchVersions
            .Where(item => item.IsSelected && !item.IsBroken)
            .Select(item => item.Version)
            .ToList();

    /// <summary>勾选变化时刷新派生属性与命令可用性；若正在等待“批量移到回收站”的二次确认，则取消确认（确认内容必须对应当前选择）。</summary>
    partial void OnIsBackingUpBatchChanged(bool value) => UpdateBatchSelectionEnabled();

    partial void OnIsDeletingBatchChanged(bool value) => UpdateBatchSelectionEnabled();

    /// <summary>批量操作执行中关闭勾选框（确认期间仍可改选，改选会取消确认）。</summary>
    private void UpdateBatchSelectionEnabled()
    {
        var enabled = !IsOperatingBatch;
        foreach (var item in BatchVersions)
            item.IsSelectionEnabled = enabled;
    }

    private void OnBatchSelectionChanged()
    {
        if (IsConfirmingBatchTrash)
        {
            _pendingBatchTrashVersions.Clear();
            IsConfirmingBatchTrash = false;
            BatchTrashConfirmationText = string.Empty;
        }

        OnPropertyChanged(nameof(SelectedBatchCount));
        OnPropertyChanged(nameof(HasBatchSelection));
        OnPropertyChanged(nameof(BatchSelectionLabel));
        BatchBackupCommand.NotifyCanExecuteChanged();
        RequestBatchTrashCommand.NotifyCanExecuteChanged();
        ConfirmBatchTrashCommand.NotifyCanExecuteChanged();
        CancelBatchTrashCommand.NotifyCanExecuteChanged();
    }

    private void SetBatchMessage(string message, bool isError)
    {
        BatchMessage = SensitiveDataRedactor.RedactAndTruncate(message, 1200);
        BatchMessageIsError = isError;
        HasBatchMessage = true;
    }

    private void ClearBatchMessage()
    {
        BatchMessage = string.Empty;
        BatchMessageIsError = false;
        HasBatchMessage = false;
    }

    private void SetBackupMessage(string message, bool isError)
    {
        BackupMessage = SensitiveDataRedactor.RedactAndTruncate(message, 400);
        BackupMessageIsError = isError;
        HasBackupMessage = true;
    }

    private void ClearBackupMessage()
    {
        BackupMessage = string.Empty;
        BackupMessageIsError = false;
        HasBackupMessage = false;
    }

    private void SetExportMessage(string message, bool isError)
    {
        ExportMessage = SensitiveDataRedactor.RedactAndTruncate(message, 400);
        ExportMessageIsError = isError;
        HasExportMessage = true;
    }

    private void ClearExportMessage()
    {
        ExportMessage = string.Empty;
        ExportMessageIsError = false;
        HasExportMessage = false;
    }

    private void SetRenameMessage(string message, bool isError)
    {
        RenameMessage = SensitiveDataRedactor.RedactAndTruncate(message, 400);
        RenameMessageIsError = isError;
        HasRenameMessage = true;
    }

    private void ClearRenameMessage()
    {
        RenameMessage = string.Empty;
        RenameMessageIsError = false;
        HasRenameMessage = false;
    }

    private static bool IsValidGameDirectory(string? gameDirectory) =>
        !string.IsNullOrWhiteSpace(gameDirectory) && Path.IsPathFullyQualified(gameDirectory);

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1024L * 1024 * 1024 => $"{bytes / 1024d / 1024d / 1024d:F1} GB",
        >= 1024 * 1024 => $"{bytes / 1024d / 1024d:F1} MB",
        >= 1024 => $"{bytes / 1024d:F0} KB",
        _ => $"{bytes} B"
    };
}
