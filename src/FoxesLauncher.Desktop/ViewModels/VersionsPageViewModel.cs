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
/// 同时提供实例 zip 备份与从备份恢复（恢复只新建版本目录，不覆盖已有版本）。
/// </summary>
public sealed partial class VersionsPageViewModel : PageViewModelBase
{
    private readonly IGameLauncher _launcher;
    private readonly ISettingsService _settingsService;
    private readonly INavigationService _navigation;
    private readonly IInstanceBackupService _backupService;
    private readonly IModpackExportService _modpackExportService;
    private readonly ILogger<VersionsPageViewModel> _logger;

    public VersionsPageViewModel(
        IGameLauncher launcher,
        ISettingsService settingsService,
        INavigationService navigation,
        IInstanceBackupService backupService,
        IModpackExportService modpackExportService,
        ILogger<VersionsPageViewModel> logger)
        : base(PageKeys.Versions)
    {
        _launcher = launcher;
        _settingsService = settingsService;
        _navigation = navigation;
        _backupService = backupService;
        _modpackExportService = modpackExportService;
        _logger = logger;
    }

    public ObservableCollection<VersionOptionViewModel> Versions { get; } = [];

    public ObservableCollection<BackupEntryViewModel> Backups { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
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
    [NotifyPropertyChangedFor(nameof(BackupButtonText))]
    public partial bool IsBackingUp { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackupSelectedVersionCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportModpackCommand))]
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
    [NotifyPropertyChangedFor(nameof(ExportModpackButtonText))]
    public partial bool IsExportingModpack { get; set; }

    [ObservableProperty]
    public partial bool HasExportMessage { get; set; }

    [ObservableProperty]
    public partial string ExportMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ExportMessageIsError { get; set; }

    public string ExportModpackButtonText => IsExportingModpack ? "正在导出…" : "导出整合包";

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

    private bool CanBackupSelectedVersion() =>
        !IsLoading &&
        !IsBackingUp &&
        !IsRestoring &&
        !IsExportingModpack &&
        HasVersions &&
        SelectedBackupVersion is { IsBroken: false } selected &&
        InstallRequestValidator.IsSafeVersionId(selected.Id);

    [RelayCommand(CanExecute = nameof(CanBackupSelectedVersion))]
    private async Task BackupSelectedVersionAsync()
    {
        var selected = SelectedBackupVersion;
        if (selected is null || selected.IsBroken || IsLoading || IsBackingUp || IsRestoring || IsExportingModpack)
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
        HasVersions &&
        SelectedExportVersion is { IsBroken: false } selected &&
        InstallRequestValidator.IsSafeVersionId(selected.Id);

    [RelayCommand(CanExecute = nameof(CanExportModpack))]
    private async Task ExportModpackAsync()
    {
        var selected = SelectedExportVersion;
        if (selected is null || selected.IsBroken || IsLoading || IsBackingUp || IsRestoring || IsExportingModpack)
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

    private async Task RestoreBackupAsync(BackupEntryViewModel item)
    {
        if (IsLoading || IsBackingUp || IsRestoring || IsExportingModpack || item.IsRestoring)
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
        ClearExportMessage();
        Backups.Clear();
        HasBackups = false;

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
            await LoadBackupsAsync(GameDirectory);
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
