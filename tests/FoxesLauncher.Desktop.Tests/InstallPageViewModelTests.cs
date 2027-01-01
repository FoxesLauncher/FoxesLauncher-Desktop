using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;
using FoxesLauncher.Desktop.Services;
using FoxesLauncher.Desktop.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Desktop.Tests;

public sealed class InstallPageViewModelTests
{
    private static RemoteVersion Release(string id, bool latest = false) => new()
    {
        Id = id,
        Type = "release",
        ReleaseTime = new DateTimeOffset(2025, 7, 17, 12, 0, 0, TimeSpan.Zero),
        IsLatestRelease = latest
    };

    private static RemoteVersion Snapshot(string id, bool latest = false) => new()
    {
        Id = id,
        Type = "snapshot",
        ReleaseTime = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero),
        IsLatestSnapshot = latest
    };

    [Fact]
    public async Task OnNavigatedToAsync_LoadsVersionsSelectsLatestReleaseAndMarksInstalled()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal(1, context.Install.AvailableVersionsRequestCount);
        Assert.Equal(DownloadSource.Official, context.Install.LastAvailableSource);
        Assert.Equal(context.GameDirectory, context.ViewModel.GameDirectory);
        Assert.Equal(context.GameDirectory, context.Launcher.LastVersionDirectory);
        Assert.Equal("Mojang 官方源", context.ViewModel.DownloadSourceLabel);
        Assert.Equal(2, context.ViewModel.Versions.Count);
        Assert.DoesNotContain(context.ViewModel.Versions, version => version.Id == "26w01a");
        Assert.True(context.ViewModel.HasVersions);
        Assert.False(context.ViewModel.ShowEmptyState);
        Assert.False(context.ViewModel.HasError);
        Assert.False(context.ViewModel.IsLoading);
        Assert.Equal("1.21.8", context.ViewModel.SelectedVersion?.Id);
        Assert.True(context.ViewModel.SelectedVersion?.IsInstalled);
        Assert.Equal("已安装", context.ViewModel.InstallButtonText);
        Assert.Contains("已安装", context.ViewModel.SelectedVersionSummary, StringComparison.Ordinal);
        Assert.False(context.ViewModel.InstallCommand.CanExecute(null));
        Assert.Equal("共 2 个版本", context.ViewModel.CountLabel);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithMirrorSource_RequestsMirrorList()
    {
        using var context = new InstallContext();
        context.Settings.Settings = context.Settings.Settings with { DownloadSource = DownloadSource.Bmclapi };

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal(DownloadSource.Bmclapi, context.Install.LastAvailableSource);
        Assert.Equal("BMCLAPI 镜像", context.ViewModel.DownloadSourceLabel);
        Assert.True(context.ViewModel.InstallCommand.CanExecute(null));
        Assert.Equal("安装所选版本", context.ViewModel.InstallButtonText);
    }

    [Fact]
    public async Task FilteringBySearchAndSnapshots_UpdatesListAndEmptyState()
    {
        using var context = new InstallContext();
        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal(2, context.ViewModel.Versions.Count);

        context.ViewModel.ShowAllTypes = true;
        Assert.Equal(3, context.ViewModel.Versions.Count);

        context.ViewModel.FilterText = "26w";
        Assert.Single(context.ViewModel.Versions);
        Assert.Equal("26w01a", context.ViewModel.SelectedVersion?.Id);
        Assert.Equal("快照", context.ViewModel.SelectedVersion?.TypeLabel);
        Assert.Equal("最新快照", context.ViewModel.SelectedVersion?.BadgeLabel);

        context.ViewModel.FilterText = "zzz";
        Assert.Empty(context.ViewModel.Versions);
        Assert.False(context.ViewModel.HasVersions);
        Assert.True(context.ViewModel.ShowEmptyState);
        Assert.Equal("没有匹配的版本", context.ViewModel.CountLabel);
        Assert.Null(context.ViewModel.SelectedVersion);
        Assert.False(context.ViewModel.InstallCommand.CanExecute(null));

        context.ViewModel.FilterText = "1.20";
        context.ViewModel.ShowAllTypes = false;
        Assert.Single(context.ViewModel.Versions);
        Assert.Equal("1.20.1", context.ViewModel.SelectedVersion?.Id);
        Assert.Equal("1.20.1 · 正式版 · 2025-07-17", context.ViewModel.SelectedVersionSummary);
    }

    [Fact]
    public async Task InstallCommand_InstallsSelectedVersion_ReportsProgressAndMarksInstalled()
    {
        using var context = new InstallContext();
        context.Settings.Settings = context.Settings.Settings with { DownloadSource = DownloadSource.Bmclapi };
        context.Install.InstallHandler = (request, progress) =>
        {
            progress?.Report(new InstallProgress
            {
                Stage = InstallStage.Assets,
                Message = "正在补全资源文件（1/2）",
                Fraction = 0.5
            });
            return Task.FromResult(InstallResult.Success(request.VersionId, 5, 1, 4096));
        };

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.InstallCommand.ExecuteAsync(null);

        Assert.Equal(1, context.Install.InstallCount);
        Assert.Equal(context.GameDirectory, context.Install.LastInstallRequest?.GameDirectory);
        Assert.Equal("1.21.8", context.Install.LastInstallRequest?.VersionId);
        Assert.Equal(DownloadSource.Bmclapi, context.Install.LastInstallRequest?.DownloadSource);
        Assert.False(context.ViewModel.IsInstalling);
        Assert.Equal(100, context.ViewModel.InstallProgressPercent);
        Assert.Equal("安装完成", context.ViewModel.InstallProgressMessage);
        Assert.True(context.ViewModel.ShowInstallProgress);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.False(context.ViewModel.StatusIsError);
        Assert.Contains("已安装 1.21.8", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("新增 5 个文件", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("跳过 1 个已有文件", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.SelectedVersion?.IsInstalled);
        Assert.True(context.ViewModel.Versions.Single(version => version.Id == "1.21.8").IsInstalled);
        Assert.Equal("已安装", context.ViewModel.InstallButtonText);
        Assert.False(context.ViewModel.InstallCommand.CanExecute(null));
    }

    [Fact]
    public async Task InstallCommand_WhenInstallFails_ShowsErrorAndAllowsRetry()
    {
        using var context = new InstallContext();
        context.Install.InstallHandler = (_, _) => Task.FromResult(
            InstallResult.Failure("有 1 个文件下载失败：libraries/demo.jar。请检查网络后重试。", "1.21.8", failedFiles: 1));

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.InstallCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsInstalling);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("安装失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("下载失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("安装未完成", context.ViewModel.InstallProgressMessage);
        Assert.True(context.ViewModel.ShowInstallProgress);
        Assert.False(context.ViewModel.SelectedVersion?.IsInstalled);
        Assert.True(context.ViewModel.InstallCommand.CanExecute(null));
    }

    [Fact]
    public async Task InstallCommand_WhenHandlerThrows_ShowsErrorAndStopsInstalling()
    {
        using var context = new InstallContext();
        context.Install.InstallHandler = (_, _) => throw new InvalidOperationException("磁盘写入失败");

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.InstallCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsInstalling);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("安装失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("磁盘写入失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.False(context.ViewModel.SelectedVersion?.IsInstalled);
        Assert.True(context.ViewModel.InstallCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenVersionListFails_ShowsError()
    {
        using var context = new InstallContext();
        context.Install.AvailableVersionsException = new InvalidOperationException("网络不可用");

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.HasError);
        Assert.Contains("获取可安装版本失败", context.ViewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("网络不可用", context.ViewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(context.ViewModel.Versions);
        Assert.False(context.ViewModel.HasVersions);
        Assert.False(context.ViewModel.ShowEmptyState);
        Assert.Null(context.ViewModel.SelectedVersion);
        Assert.False(context.ViewModel.IsLoading);
        Assert.False(context.ViewModel.InstallCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_InvalidGameDirectory_DisablesInstallButStillListsVersions()
    {
        using var context = new InstallContext();
        context.Settings.Settings = LauncherSettings.CreateDefault("relative/game");

        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.IsGameDirectoryValid);
        Assert.True(context.ViewModel.HasVersions);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("游戏目录", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.False(context.ViewModel.InstallCommand.CanExecute(null));
        Assert.Equal(0, context.Launcher.VersionRequestCount);
    }

    [Fact]
    public async Task OpenSettingsAndOpenHomeCommands_RequestNavigation()
    {
        using var context = new InstallContext();
        var requested = new List<string>();
        context.Navigation.NavigationRequested += (_, key) => requested.Add(key);

        context.ViewModel.OpenSettingsCommand.Execute(null);
        context.ViewModel.OpenHomeCommand.Execute(null);

        Assert.Equal([PageKeys.Settings, PageKeys.Home], requested);
    }

    [Fact]
    public async Task RefreshCommand_ReloadsVersionList()
    {
        using var context = new InstallContext();
        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal(2, context.ViewModel.Versions.Count);

        context.Install.AvailableVersions = [Release("1.21.9", latest: true), Snapshot("26w02a", latest: true)];
        await context.ViewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(2, context.Install.AvailableVersionsRequestCount);
        Assert.Equal("1.21.9", context.ViewModel.SelectedVersion?.Id);
        Assert.Single(context.ViewModel.Versions);
    }

    private sealed class InstallContext : IDisposable
    {
        public InstallContext()
        {
            Temp = new TempDirectory();
            GameDirectory = Path.Combine(Temp.Path, "game");
            Settings = new FakeSettingsService(LauncherSettings.CreateDefault(GameDirectory));
            Install.AvailableVersions =
            [
                Release("1.21.8", latest: true),
                Snapshot("26w01a", latest: true),
                Release("1.20.1")
            ];
            ViewModel = new InstallPageViewModel(
                Install,
                Launcher,
                Settings,
                Navigation,
                NullLogger<InstallPageViewModel>.Instance);
        }

        public TempDirectory Temp { get; }

        public string GameDirectory { get; }

        public FakeGameInstallService Install { get; } = new();

        public FakeGameLauncher Launcher { get; } = new();

        public FakeSettingsService Settings { get; }

        public NavigationService Navigation { get; } = new();

        public InstallPageViewModel ViewModel { get; }

        public void Dispose() => Temp.Dispose();
    }
}
