using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;
using FoxesLauncher.Desktop.Services;
using FoxesLauncher.Desktop.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Desktop.Tests;

public sealed class VersionsPageViewModelTests
{
    [Fact]
    public async Task OnNavigatedToAsync_LoadsVersionsAndMapsPresentation()
    {
        using var temp = new TempDirectory();
        var gameDirectory = Path.Combine(temp.Path, "game");
        var settings = new FakeSettingsService(LauncherSettings.CreateDefault(gameDirectory));
        var launcher = new FakeGameLauncher
        {
            Versions =
            [
                TestData.Version("1.20.1"),
                TestData.Version("1.20.1-forge-47.2.0", loader: GameLoaderKind.Forge),
                TestData.Version("broken", broken: true)
            ]
        };
        var viewModel = new VersionsPageViewModel(
            launcher,
            settings,
            new NavigationService(),
            new FakeInstanceBackupService(),
            new FakeModpackExportService(),
            new FakeGameInstanceService(),
            new FakeVersionLaunchOptionsService(),
            NullLogger<VersionsPageViewModel>.Instance);

        await viewModel.OnNavigatedToAsync();

        Assert.Equal(3, viewModel.Versions.Count);
        Assert.True(viewModel.HasVersions);
        Assert.False(viewModel.ShowEmptyState);
        Assert.False(viewModel.HasError);
        Assert.False(viewModel.IsLoading);
        Assert.Equal(gameDirectory, viewModel.GameDirectory);
        Assert.Equal("共 3 个版本", viewModel.CountLabel);

        var broken = viewModel.Versions.Single(version => version.Id == "broken");
        Assert.True(broken.IsBroken);
        Assert.Equal("已损坏", broken.ChoiceTag);
        Assert.Equal("无法启动", broken.JavaLabel);
        Assert.Equal("Minecraft 版本未知", broken.MinecraftLabel);
        Assert.Contains("缺少版本 JSON", broken.BrokenReasonLabel, StringComparison.Ordinal);
        Assert.Equal("1.20.1 · 原版", viewModel.Versions.Single(version => version.Id == "1.20.1").ToString());
        Assert.Equal("1.20.1-forge-47.2.0 · Forge", viewModel.Versions.Single(version => version.Id == "1.20.1-forge-47.2.0").ToString());
        Assert.Contains("已损坏", broken.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnNavigatedToAsync_NoVersions_ShowsEmptyState()
    {
        using var temp = new TempDirectory();
        var settings = new FakeSettingsService(LauncherSettings.CreateDefault(Path.Combine(temp.Path, "game")));
        var launcher = new FakeGameLauncher();
        var viewModel = new VersionsPageViewModel(
            launcher,
            settings,
            new NavigationService(),
            new FakeInstanceBackupService(),
            new FakeModpackExportService(),
            new FakeGameInstanceService(),
            new FakeVersionLaunchOptionsService(),
            NullLogger<VersionsPageViewModel>.Instance);

        await viewModel.OnNavigatedToAsync();

        Assert.Empty(viewModel.Versions);
        Assert.False(viewModel.HasVersions);
        Assert.True(viewModel.ShowEmptyState);
        Assert.Equal("暂无版本", viewModel.CountLabel);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task OnNavigatedToAsync_InvalidGameDirectory_ShowsErrorWithoutCallingLauncher()
    {
        using var temp = new TempDirectory();
        var settings = new FakeSettingsService(LauncherSettings.CreateDefault("relative/game"));
        var launcher = new FakeGameLauncher();
        var viewModel = new VersionsPageViewModel(
            launcher,
            settings,
            new NavigationService(),
            new FakeInstanceBackupService(),
            new FakeModpackExportService(),
            new FakeGameInstanceService(),
            new FakeVersionLaunchOptionsService(),
            NullLogger<VersionsPageViewModel>.Instance);

        await viewModel.OnNavigatedToAsync();

        Assert.True(viewModel.HasError);
        Assert.Contains("尚未设置为有效的绝对路径", viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.False(viewModel.ShowEmptyState);
        Assert.Equal(0, launcher.VersionRequestCount);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenLauncherThrows_ShowsError()
    {
        using var temp = new TempDirectory();
        var settings = new FakeSettingsService(LauncherSettings.CreateDefault(Path.Combine(temp.Path, "game")));
        var launcher = new FakeGameLauncher { VersionListException = new IOException("磁盘读取失败") };
        var viewModel = new VersionsPageViewModel(
            launcher,
            settings,
            new NavigationService(),
            new FakeInstanceBackupService(),
            new FakeModpackExportService(),
            new FakeGameInstanceService(),
            new FakeVersionLaunchOptionsService(),
            NullLogger<VersionsPageViewModel>.Instance);

        await viewModel.OnNavigatedToAsync();

        Assert.True(viewModel.HasError);
        Assert.Contains("扫描游戏版本失败", viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("磁盘读取失败", viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.False(viewModel.HasVersions);
        Assert.False(viewModel.IsLoading);
    }

    [Fact]
    public void OpenInstallCommand_RequestsInstallPage()
    {
        using var temp = new TempDirectory();
        var settings = new FakeSettingsService(LauncherSettings.CreateDefault(Path.Combine(temp.Path, "game")));
        var navigation = new NavigationService();
        string? requested = null;
        navigation.NavigationRequested += (_, key) => requested = key;
        var viewModel = new VersionsPageViewModel(
            new FakeGameLauncher(),
            settings,
            navigation,
            new FakeInstanceBackupService(),
            new FakeModpackExportService(),
            new FakeGameInstanceService(),
            new FakeVersionLaunchOptionsService(),
            NullLogger<VersionsPageViewModel>.Instance);

        viewModel.OpenInstallCommand.Execute(null);

        Assert.Equal(PageKeys.Install, requested);
    }

    [Fact]
    public void OpenSettingsCommand_RequestsSettingsPage()
    {
        using var temp = new TempDirectory();
        var settings = new FakeSettingsService(LauncherSettings.CreateDefault(Path.Combine(temp.Path, "game")));
        var navigation = new NavigationService();
        string? requested = null;
        navigation.NavigationRequested += (_, key) => requested = key;
        var viewModel = new VersionsPageViewModel(
            new FakeGameLauncher(),
            settings,
            navigation,
            new FakeInstanceBackupService(),
            new FakeModpackExportService(),
            new FakeGameInstanceService(),
            new FakeVersionLaunchOptionsService(),
            NullLogger<VersionsPageViewModel>.Instance);

        viewModel.OpenSettingsCommand.Execute(null);

        Assert.Equal(PageKeys.Settings, requested);
    }
    private static InstanceBackupInfo BackupInfo(
        string filePath,
        long sizeBytes = 5_242_880,
        DateTimeOffset? createdAt = null) => new()
    {
        FilePath = filePath,
        FileName = Path.GetFileName(filePath),
        SizeBytes = sizeBytes,
        CreatedAt = createdAt ?? new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero)
    };

    private static (VersionsPageViewModel ViewModel, FakeGameLauncher Launcher, FakeInstanceBackupService Backups, FakeModpackExportService Exports) CreateContext(
        TempDirectory temp,
        FakeGameLauncher? launcher = null,
        FakeInstanceBackupService? backups = null,
        string? gameDirectory = null,
        FakeModpackExportService? exports = null,
        FakeGameInstanceService? instances = null,
        FakeVersionLaunchOptionsService? launchOptions = null)
    {
        var game = gameDirectory ?? Path.Combine(temp.Path, "game");
        var settings = new FakeSettingsService(LauncherSettings.CreateDefault(game));
        var actualLauncher = launcher ?? new FakeGameLauncher();
        var actualBackups = backups ?? new FakeInstanceBackupService();
        var actualExports = exports ?? new FakeModpackExportService();
        var actualInstances = instances ?? new FakeGameInstanceService();
        var actualLaunchOptions = launchOptions ?? new FakeVersionLaunchOptionsService();
        var viewModel = new VersionsPageViewModel(
            actualLauncher,
            settings,
            new NavigationService(),
            actualBackups,
            actualExports,
            actualInstances,
            actualLaunchOptions,
            NullLogger<VersionsPageViewModel>.Instance);
        return (viewModel, actualLauncher, actualBackups, actualExports);
    }

    [Fact]
    public async Task OnNavigatedToAsync_LoadsBackupsAndSelectsFirstLaunchableVersion()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService
        {
            Backups =
            [
                BackupInfo(Path.Combine(game, "backups", "1.21.8-fabric-0.20.1-20270102-120000.zip")),
                BackupInfo(Path.Combine(game, "backups", "older.zip"), 1_048_576, new DateTimeOffset(2027, 1, 1, 8, 30, 0, TimeSpan.Zero))
            ]
        };
        var launcher = new FakeGameLauncher
        {
            Versions =
            [
                TestData.Version("broken", broken: true),
                TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21),
                TestData.Version("1.20.1")
            ]
        };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game);

        await viewModel.OnNavigatedToAsync();

        Assert.Equal([game], backups.ListBackupsRequests);
        Assert.Equal(2, viewModel.Backups.Count);
        Assert.True(viewModel.HasBackups);
        Assert.Equal("1.21.8-fabric-0.20.1-20270102-120000.zip", viewModel.Backups[0].FileName);
        Assert.Contains("5.0 MB", viewModel.Backups[0].DetailLabel, StringComparison.Ordinal);
        Assert.Contains("1.21.8-fabric-0.20.1-20270102-120000.zip", viewModel.Backups[0].DetailLabel, StringComparison.Ordinal);
        Assert.Contains(
            new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero).ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
            viewModel.Backups[0].DetailLabel,
            StringComparison.Ordinal);
        Assert.Equal("older.zip", viewModel.Backups[1].FileName);
        Assert.Contains("1.0 MB", viewModel.Backups[1].DetailLabel, StringComparison.Ordinal);
        // 默认选中第一个可启动版本（跳过损坏版本）。
        Assert.Equal("1.21.8-fabric-0.20.1", viewModel.SelectedBackupVersion?.Id);
        Assert.True(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        Assert.Equal("备份所选版本", viewModel.BackupButtonText);
        Assert.False(viewModel.HasBackupMessage);
    }

    [Fact]
    public async Task OnNavigatedToAsync_NoBackups_LeavesBackupListEmptyAndSelectsFirstVersion()
    {
        using var temp = new TempDirectory();
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher);

        await viewModel.OnNavigatedToAsync();

        Assert.Empty(viewModel.Backups);
        Assert.False(viewModel.HasBackups);
        Assert.Equal("1.20.1", viewModel.SelectedBackupVersion?.Id);
        Assert.True(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        Assert.False(viewModel.HasBackupMessage);
    }

    [Fact]
    public async Task BackupSelectedVersionCommand_CreatesBackupAndRefreshesList()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService();
        var launcher = new FakeGameLauncher
        {
            Versions = [TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)]
        };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game);
        await viewModel.OnNavigatedToAsync();
        Assert.Empty(viewModel.Backups);
        var backupPath = Path.Combine(game, "backups", "1.21.8-fabric-0.20.1-20270102-120000.zip");
        backups.BackupHandler = _ =>
        {
            backups.Backups = [BackupInfo(backupPath)];
            return Task.FromResult(InstanceBackupResult.Success(backupPath, 6, 5_242_880, 2_097_152));
        };

        await viewModel.BackupSelectedVersionCommand.ExecuteAsync(null);

        var request = Assert.Single(backups.BackupRequests);
        Assert.Equal(game, request.GameDirectory);
        Assert.Equal("1.21.8-fabric-0.20.1", request.VersionId);
        Assert.True(viewModel.HasBackupMessage);
        Assert.False(viewModel.BackupMessageIsError);
        Assert.Equal("已备份版本 1.21.8-fabric-0.20.1 到 backups\\1.21.8-fabric-0.20.1-20270102-120000.zip（6 个文件，源大小 5.0 MB，压缩包 2.0 MB）。", viewModel.BackupMessage);
        Assert.True(viewModel.HasBackups);
        Assert.Equal("1.21.8-fabric-0.20.1-20270102-120000.zip", Assert.Single(viewModel.Backups).FileName);
        Assert.False(viewModel.IsBackingUp);
        Assert.Equal("备份所选版本", viewModel.BackupButtonText);
        Assert.True(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        Assert.Equal(2, backups.ListBackupsRequests.Count);
    }

    [Fact]
    public async Task BackupSelectedVersionCommand_WithNoLaunchableVersion_IsDisabled()
    {
        using var temp = new TempDirectory();
        var launcher = new FakeGameLauncher();
        var (viewModel, _, _, _) = CreateContext(temp, launcher);
        await viewModel.OnNavigatedToAsync();
        Assert.False(viewModel.BackupSelectedVersionCommand.CanExecute(null));

        launcher.Versions = [TestData.Version("broken", broken: true)];
        await viewModel.OnNavigatedToAsync();

        Assert.Equal("broken", viewModel.SelectedBackupVersion?.Id);
        Assert.True(viewModel.HasVersions);
        Assert.False(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        Assert.Equal("备份所选版本", viewModel.BackupButtonText);
    }

    [Fact]
    public async Task BackupSelectedVersionCommand_WhenServiceFails_ShowsErrorAndAllowsRetry()
    {
        using var temp = new TempDirectory();
        var backups = new FakeInstanceBackupService
        {
            BackupHandler = _ => Task.FromResult(InstanceBackupResult.Failure("备份实例失败：磁盘已满。"))
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups);
        await viewModel.OnNavigatedToAsync();

        await viewModel.BackupSelectedVersionCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasBackupMessage);
        Assert.True(viewModel.BackupMessageIsError);
        Assert.Equal("备份实例失败：磁盘已满。", viewModel.BackupMessage);
        Assert.False(viewModel.IsBackingUp);
        Assert.True(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        Assert.Empty(viewModel.Backups);
    }

    [Fact]
    public async Task BackupSelectedVersionCommand_WhenServiceThrows_ShowsError()
    {
        using var temp = new TempDirectory();
        var backups = new FakeInstanceBackupService
        {
            BackupHandler = _ => throw new IOException("磁盘不可用")
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups);
        await viewModel.OnNavigatedToAsync();

        await viewModel.BackupSelectedVersionCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasBackupMessage);
        Assert.True(viewModel.BackupMessageIsError);
        Assert.Contains("备份实例失败", viewModel.BackupMessage, StringComparison.Ordinal);
        Assert.Contains("磁盘不可用", viewModel.BackupMessage, StringComparison.Ordinal);
        Assert.False(viewModel.IsBackingUp);
        Assert.True(viewModel.BackupSelectedVersionCommand.CanExecute(null));
    }

    [Fact]
    public async Task BackupSelectedVersionCommand_WhileBackingUp_DisablesItselfAndIgnoresRestore()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService
        {
            Backups = [BackupInfo(Path.Combine(game, "backups", "existing.zip"))]
        };
        var launcher = new FakeGameLauncher
        {
            Versions = [TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)]
        };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game);
        await viewModel.OnNavigatedToAsync();
        var entry = Assert.Single(viewModel.Backups);
        var gate = new TaskCompletionSource<InstanceBackupResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        backups.BackupHandler = _ => gate.Task;

        var backupTask = viewModel.BackupSelectedVersionCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsBackingUp, "进入备份状态");

        Assert.Equal("正在备份…", viewModel.BackupButtonText);
        Assert.False(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        await entry.RestoreCommand.ExecuteAsync(null);
        Assert.Empty(backups.RestoreRequests);

        gate.SetResult(InstanceBackupResult.Success(Path.Combine(game, "backups", "new.zip"), 1, 10, 5));
        await backupTask;

        Assert.False(viewModel.IsBackingUp);
        Assert.True(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        Assert.Equal("备份所选版本", viewModel.BackupButtonText);
    }

    [Fact]
    public async Task RestoreBackupCommand_WithEmptyTarget_PassesNullAndReloadsVersions()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backupPath = Path.Combine(game, "backups", "1.21.8-fabric-0.20.1-20270102-120000.zip");
        var backups = new FakeInstanceBackupService { Backups = [BackupInfo(backupPath)] };
        var launcher = new FakeGameLauncher
        {
            Versions = [TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)]
        };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game);
        await viewModel.OnNavigatedToAsync();
        var entry = Assert.Single(viewModel.Backups);
        viewModel.RestoreTargetName = "   ";
        backups.RestoreHandler = _ =>
        {
            launcher.Versions =
            [
                TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21),
                TestData.Version("1.21.8-fabric-0.20.1-restored", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
            ];
            return Task.FromResult(InstanceRestoreResult.Success("1.21.8-fabric-0.20.1-restored", 6, 4_194_304));
        };

        await entry.RestoreCommand.ExecuteAsync(null);

        var request = Assert.Single(backups.RestoreRequests);
        Assert.Equal(game, request.GameDirectory);
        Assert.Equal(backupPath, request.BackupFilePath);
        Assert.Null(request.TargetVersionId);
        Assert.Equal(2, viewModel.Versions.Count);
        Assert.Equal("1.21.8-fabric-0.20.1-restored", viewModel.SelectedBackupVersion?.Id);
        Assert.True(viewModel.HasBackupMessage);
        Assert.False(viewModel.BackupMessageIsError);
        Assert.Equal("已从备份 1.21.8-fabric-0.20.1-20270102-120000.zip 恢复为版本 1.21.8-fabric-0.20.1-restored（6 个文件，4.0 MB），已刷新版本列表。", viewModel.BackupMessage);
        Assert.False(entry.IsRestoring);
        Assert.False(viewModel.IsRestoring);
        Assert.True(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        Assert.Single(viewModel.Backups);
    }

    [Fact]
    public async Task RestoreBackupCommand_WithExplicitTarget_PassesTrimmedName()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService
        {
            Backups = [BackupInfo(Path.Combine(game, "backups", "pack.zip"))]
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game);
        await viewModel.OnNavigatedToAsync();
        var entry = Assert.Single(viewModel.Backups);
        viewModel.RestoreTargetName = "  my-fabric  ";
        backups.RestoreHandler = _ =>
        {
            launcher.Versions = [TestData.Version("my-fabric", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)];
            return Task.FromResult(InstanceRestoreResult.Success("my-fabric", 6, 1024));
        };

        await entry.RestoreCommand.ExecuteAsync(null);

        Assert.Equal("my-fabric", Assert.Single(backups.RestoreRequests).TargetVersionId);
        Assert.Equal("my-fabric", viewModel.SelectedBackupVersion?.Id);
        Assert.Equal("my-fabric", Assert.Single(viewModel.Versions).Id);
        Assert.Contains("（6 个文件，1 KB）", viewModel.BackupMessage, StringComparison.Ordinal);
        Assert.False(viewModel.BackupMessageIsError);
    }

    [Fact]
    public async Task RestoreBackupCommand_WhileRestoring_DisablesBackupAndRestoreButtons()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService
        {
            Backups = [BackupInfo(Path.Combine(game, "backups", "pack.zip"))]
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game);
        await viewModel.OnNavigatedToAsync();
        var entry = Assert.Single(viewModel.Backups);
        var gate = new TaskCompletionSource<InstanceRestoreResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        backups.RestoreHandler = _ => gate.Task;

        var restoreTask = entry.RestoreCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsRestoring, "进入恢复状态");

        Assert.True(entry.IsRestoring);
        Assert.Equal("正在恢复…", entry.RestoreButtonText);
        Assert.False(entry.RestoreCommand.CanExecute(null));
        Assert.False(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        await viewModel.BackupSelectedVersionCommand.ExecuteAsync(null);
        Assert.Empty(backups.BackupRequests);

        gate.SetResult(InstanceRestoreResult.Success("1.20.1-restored", 1, 1));
        await restoreTask;

        Assert.False(viewModel.IsRestoring);
        Assert.False(entry.IsRestoring);
        Assert.Equal("恢复", entry.RestoreButtonText);
        Assert.True(entry.RestoreCommand.CanExecute(null));
        Assert.True(viewModel.BackupSelectedVersionCommand.CanExecute(null));
    }

    [Fact]
    public async Task RestoreBackupCommand_WhenServiceFails_ShowsErrorAndAllowsRetry()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService
        {
            Backups = [BackupInfo(Path.Combine(game, "backups", "pack.zip"))]
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game);
        await viewModel.OnNavigatedToAsync();
        var entry = Assert.Single(viewModel.Backups);
        backups.RestoreHandler = _ => Task.FromResult(
            InstanceRestoreResult.Failure("恢复目标版本“pack-restored”已存在，请填写新的版本名或先删除该版本。"));

        await entry.RestoreCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasBackupMessage);
        Assert.True(viewModel.BackupMessageIsError);
        Assert.Contains("已存在", viewModel.BackupMessage, StringComparison.Ordinal);
        Assert.Single(viewModel.Backups);
        Assert.Equal("1.20.1", viewModel.SelectedBackupVersion?.Id);
        Assert.False(entry.IsRestoring);
        Assert.False(viewModel.IsRestoring);
        Assert.True(entry.RestoreCommand.CanExecute(null));
        Assert.True(viewModel.BackupSelectedVersionCommand.CanExecute(null));

        backups.RestoreHandler = _ => Task.FromResult(InstanceRestoreResult.Success("1.20.1-restored", 2, 2048));
        launcher.Versions = [TestData.Version("1.20.1"), TestData.Version("1.20.1-restored")];
        await entry.RestoreCommand.ExecuteAsync(null);

        Assert.Equal(2, backups.RestoreRequests.Count);
        Assert.False(viewModel.BackupMessageIsError);
        Assert.Equal("1.20.1-restored", viewModel.SelectedBackupVersion?.Id);
    }

    [Fact]
    public async Task RestoreBackupCommand_WhenServiceThrows_ShowsError()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService
        {
            Backups = [BackupInfo(Path.Combine(game, "backups", "pack.zip"))]
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game);
        await viewModel.OnNavigatedToAsync();
        var entry = Assert.Single(viewModel.Backups);
        backups.RestoreHandler = _ => throw new IOException("磁盘错误");

        await entry.RestoreCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasBackupMessage);
        Assert.True(viewModel.BackupMessageIsError);
        Assert.Contains("恢复备份失败", viewModel.BackupMessage, StringComparison.Ordinal);
        Assert.Contains("磁盘错误", viewModel.BackupMessage, StringComparison.Ordinal);
        Assert.False(entry.IsRestoring);
        Assert.False(viewModel.IsRestoring);
        Assert.True(entry.RestoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenBackupListThrows_StillShowsVersionsAndBackupError()
    {
        using var temp = new TempDirectory();
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var backups = new FakeInstanceBackupService
        {
            ListBackupsHandler = _ => throw new IOException("备份目录不可读")
        };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups);

        await viewModel.OnNavigatedToAsync();

        Assert.True(viewModel.HasVersions);
        Assert.Single(viewModel.Versions);
        Assert.False(viewModel.HasError);
        Assert.Empty(viewModel.Backups);
        Assert.False(viewModel.HasBackups);
        Assert.True(viewModel.HasBackupMessage);
        Assert.True(viewModel.BackupMessageIsError);
        Assert.Contains("读取备份列表失败", viewModel.BackupMessage, StringComparison.Ordinal);
        Assert.Contains("备份目录不可读", viewModel.BackupMessage, StringComparison.Ordinal);
    }

    // ── 导出 Modrinth 整合包（.mrpack） ──

    private static ModpackExportResult ExportSuccess(string outputPath) => ModpackExportResult.Success(
        outputPath: outputPath,
        modrinthFileCount: 2,
        bundledModCount: 1,
        configFileCount: 2,
        archiveBytes: 4_194_304,
        name: "Foxes Export",
        version: "1.0.0",
        minecraftVersion: "1.21.8",
        loader: GameLoaderKind.Fabric,
        loaderVersion: "0.20.1");

    [Fact]
    public async Task ExportModpackCommand_ExportsSelectedInstanceAndShowsSuccessMessage()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var exports = new FakeModpackExportService();
        var launcher = new FakeGameLauncher
        {
            Versions =
            [
                TestData.Version("broken", broken: true),
                TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
            ]
        };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, exports: exports);
        await viewModel.OnNavigatedToAsync();
        var outputPath = Path.Combine(temp.Path, "packs", "Foxes Export.mrpack");
        viewModel.ExportPackName = "  Foxes Export  ";
        viewModel.ExportPackVersion = " 1.0.0 ";
        viewModel.ExportPackPath = "  " + outputPath + "  ";
        exports.ExportHandler = request => Task.FromResult(ExportSuccess(request.OutputPath));

        await viewModel.ExportModpackCommand.ExecuteAsync(null);

        var request = Assert.Single(exports.ExportRequests);
        Assert.Equal(game, request.GameDirectory);
        Assert.Equal("1.21.8-fabric-0.20.1", request.VersionId);
        Assert.Equal("Foxes Export", request.Name);
        Assert.Equal("1.0.0", request.Version);
        Assert.Equal(outputPath, request.OutputPath);
        Assert.True(viewModel.HasExportMessage);
        Assert.False(viewModel.ExportMessageIsError);
        Assert.Equal($"已导出整合包「Foxes Export 1.0.0」到 {outputPath}：2 个 Modrinth 文件，1 个随包 mod，3 个覆盖文件（压缩包 4.0 MB）。", viewModel.ExportMessage);
        Assert.False(viewModel.IsExportingModpack);
        Assert.Equal("导出整合包", viewModel.ExportModpackButtonText);
        Assert.True(viewModel.ExportModpackCommand.CanExecute(null));
    }

    [Fact]
    public async Task ExportModpackCommand_WithBlankNameOrInvalidPath_ShowsErrorWithoutCallingService()
    {
        using var temp = new TempDirectory();
        var exports = new FakeModpackExportService();
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, exports: exports, gameDirectory: Path.Combine(temp.Path, "game"));
        await viewModel.OnNavigatedToAsync();
        viewModel.ExportPackPath = Path.Combine(temp.Path, "packs", "Pack.mrpack");

        await viewModel.ExportModpackCommand.ExecuteAsync(null);

        Assert.True(viewModel.ExportMessageIsError);
        Assert.Equal("请填写整合包名称。", viewModel.ExportMessage);

        viewModel.ExportPackName = "Foxes Pack";
        viewModel.ExportPackPath = "relative\\Pack.mrpack";
        await viewModel.ExportModpackCommand.ExecuteAsync(null);
        Assert.True(viewModel.ExportMessageIsError);
        Assert.Equal("输出路径必须是绝对路径的 .mrpack 文件。", viewModel.ExportMessage);

        viewModel.ExportPackPath = Path.Combine(temp.Path, "packs", "Pack.zip");
        await viewModel.ExportModpackCommand.ExecuteAsync(null);
        Assert.True(viewModel.ExportMessageIsError);
        Assert.Equal("输出路径必须是绝对路径的 .mrpack 文件。", viewModel.ExportMessage);
        Assert.Empty(exports.ExportRequests);
        Assert.False(viewModel.IsExportingModpack);
    }

    [Fact]
    public async Task ExportModpackCommand_WithBlankVersion_PassesEmptyVersionAndUsesReturnedDefault()
    {
        using var temp = new TempDirectory();
        var exports = new FakeModpackExportService();
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, exports: exports, gameDirectory: Path.Combine(temp.Path, "game"));
        await viewModel.OnNavigatedToAsync();
        var outputPath = Path.Combine(temp.Path, "packs", "Pack.mrpack");
        viewModel.ExportPackName = "Pack";
        viewModel.ExportPackVersion = "   ";
        viewModel.ExportPackPath = outputPath;
        exports.ExportHandler = request => Task.FromResult(ExportSuccess(request.OutputPath));

        await viewModel.ExportModpackCommand.ExecuteAsync(null);

        Assert.Equal(string.Empty, Assert.Single(exports.ExportRequests).Version);
        Assert.Contains("「Foxes Export 1.0.0」", viewModel.ExportMessage, StringComparison.Ordinal);
        Assert.False(viewModel.ExportMessageIsError);
    }

    [Fact]
    public async Task ExportModpackCommand_WhenServiceFails_ShowsErrorAndAllowsRetry()
    {
        using var temp = new TempDirectory();
        var exports = new FakeModpackExportService
        {
            ExportHandler = _ => Task.FromResult(ModpackExportResult.Failure("输出文件已存在，请更换文件名或先删除旧文件。"))
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, exports: exports, gameDirectory: Path.Combine(temp.Path, "game"));
        await viewModel.OnNavigatedToAsync();
        var outputPath = Path.Combine(temp.Path, "packs", "Pack.mrpack");
        viewModel.ExportPackName = "Pack";
        viewModel.ExportPackPath = outputPath;

        await viewModel.ExportModpackCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasExportMessage);
        Assert.True(viewModel.ExportMessageIsError);
        Assert.Equal("输出文件已存在，请更换文件名或先删除旧文件。", viewModel.ExportMessage);
        Assert.False(viewModel.IsExportingModpack);
        Assert.True(viewModel.ExportModpackCommand.CanExecute(null));

        exports.ExportHandler = request => Task.FromResult(ExportSuccess(request.OutputPath));
        await viewModel.ExportModpackCommand.ExecuteAsync(null);

        Assert.Equal(2, exports.ExportRequests.Count);
        Assert.False(viewModel.ExportMessageIsError);
        Assert.Contains("已导出整合包「Foxes Export 1.0.0」", viewModel.ExportMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportModpackCommand_WhenServiceThrows_ShowsError()
    {
        using var temp = new TempDirectory();
        var exports = new FakeModpackExportService
        {
            ExportHandler = _ => throw new IOException("磁盘不可写")
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, exports: exports, gameDirectory: Path.Combine(temp.Path, "game"));
        await viewModel.OnNavigatedToAsync();
        viewModel.ExportPackName = "Pack";
        viewModel.ExportPackPath = Path.Combine(temp.Path, "packs", "Pack.mrpack");

        await viewModel.ExportModpackCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasExportMessage);
        Assert.True(viewModel.ExportMessageIsError);
        Assert.Contains("导出整合包失败", viewModel.ExportMessage, StringComparison.Ordinal);
        Assert.Contains("磁盘不可写", viewModel.ExportMessage, StringComparison.Ordinal);
        Assert.False(viewModel.IsExportingModpack);
        Assert.True(viewModel.ExportModpackCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_SelectsFirstLaunchableExportVersionAndDisablesExportWhenNone()
    {
        using var temp = new TempDirectory();
        var launcher = new FakeGameLauncher();
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: Path.Combine(temp.Path, "game"));
        await viewModel.OnNavigatedToAsync();
        Assert.Null(viewModel.SelectedExportVersion);
        Assert.False(viewModel.ExportModpackCommand.CanExecute(null));

        launcher.Versions = [TestData.Version("broken", broken: true)];
        await viewModel.OnNavigatedToAsync();
        Assert.Equal("broken", viewModel.SelectedExportVersion?.Id);
        Assert.False(viewModel.ExportModpackCommand.CanExecute(null));

        launcher.Versions =
        [
            TestData.Version("broken", broken: true),
            TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
        ];
        await viewModel.OnNavigatedToAsync();
        Assert.Equal("1.21.8-fabric-0.20.1", viewModel.SelectedExportVersion?.Id);
        Assert.True(viewModel.ExportModpackCommand.CanExecute(null));
    }

    [Fact]
    public async Task ExportModpackCommand_WhileExporting_DisablesBackupAndRestoreAndIgnoresRestore()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService
        {
            Backups = [BackupInfo(Path.Combine(game, "backups", "existing.zip"))]
        };
        var exports = new FakeModpackExportService();
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game, exports);
        await viewModel.OnNavigatedToAsync();
        var entry = Assert.Single(viewModel.Backups);
        viewModel.ExportPackName = "Pack";
        viewModel.ExportPackPath = Path.Combine(temp.Path, "packs", "Pack.mrpack");
        var gate = new TaskCompletionSource<ModpackExportResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        exports.ExportHandler = _ => gate.Task;

        var exportTask = viewModel.ExportModpackCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsExportingModpack, "进入导出状态");

        Assert.Equal("正在导出…", viewModel.ExportModpackButtonText);
        Assert.False(viewModel.ExportModpackCommand.CanExecute(null));
        Assert.False(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        await entry.RestoreCommand.ExecuteAsync(null);
        Assert.Empty(backups.RestoreRequests);

        gate.SetResult(ExportSuccess(Path.Combine(temp.Path, "packs", "Pack.mrpack")));
        await exportTask;

        Assert.False(viewModel.IsExportingModpack);
        Assert.Equal("导出整合包", viewModel.ExportModpackButtonText);
        Assert.True(viewModel.ExportModpackCommand.CanExecute(null));
        Assert.True(viewModel.BackupSelectedVersionCommand.CanExecute(null));
    }

    [Fact]
    public async Task ExportModpackCommand_WhileBackingUpOrRestoring_IsDisabledAndIgnored()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService
        {
            Backups = [BackupInfo(Path.Combine(game, "backups", "existing.zip"))]
        };
        var exports = new FakeModpackExportService();
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game, exports);
        await viewModel.OnNavigatedToAsync();
        var entry = Assert.Single(viewModel.Backups);
        viewModel.ExportPackName = "Pack";
        viewModel.ExportPackPath = Path.Combine(temp.Path, "packs", "Pack.mrpack");
        var backupGate = new TaskCompletionSource<InstanceBackupResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        backups.BackupHandler = _ => backupGate.Task;

        var backupTask = viewModel.BackupSelectedVersionCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsBackingUp, "进入备份状态");

        Assert.False(viewModel.ExportModpackCommand.CanExecute(null));
        await viewModel.ExportModpackCommand.ExecuteAsync(null);
        Assert.Empty(exports.ExportRequests);

        backupGate.SetResult(InstanceBackupResult.Success(Path.Combine(game, "backups", "new.zip"), 1, 10, 5));
        await backupTask;
        Assert.True(viewModel.ExportModpackCommand.CanExecute(null));

        var restoreGate = new TaskCompletionSource<InstanceRestoreResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        backups.RestoreHandler = _ => restoreGate.Task;
        var restoreTask = entry.RestoreCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsRestoring, "进入恢复状态");

        Assert.False(viewModel.ExportModpackCommand.CanExecute(null));
        await viewModel.ExportModpackCommand.ExecuteAsync(null);
        Assert.Empty(exports.ExportRequests);

        restoreGate.SetResult(InstanceRestoreResult.Success("1.20.1-restored", 1, 1));
        await restoreTask;
        Assert.True(viewModel.ExportModpackCommand.CanExecute(null));
    }

    [Fact]
    public async Task RefreshCommand_ClearsExportMessageAndResetsSelection()
    {
        using var temp = new TempDirectory();
        var exports = new FakeModpackExportService();
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, exports: exports, gameDirectory: Path.Combine(temp.Path, "game"));
        await viewModel.OnNavigatedToAsync();
        viewModel.ExportPackName = "Pack";
        var outputPath = Path.Combine(temp.Path, "packs", "Pack.mrpack");
        viewModel.ExportPackPath = outputPath;
        exports.ExportHandler = request => Task.FromResult(ExportSuccess(request.OutputPath));
        await viewModel.ExportModpackCommand.ExecuteAsync(null);
        Assert.True(viewModel.HasExportMessage);

        launcher.Versions = [TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)];
        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.False(viewModel.HasExportMessage);
        Assert.Equal(string.Empty, viewModel.ExportMessage);
        Assert.Equal("1.21.8-fabric-0.20.1", viewModel.SelectedExportVersion?.Id);
        Assert.True(viewModel.ExportModpackCommand.CanExecute(null));
    }

    // ── 重命名版本 ──

    [Fact]
    public async Task RenameVersionCommand_RenamesVersionMigratesLaunchOptionsAndRefreshes()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var oldId = "1.21.8-fabric-0.20.1";
        var newId = "1.21.8-fabric-custom";
        var instances = new FakeGameInstanceService();
        var launchOptions = new FakeVersionLaunchOptionsService();
        launchOptions.Overrides[oldId] = new VersionLaunchOptions
        {
            MinMemoryMb = 1536,
            MaxMemoryMb = 2560,
            WindowWidth = 1024,
            WindowHeight = 576,
            GcMode = GameGcMode.Parallel,
            AdditionalJvmArguments = "-Dfoxes.test=1"
        };
        var launcher = new FakeGameLauncher
        {
            Versions =
            [
                TestData.Version("broken", broken: true),
                TestData.Version(oldId, minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
            ]
        };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances, launchOptions: launchOptions);
        await viewModel.OnNavigatedToAsync();
        Assert.Equal(oldId, viewModel.SelectedRenameVersion?.Id);
        Assert.True(viewModel.RenameVersionCommand.CanExecute(null));
        viewModel.RenameVersionName = "  1.21.8-fabric-custom  ";
        instances.RenameHandler = (g, oldVersion, newVersion) =>
        {
            launcher.Versions =
            [
                TestData.Version("broken", broken: true),
                TestData.Version(newVersion, minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
            ];
            return Task.FromResult(InstanceRenameResult.Success(oldVersion, newVersion, Path.Combine(g, "versions", newVersion)));
        };

        await viewModel.RenameVersionCommand.ExecuteAsync(null);

        var request = Assert.Single(instances.RenameRequests);
        Assert.Equal(game, request.GameDirectory);
        Assert.Equal(oldId, request.VersionId);
        Assert.Equal(newId, request.NewVersionId);
        Assert.True(viewModel.HasRenameMessage);
        Assert.False(viewModel.RenameMessageIsError);
        Assert.Equal(
            $"已把版本 {oldId} 重命名为 {newId}（versions/{newId}），已刷新版本列表。该版本的专属启动设置已一并迁移。",
            viewModel.RenameMessage);
        Assert.Equal(2, viewModel.Versions.Count);
        Assert.Equal(newId, viewModel.SelectedRenameVersion?.Id);
        Assert.Equal(string.Empty, viewModel.RenameVersionName);
        Assert.False(viewModel.IsRenamingVersion);
        Assert.Equal("重命名版本", viewModel.RenameVersionButtonText);
        Assert.True(viewModel.RenameVersionCommand.CanExecute(null));
        Assert.True(launchOptions.Overrides.ContainsKey(newId));
        Assert.False(launchOptions.Overrides.ContainsKey(oldId));
        Assert.Equal(1536, launchOptions.Overrides[newId].MinMemoryMb);
        Assert.Equal(2560, launchOptions.Overrides[newId].MaxMemoryMb);
        Assert.Equal(GameGcMode.Parallel, launchOptions.Overrides[newId].GcMode);
        Assert.Equal(1, launchOptions.SaveCount);
        Assert.Equal(1, launchOptions.DeleteCount);
        Assert.Contains(oldId, launchOptions.DeletedVersionIds);
    }

    [Fact]
    public async Task RenameVersionCommand_WithoutOverride_DoesNotTouchLaunchOptions()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var instances = new FakeGameInstanceService();
        var launchOptions = new FakeVersionLaunchOptionsService();
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances, launchOptions: launchOptions);
        await viewModel.OnNavigatedToAsync();
        viewModel.RenameVersionName = "1.20.1-custom";
        instances.RenameHandler = (g, oldVersion, newVersion) =>
        {
            launcher.Versions = [TestData.Version(newVersion)];
            return Task.FromResult(InstanceRenameResult.Success(oldVersion, newVersion, Path.Combine(g, "versions", newVersion)));
        };

        await viewModel.RenameVersionCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasRenameMessage);
        Assert.False(viewModel.RenameMessageIsError);
        Assert.Equal("已把版本 1.20.1 重命名为 1.20.1-custom（versions/1.20.1-custom），已刷新版本列表。", viewModel.RenameMessage);
        Assert.Equal(0, launchOptions.SaveCount);
        Assert.Equal(0, launchOptions.DeleteCount);
        Assert.Empty(launchOptions.Overrides);
    }

    [Fact]
    public async Task RenameVersionCommand_WithBlankNameOrInvalidGameDirectory_ShowsErrorWithoutCallingService()
    {
        using var temp = new TempDirectory();
        var instances = new FakeGameInstanceService();
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: Path.Combine(temp.Path, "game"), instances: instances);
        await viewModel.OnNavigatedToAsync();

        viewModel.RenameVersionName = "   ";
        await viewModel.RenameVersionCommand.ExecuteAsync(null);
        Assert.True(viewModel.HasRenameMessage);
        Assert.True(viewModel.RenameMessageIsError);
        Assert.Equal("请填写新的版本名。", viewModel.RenameMessage);

        viewModel.RenameVersionName = "custom";
        viewModel.GameDirectory = "relative/game";
        await viewModel.RenameVersionCommand.ExecuteAsync(null);
        Assert.True(viewModel.RenameMessageIsError);
        Assert.Equal("游戏目录尚未设置为有效的绝对路径，无法重命名版本。", viewModel.RenameMessage);
        Assert.Empty(instances.RenameRequests);
        Assert.False(viewModel.IsRenamingVersion);
    }

    [Fact]
    public async Task RenameVersionCommand_WhenServiceFails_ShowsErrorAndAllowsRetry()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var instances = new FakeGameInstanceService
        {
            RenameHandler = (_, _, _) => Task.FromResult(
                InstanceRenameResult.Failure("目标版本“taken”已存在，请更换版本名或先移除该版本。"))
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances);
        await viewModel.OnNavigatedToAsync();
        viewModel.RenameVersionName = "taken";

        await viewModel.RenameVersionCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasRenameMessage);
        Assert.True(viewModel.RenameMessageIsError);
        Assert.Equal("目标版本“taken”已存在，请更换版本名或先移除该版本。", viewModel.RenameMessage);
        Assert.Equal("1.20.1", viewModel.SelectedRenameVersion?.Id);
        Assert.Equal("taken", viewModel.RenameVersionName);
        Assert.False(viewModel.IsRenamingVersion);
        Assert.True(viewModel.RenameVersionCommand.CanExecute(null));

        instances.RenameHandler = (g, oldVersion, newVersion) =>
        {
            launcher.Versions = [TestData.Version(newVersion)];
            return Task.FromResult(InstanceRenameResult.Success(oldVersion, newVersion, Path.Combine(g, "versions", newVersion)));
        };
        await viewModel.RenameVersionCommand.ExecuteAsync(null);

        Assert.Equal(2, instances.RenameRequests.Count);
        Assert.False(viewModel.RenameMessageIsError);
        Assert.Equal("taken", viewModel.SelectedRenameVersion?.Id);
    }

    [Fact]
    public async Task RenameVersionCommand_WhenServiceThrows_ShowsError()
    {
        using var temp = new TempDirectory();
        var instances = new FakeGameInstanceService
        {
            RenameHandler = (_, _, _) => throw new IOException("文件被占用")
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, instances: instances, gameDirectory: Path.Combine(temp.Path, "game"));
        await viewModel.OnNavigatedToAsync();
        viewModel.RenameVersionName = "custom";

        await viewModel.RenameVersionCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasRenameMessage);
        Assert.True(viewModel.RenameMessageIsError);
        Assert.Contains("重命名版本失败", viewModel.RenameMessage, StringComparison.Ordinal);
        Assert.Contains("文件被占用", viewModel.RenameMessage, StringComparison.Ordinal);
        Assert.False(viewModel.IsRenamingVersion);
        Assert.True(viewModel.RenameVersionCommand.CanExecute(null));
    }

    [Fact]
    public async Task RenameVersionCommand_WhenLaunchOptionsMigrationFails_StillSucceedsWithWarning()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var oldId = "1.20.1";
        var newId = "1.20.1-custom";
        var instances = new FakeGameInstanceService();
        var launchOptions = new FakeVersionLaunchOptionsService { SaveException = new IOException("配置目录不可写") };
        launchOptions.Overrides[oldId] = new VersionLaunchOptions { MinMemoryMb = 1536, MaxMemoryMb = 2048 };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version(oldId)] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances, launchOptions: launchOptions);
        await viewModel.OnNavigatedToAsync();
        viewModel.RenameVersionName = newId;
        instances.RenameHandler = (g, oldVersion, newVersion) =>
        {
            launcher.Versions = [TestData.Version(newVersion)];
            return Task.FromResult(InstanceRenameResult.Success(oldVersion, newVersion, Path.Combine(g, "versions", newVersion)));
        };

        await viewModel.RenameVersionCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasRenameMessage);
        Assert.False(viewModel.RenameMessageIsError);
        Assert.Equal(
            $"已把版本 {oldId} 重命名为 {newId}（versions/{newId}），已刷新版本列表。该版本的专属启动设置未迁移，请在首页「启动设置」重新保存。",
            viewModel.RenameMessage);
        Assert.Equal(newId, viewModel.SelectedRenameVersion?.Id);
        Assert.True(launchOptions.Overrides.ContainsKey(oldId));
        Assert.Equal(0, launchOptions.DeleteCount);
    }

    [Fact]
    public async Task OnNavigatedToAsync_SelectsFirstLaunchableRenameVersionAndDisablesRenameWhenNone()
    {
        using var temp = new TempDirectory();
        var launcher = new FakeGameLauncher();
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: Path.Combine(temp.Path, "game"));
        await viewModel.OnNavigatedToAsync();
        Assert.Null(viewModel.SelectedRenameVersion);
        Assert.False(viewModel.RenameVersionCommand.CanExecute(null));

        launcher.Versions = [TestData.Version("broken", broken: true)];
        await viewModel.OnNavigatedToAsync();
        Assert.Equal("broken", viewModel.SelectedRenameVersion?.Id);
        Assert.False(viewModel.RenameVersionCommand.CanExecute(null));

        launcher.Versions =
        [
            TestData.Version("broken", broken: true),
            TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
        ];
        await viewModel.OnNavigatedToAsync();
        Assert.Equal("1.21.8-fabric-0.20.1", viewModel.SelectedRenameVersion?.Id);
        Assert.True(viewModel.RenameVersionCommand.CanExecute(null));
    }

    [Fact]
    public async Task RenameVersionCommand_WhileRenaming_DisablesBackupAndExportAndIgnoresRestore()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService
        {
            Backups = [BackupInfo(Path.Combine(game, "backups", "existing.zip"))]
        };
        var exports = new FakeModpackExportService();
        var instances = new FakeGameInstanceService();
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game, exports, instances);
        await viewModel.OnNavigatedToAsync();
        var entry = Assert.Single(viewModel.Backups);
        viewModel.RenameVersionName = "custom";
        viewModel.ExportPackName = "Pack";
        viewModel.ExportPackPath = Path.Combine(temp.Path, "packs", "Pack.mrpack");
        var gate = new TaskCompletionSource<InstanceRenameResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        instances.RenameHandler = (_, _, _) => gate.Task;

        var renameTask = viewModel.RenameVersionCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsRenamingVersion, "进入重命名状态");

        Assert.Equal("正在重命名…", viewModel.RenameVersionButtonText);
        Assert.False(viewModel.RenameVersionCommand.CanExecute(null));
        Assert.False(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        Assert.False(viewModel.ExportModpackCommand.CanExecute(null));
        await entry.RestoreCommand.ExecuteAsync(null);
        Assert.Empty(backups.RestoreRequests);
        await viewModel.BackupSelectedVersionCommand.ExecuteAsync(null);
        Assert.Empty(backups.BackupRequests);
        await viewModel.ExportModpackCommand.ExecuteAsync(null);
        Assert.Empty(exports.ExportRequests);

        gate.SetResult(InstanceRenameResult.Success("1.20.1", "custom", Path.Combine(game, "versions", "custom")));
        await renameTask;

        Assert.False(viewModel.IsRenamingVersion);
        Assert.Equal("重命名版本", viewModel.RenameVersionButtonText);
        Assert.True(viewModel.RenameVersionCommand.CanExecute(null));
        Assert.True(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        Assert.True(viewModel.ExportModpackCommand.CanExecute(null));
    }

    [Fact]
    public async Task RenameVersionCommand_WhileBackingUpRestoringOrExporting_IsDisabledAndIgnored()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService
        {
            Backups = [BackupInfo(Path.Combine(game, "backups", "existing.zip"))]
        };
        var exports = new FakeModpackExportService();
        var instances = new FakeGameInstanceService();
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game, exports, instances);
        await viewModel.OnNavigatedToAsync();
        viewModel.RenameVersionName = "custom";

        var backupGate = new TaskCompletionSource<InstanceBackupResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        backups.BackupHandler = _ => backupGate.Task;
        var backupTask = viewModel.BackupSelectedVersionCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsBackingUp, "进入备份状态");

        Assert.False(viewModel.RenameVersionCommand.CanExecute(null));
        await viewModel.RenameVersionCommand.ExecuteAsync(null);
        Assert.Empty(instances.RenameRequests);
        backupGate.SetResult(InstanceBackupResult.Success(Path.Combine(game, "backups", "new.zip"), 1, 10, 5));
        await backupTask;
        Assert.True(viewModel.RenameVersionCommand.CanExecute(null));

        viewModel.ExportPackName = "Pack";
        viewModel.ExportPackPath = Path.Combine(temp.Path, "packs", "Pack.mrpack");
        var exportGate = new TaskCompletionSource<ModpackExportResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        exports.ExportHandler = _ => exportGate.Task;
        var exportTask = viewModel.ExportModpackCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsExportingModpack, "进入导出状态");

        Assert.False(viewModel.RenameVersionCommand.CanExecute(null));
        await viewModel.RenameVersionCommand.ExecuteAsync(null);
        Assert.Empty(instances.RenameRequests);
        exportGate.SetResult(ModpackExportResult.Success(
            Path.Combine(temp.Path, "packs", "Pack.mrpack"), 0, 0, 0, 128, "Pack", "1.0.0", "1.21.8", GameLoaderKind.Fabric, "0.20.1"));
        await exportTask;
        Assert.True(viewModel.RenameVersionCommand.CanExecute(null));

        var entry = Assert.Single(viewModel.Backups);
        var restoreGate = new TaskCompletionSource<InstanceRestoreResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        backups.RestoreHandler = _ => restoreGate.Task;
        var restoreTask = entry.RestoreCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsRestoring, "进入恢复状态");

        Assert.False(viewModel.RenameVersionCommand.CanExecute(null));
        await viewModel.RenameVersionCommand.ExecuteAsync(null);
        Assert.Empty(instances.RenameRequests);
        restoreGate.SetResult(InstanceRestoreResult.Success("1.20.1-restored", 1, 1));
        await restoreTask;
        Assert.True(viewModel.RenameVersionCommand.CanExecute(null));
    }

    [Fact]
    public async Task RefreshCommand_ClearsRenameMessageAndResetsSelection()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var instances = new FakeGameInstanceService();
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances);
        await viewModel.OnNavigatedToAsync();
        viewModel.RenameVersionName = "1.20.1-custom";
        instances.RenameHandler = (g, oldVersion, newVersion) =>
        {
            launcher.Versions = [TestData.Version("1.21.8"), TestData.Version(newVersion)];
            return Task.FromResult(InstanceRenameResult.Success(oldVersion, newVersion, Path.Combine(g, "versions", newVersion)));
        };
        await viewModel.RenameVersionCommand.ExecuteAsync(null);
        Assert.True(viewModel.HasRenameMessage);
        Assert.Equal("1.20.1-custom", viewModel.SelectedRenameVersion?.Id);

        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.False(viewModel.HasRenameMessage);
        Assert.Equal(string.Empty, viewModel.RenameMessage);
        Assert.Equal("1.21.8", viewModel.SelectedRenameVersion?.Id);
        Assert.True(viewModel.RenameVersionCommand.CanExecute(null));
    }

    // ── 回收站 ──

    private static TrashEntryInfo TrashInfo(
        string entryName,
        string versionId,
        long sizeBytes = 5_242_880,
        DateTimeOffset? trashedAt = null) => new()
    {
        EntryName = entryName,
        VersionId = versionId,
        TrashDirectory = Path.Combine(Path.GetTempPath(), "foxes-trash-tests", entryName),
        FileCount = 2,
        SizeBytes = sizeBytes,
        TrashedAt = trashedAt ?? new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero)
    };

    [Fact]
    public async Task OnNavigatedToAsync_LoadsTrashEntriesAndShowsEmptyState()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var instances = new FakeGameInstanceService
        {
            TrashEntries =
            [
                TrashInfo("1.21.8-fabric-0.20.1-20270102-120000", "1.21.8-fabric-0.20.1"),
                TrashInfo("1.20.1-20270101-083000", "1.20.1", 1_048_576, new DateTimeOffset(2027, 1, 1, 8, 30, 0, TimeSpan.Zero))
            ]
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances);

        await viewModel.OnNavigatedToAsync();

        Assert.Equal([game], instances.ListTrashRequests);
        Assert.True(viewModel.HasTrash);
        Assert.Equal(2, viewModel.TrashEntries.Count);
        Assert.Equal("版本 1.21.8-fabric-0.20.1", viewModel.TrashEntries[0].Title);
        Assert.Contains("5.0 MB", viewModel.TrashEntries[0].DetailLabel, StringComparison.Ordinal);
        Assert.Contains(
            new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero).ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
            viewModel.TrashEntries[0].DetailLabel,
            StringComparison.Ordinal);
        Assert.Contains("1.21.8-fabric-0.20.1-20270102-120000", viewModel.TrashEntries[0].DetailLabel, StringComparison.Ordinal);
        Assert.Equal("恢复", viewModel.TrashEntries[0].RestoreButtonText);
        Assert.Equal("确认永久删除", viewModel.TrashEntries[0].ConfirmDeleteLabel);
        Assert.Contains("所有文件", viewModel.TrashEntries[0].DeleteHint, StringComparison.Ordinal);
        Assert.Equal("版本 1.20.1", viewModel.TrashEntries[1].Title);
        Assert.Contains("1.0 MB", viewModel.TrashEntries[1].DetailLabel, StringComparison.Ordinal);
        Assert.False(viewModel.HasTrashMessage);

        var instances2 = new FakeGameInstanceService { TrashEntries = [] };
        var (emptyVm, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances2);
        await emptyVm.OnNavigatedToAsync();
        Assert.False(emptyVm.HasTrash);
        Assert.Empty(emptyVm.TrashEntries);
    }

    [Fact]
    public async Task RestoreTrashCommand_RestoresVersionRefreshesAndSelectsIt()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var oldId = "1.21.8-fabric-0.20.1";
        var entryName = $"{oldId}-20270102-120000";
        var instances = new FakeGameInstanceService { TrashEntries = [TrashInfo(entryName, oldId)] };
        var launchOptions = new FakeVersionLaunchOptionsService();
        launchOptions.Overrides[oldId] = new VersionLaunchOptions { MinMemoryMb = 1536, MaxMemoryMb = 2048 };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.21.8")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances, launchOptions: launchOptions);
        await viewModel.OnNavigatedToAsync();
        var item = Assert.Single(viewModel.TrashEntries);
        instances.RestoreTrashHandler = (g, name) =>
        {
            launcher.Versions = [TestData.Version("1.21.8"), TestData.Version(oldId, minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)];
            instances.TrashEntries = [];
            return Task.FromResult(InstanceRestoreResult.Success(oldId, 4, 4_194_304));
        };

        await item.RestoreCommand.ExecuteAsync(null);

        var request = Assert.Single(instances.RestoreTrashRequests);
        Assert.Equal((game, entryName), request);
        Assert.True(viewModel.HasTrashMessage);
        Assert.False(viewModel.TrashMessageIsError);
        Assert.Equal($"已从回收站恢复版本 {oldId}（4 个文件，4.0 MB），已刷新版本列表。", viewModel.TrashMessage);
        Assert.Equal(2, viewModel.Versions.Count);
        Assert.Equal(oldId, viewModel.SelectedBackupVersion?.Id);
        Assert.Equal(oldId, viewModel.SelectedExportVersion?.Id);
        Assert.Equal(oldId, viewModel.SelectedRenameVersion?.Id);
        Assert.False(viewModel.HasTrash);
        Assert.Empty(viewModel.TrashEntries);
        Assert.False(viewModel.IsOperatingTrash);
        Assert.False(item.IsBusy);
        Assert.Equal(2, instances.ListTrashRequests.Count);
        Assert.Equal(0, launchOptions.DeleteCount);
        Assert.True(launchOptions.Overrides.ContainsKey(oldId));
    }

    [Fact]
    public async Task RestoreTrashCommand_WhenTargetExists_ShowsErrorAndKeepsTrash()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var oldId = "1.21.8-fabric-0.20.1";
        var entryName = $"{oldId}-20270102-120000";
        var instances = new FakeGameInstanceService
        {
            TrashEntries = [TrashInfo(entryName, oldId)],
            RestoreTrashHandler = (_, _) => Task.FromResult(
                InstanceRestoreResult.Failure($"无法恢复版本“{oldId}”：versions/{oldId} 已存在，请先重命名或删除现有版本。"))
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version(oldId, minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances);
        await viewModel.OnNavigatedToAsync();
        var item = Assert.Single(viewModel.TrashEntries);

        await item.RestoreCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasTrashMessage);
        Assert.True(viewModel.TrashMessageIsError);
        Assert.Contains("已存在", viewModel.TrashMessage, StringComparison.Ordinal);
        Assert.Single(viewModel.TrashEntries);
        Assert.True(viewModel.HasTrash);
        Assert.Single(viewModel.Versions);
        Assert.False(viewModel.IsOperatingTrash);
        Assert.False(item.IsBusy);
        Assert.True(item.RestoreCommand.CanExecute(null));
        Assert.Single(instances.ListTrashRequests);
    }

    [Fact]
    public async Task RestoreTrashCommand_WhenServiceThrows_ShowsError()
    {
        using var temp = new TempDirectory();
        var instances = new FakeGameInstanceService
        {
            TrashEntries = [TrashInfo("1.20.1-20270102-120000", "1.20.1")],
            RestoreTrashHandler = (_, _) => throw new IOException("磁盘错误")
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, instances: instances, gameDirectory: Path.Combine(temp.Path, "game"));
        await viewModel.OnNavigatedToAsync();

        await viewModel.TrashEntries.Single().RestoreCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasTrashMessage);
        Assert.True(viewModel.TrashMessageIsError);
        Assert.Contains("从回收站恢复版本失败", viewModel.TrashMessage, StringComparison.Ordinal);
        Assert.Contains("磁盘错误", viewModel.TrashMessage, StringComparison.Ordinal);
        Assert.Single(viewModel.TrashEntries);
        Assert.False(viewModel.IsOperatingTrash);
    }

    [Fact]
    public async Task DeleteTrashCommands_RequestCancelConfirmAndCleanupLaunchOptions()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var oldId = "1.21.8-fabric-0.20.1";
        var entryA = TrashInfo($"{oldId}-20270102-120000", oldId);
        var entryB = TrashInfo("1.20.1-20270101-090000", "1.20.1");
        var entries = new List<TrashEntryInfo> { entryA, entryB };
        var instances = new FakeGameInstanceService { TrashEntries = entries };
        instances.DeleteTrashHandler = (g, name) =>
        {
            entries.RemoveAll(entry => entry.EntryName == name);
            instances.TrashEntries = entries.ToList();
            return Task.FromResult(InstanceDeleteResult.Success(Path.Combine(g, "trash", name)));
        };
        var launchOptions = new FakeVersionLaunchOptionsService();
        launchOptions.Overrides[oldId] = new VersionLaunchOptions { MinMemoryMb = 1536, MaxMemoryMb = 2048 };
        launchOptions.Overrides["1.20.1"] = new VersionLaunchOptions { MinMemoryMb = 1024, MaxMemoryMb = 2048 };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances, launchOptions: launchOptions);
        await viewModel.OnNavigatedToAsync();
        var first = viewModel.TrashEntries[0];
        var second = viewModel.TrashEntries[1];

        await first.RequestDeleteCommand.ExecuteAsync(null);
        Assert.True(first.IsConfirmingDelete);
        Assert.True(first.ConfirmDeleteCommand.CanExecute(null));
        Assert.False(first.RequestDeleteCommand.CanExecute(null));
        await second.RequestDeleteCommand.ExecuteAsync(null);
        Assert.False(first.IsConfirmingDelete);
        Assert.True(second.IsConfirmingDelete);
        second.CancelDeleteCommand.Execute(null);
        Assert.False(second.IsConfirmingDelete);
        await first.RequestDeleteCommand.ExecuteAsync(null);

        await first.ConfirmDeleteCommand.ExecuteAsync(null);

        var request = Assert.Single(instances.DeleteTrashRequests);
        Assert.Equal((game, entryA.EntryName), request);
        Assert.True(viewModel.HasTrashMessage);
        Assert.False(viewModel.TrashMessageIsError);
        Assert.Equal($"已永久删除回收站条目 {entryA.EntryName}（版本 {oldId}）。", viewModel.TrashMessage);
        Assert.Single(viewModel.TrashEntries);
        Assert.Equal(entryB.EntryName, viewModel.TrashEntries[0].EntryName);
        Assert.True(viewModel.HasTrash);
        Assert.Equal(1, launchOptions.DeleteCount);
        Assert.Equal([oldId], launchOptions.DeletedVersionIds);
        Assert.False(launchOptions.Overrides.ContainsKey(oldId));
        Assert.True(launchOptions.Overrides.ContainsKey("1.20.1"));
        Assert.False(viewModel.IsOperatingTrash);

        // 第二个条目的版本 1.20.1 仍安装着，永久删除条目时不清理它的启动设置。
        var remaining = Assert.Single(viewModel.TrashEntries);
        await remaining.RequestDeleteCommand.ExecuteAsync(null);
        await remaining.ConfirmDeleteCommand.ExecuteAsync(null);
        Assert.Equal(2, instances.DeleteTrashRequests.Count);
        Assert.Equal(1, launchOptions.DeleteCount);
        Assert.True(launchOptions.Overrides.ContainsKey("1.20.1"));
        Assert.False(viewModel.HasTrash);
    }

    [Fact]
    public async Task DeleteTrashCommand_WhenAnotherTrashEntryUsesSameVersion_KeepsLaunchOptions()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var oldId = "1.20.1";
        var entries = new List<TrashEntryInfo>
        {
            TrashInfo($"{oldId}-20270101-090000", oldId),
            TrashInfo($"{oldId}-20270102-120000", oldId)
        };
        var instances = new FakeGameInstanceService { TrashEntries = entries };
        instances.DeleteTrashHandler = (g, name) =>
        {
            entries.RemoveAll(entry => entry.EntryName == name);
            instances.TrashEntries = entries.ToList();
            return Task.FromResult(InstanceDeleteResult.Success(Path.Combine(g, "trash", name)));
        };
        var launchOptions = new FakeVersionLaunchOptionsService();
        launchOptions.Overrides[oldId] = new VersionLaunchOptions { MinMemoryMb = 1536, MaxMemoryMb = 2048 };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.21.8")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances, launchOptions: launchOptions);
        await viewModel.OnNavigatedToAsync();

        var first = viewModel.TrashEntries[0];
        await first.RequestDeleteCommand.ExecuteAsync(null);
        await first.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.Single(viewModel.TrashEntries);
        Assert.Equal(0, launchOptions.DeleteCount);
        Assert.True(launchOptions.Overrides.ContainsKey(oldId));

        var last = Assert.Single(viewModel.TrashEntries);
        await last.RequestDeleteCommand.ExecuteAsync(null);
        await last.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.Equal(1, launchOptions.DeleteCount);
        Assert.False(launchOptions.Overrides.ContainsKey(oldId));
    }

    [Fact]
    public async Task DeleteTrashCommand_WhenServiceFails_ShowsErrorAndKeepsEntry()
    {
        using var temp = new TempDirectory();
        var instances = new FakeGameInstanceService
        {
            TrashEntries = [TrashInfo("1.21.8-fabric-0.20.1-20270102-120000", "1.21.8-fabric-0.20.1")],
            DeleteTrashHandler = (_, _) => Task.FromResult(
                InstanceDeleteResult.Failure("永久删除回收站条目失败（可能正被占用或没有权限）：文件被占用。"))
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.21.8")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, instances: instances, gameDirectory: Path.Combine(temp.Path, "game"));
        await viewModel.OnNavigatedToAsync();
        var item = Assert.Single(viewModel.TrashEntries);
        await item.RequestDeleteCommand.ExecuteAsync(null);

        await item.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasTrashMessage);
        Assert.True(viewModel.TrashMessageIsError);
        Assert.Contains("永久删除回收站条目失败", viewModel.TrashMessage, StringComparison.Ordinal);
        Assert.Contains("文件被占用", viewModel.TrashMessage, StringComparison.Ordinal);
        Assert.Single(viewModel.TrashEntries);
        Assert.False(viewModel.IsOperatingTrash);
        Assert.False(item.IsBusy);
        // 失败后保留二次确认状态，可直接再次点「确认永久删除」重试。
        Assert.True(item.IsConfirmingDelete);
        Assert.True(item.ConfirmDeleteCommand.CanExecute(null));
    }

    [Fact]
    public async Task RestoreTrashCommand_WithInvalidGameDirectory_ShowsError()
    {
        using var temp = new TempDirectory();
        var instances = new FakeGameInstanceService
        {
            TrashEntries = [TrashInfo("1.21.8-fabric-0.20.1-20270102-120000", "1.21.8-fabric-0.20.1")]
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.21.8")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, instances: instances, gameDirectory: Path.Combine(temp.Path, "game"));
        await viewModel.OnNavigatedToAsync();
        viewModel.GameDirectory = "relative/game";

        await viewModel.TrashEntries.Single().RestoreCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasTrashMessage);
        Assert.True(viewModel.TrashMessageIsError);
        Assert.Equal("游戏目录尚未设置为有效的绝对路径，无法恢复版本。", viewModel.TrashMessage);
        Assert.Empty(instances.RestoreTrashRequests);
        Assert.False(viewModel.IsOperatingTrash);
    }

    [Fact]
    public async Task TrashRestore_WhileBusy_DisablesBackupExportRenameAndIgnoresThem()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService();
        var exports = new FakeModpackExportService();
        var instances = new FakeGameInstanceService
        {
            TrashEntries = [TrashInfo("1.21.8-fabric-0.20.1-20270102-120000", "1.21.8-fabric-0.20.1")]
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game, exports, instances);
        await viewModel.OnNavigatedToAsync();
        viewModel.ExportPackName = "Pack";
        viewModel.ExportPackPath = Path.Combine(temp.Path, "packs", "Pack.mrpack");
        viewModel.RenameVersionName = "custom";
        var gate = new TaskCompletionSource<InstanceRestoreResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        instances.RestoreTrashHandler = (_, _) => gate.Task;

        var restoreTask = viewModel.TrashEntries.Single().RestoreCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsOperatingTrash, "进入回收站操作状态");

        Assert.False(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        Assert.False(viewModel.ExportModpackCommand.CanExecute(null));
        Assert.False(viewModel.RenameVersionCommand.CanExecute(null));
        await viewModel.BackupSelectedVersionCommand.ExecuteAsync(null);
        Assert.Empty(backups.BackupRequests);
        await viewModel.ExportModpackCommand.ExecuteAsync(null);
        Assert.Empty(exports.ExportRequests);
        await viewModel.RenameVersionCommand.ExecuteAsync(null);
        Assert.Empty(instances.RenameRequests);

        gate.SetResult(InstanceRestoreResult.Success("1.21.8-fabric-0.20.1", 2, 2048));
        await restoreTask;

        Assert.False(viewModel.IsOperatingTrash);
        Assert.True(viewModel.BackupSelectedVersionCommand.CanExecute(null));
        Assert.True(viewModel.ExportModpackCommand.CanExecute(null));
        Assert.True(viewModel.RenameVersionCommand.CanExecute(null));
    }

    [Fact]
    public async Task TrashOperations_WhileRenamingOrBackingUpOrExporting_AreIgnored()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var backups = new FakeInstanceBackupService();
        var exports = new FakeModpackExportService();
        var instances = new FakeGameInstanceService
        {
            TrashEntries = [TrashInfo("1.21.8-fabric-0.20.1-20270102-120000", "1.21.8-fabric-0.20.1")]
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, backups, game, exports, instances);
        await viewModel.OnNavigatedToAsync();
        var item = viewModel.TrashEntries.Single();

        // 重命名中：恢复/删除被忽略。
        viewModel.RenameVersionName = "custom";
        var renameGate = new TaskCompletionSource<InstanceRenameResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        instances.RenameHandler = (_, _, _) => renameGate.Task;
        var renameTask = viewModel.RenameVersionCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsRenamingVersion, "进入重命名状态");
        await item.RestoreCommand.ExecuteAsync(null);
        Assert.Empty(instances.RestoreTrashRequests);
        await item.RequestDeleteCommand.ExecuteAsync(null);
        Assert.False(item.IsConfirmingDelete);
        renameGate.SetResult(InstanceRenameResult.Success("1.21.8-fabric-0.20.1", "custom", Path.Combine(game, "versions", "custom")));
        await renameTask;

        // 备份中：恢复被忽略。
        var backupGate = new TaskCompletionSource<InstanceBackupResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        backups.BackupHandler = _ => backupGate.Task;
        var backupTask = viewModel.BackupSelectedVersionCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsBackingUp, "进入备份状态");
        await viewModel.TrashEntries[0].RestoreCommand.ExecuteAsync(null);
        Assert.Empty(instances.RestoreTrashRequests);
        backupGate.SetResult(InstanceBackupResult.Success(Path.Combine(game, "backups", "new.zip"), 1, 10, 5));
        await backupTask;

        // 导出中：恢复被忽略。
        viewModel.ExportPackName = "Pack";
        viewModel.ExportPackPath = Path.Combine(temp.Path, "packs", "Pack.mrpack");
        var exportGate = new TaskCompletionSource<ModpackExportResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        exports.ExportHandler = _ => exportGate.Task;
        var exportTask = viewModel.ExportModpackCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsExportingModpack, "进入导出状态");
        await viewModel.TrashEntries[0].RestoreCommand.ExecuteAsync(null);
        Assert.Empty(instances.RestoreTrashRequests);
        exportGate.SetResult(ModpackExportResult.Success(
            Path.Combine(temp.Path, "packs", "Pack.mrpack"), 0, 0, 0, 128, "Pack", "1.0.0", "1.21.8", GameLoaderKind.Fabric, "0.20.1"));
        await exportTask;
        Assert.True(viewModel.TrashEntries[0].RestoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenTrashListThrows_StillShowsVersionsAndTrashError()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var instances = new FakeGameInstanceService
        {
            ListTrashHandler = _ => throw new IOException("回收站不可读")
        };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances);

        await viewModel.OnNavigatedToAsync();

        Assert.True(viewModel.HasVersions);
        Assert.Single(viewModel.Versions);
        Assert.False(viewModel.HasError);
        Assert.Empty(viewModel.TrashEntries);
        Assert.False(viewModel.HasTrash);
        Assert.True(viewModel.HasTrashMessage);
        Assert.True(viewModel.TrashMessageIsError);
        Assert.Contains("读取回收站失败", viewModel.TrashMessage, StringComparison.Ordinal);
        Assert.Contains("回收站不可读", viewModel.TrashMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefreshCommand_ReloadsTrashEntries()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var instances = new FakeGameInstanceService { TrashEntries = [] };
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, gameDirectory: game, instances: instances);
        await viewModel.OnNavigatedToAsync();
        Assert.False(viewModel.HasTrash);
        instances.TrashEntries = [TrashInfo("1.20.1-20270102-120000", "1.20.1")];

        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(2, instances.ListTrashRequests.Count);
        Assert.True(viewModel.HasTrash);
        Assert.Equal("1.20.1-20270102-120000", Assert.Single(viewModel.TrashEntries).EntryName);
    }

}
