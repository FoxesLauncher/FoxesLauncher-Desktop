using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;
using FoxesLauncher.Desktop.Services;
using FoxesLauncher.Desktop.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Desktop.Tests;

public sealed class HomePageViewModelTests
{
    [Fact]
    public async Task OnNavigatedToAsync_PopulatesEnvironmentAndSelectsFirstLaunchableVersion()
    {
        using var context = new HomeContext();
        context.Launcher.Versions =
        [
            TestData.Version("1.20.1-broken-pack", broken: true),
            TestData.Version("1.20.1"),
            TestData.Version("1.20.1-forge-47.2.0", loader: GameLoaderKind.Forge)
        ];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Java.Runtimes.Add(TestData.Java(21));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal(3, context.ViewModel.Versions.Count);
        Assert.True(context.ViewModel.HasVersions);
        Assert.Equal("1.20.1", context.ViewModel.SelectedVersion?.Id);
        Assert.True(context.ViewModel.JavaHeadline == "Java 17");
        Assert.Contains("自动选择", context.ViewModel.JavaDetail, StringComparison.Ordinal);
        Assert.Equal("3 个版本", context.ViewModel.VersionsHeadline);
        Assert.Contains("1 个版本无法启动", context.ViewModel.VersionsDetail, StringComparison.Ordinal);
        Assert.Contains("原版", context.ViewModel.SelectedVersionMeta, StringComparison.Ordinal);
        Assert.Contains("需要 Java 17", context.ViewModel.SelectedVersionMeta, StringComparison.Ordinal);
        Assert.Equal("离线玩家 · Foxes", context.ViewModel.PlayerNameLabel);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.False(context.ViewModel.StatusIsError);
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.Equal("启动游戏", context.ViewModel.LaunchButtonText);
        Assert.True(context.ViewModel.HasNoLogs);
    }

    [Fact]
    public async Task OnNavigatedToAsync_NoVersions_DisablesLaunchAndWarns()
    {
        using var context = new HomeContext();
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.HasVersions);
        Assert.Null(context.ViewModel.SelectedVersion);
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("未发现已安装的游戏版本", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("先将游戏版本放入游戏目录", context.ViewModel.SelectedVersionMeta, StringComparison.Ordinal);
        Assert.Equal("0 个版本", context.ViewModel.VersionsHeadline);
    }

    [Fact]
    public async Task OnNavigatedToAsync_OnlyBrokenVersion_DisablesLaunch()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("broken", broken: true)];
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.NotNull(context.ViewModel.SelectedVersion);
        Assert.True(context.ViewModel.SelectedVersion!.IsBroken);
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.Contains("无法启动", context.ViewModel.SelectedVersionMeta, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsWarning);
    }

    [Fact]
    public async Task OnNavigatedToAsync_InvalidSettings_DisablesLaunchAndShowsError()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with { PlayerName = "bad name!" };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("设置需要修正", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("离线玩家名", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_ExplicitJavaOutsideDiscoveredList_IsProbedForDisplay()
    {
        using var context = new HomeContext();
        var javaPath = Path.Combine(context.Temp.Path, "custom-java", "bin", "java");
        context.Settings.Settings = context.Settings.Settings with { JavaExecutablePath = javaPath };
        context.Java.ProbeResult = TestData.Java(17, javaPath);
        context.Launcher.Versions = [TestData.Version("1.20.1")];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal([javaPath], context.Java.ProbeRequests);
        Assert.Equal("Java 17", context.ViewModel.JavaHeadline);
        Assert.Contains("手动指定", context.ViewModel.JavaDetail, StringComparison.Ordinal);
        Assert.Contains("Test Runtime", context.ViewModel.JavaDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnNavigatedToAsync_InstanceVersionWithAutoMode_ReportsIsolatedLaunchDirectory()
    {
        using var context = new HomeContext();
        var gameDirectory = Path.Combine(context.Temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "versions", "EndlessMC", "mods"));
        context.Settings.Settings = context.Settings.Settings with
        {
            GameDirectory = gameDirectory,
            VersionIsolationMode = VersionIsolationMode.Auto
        };
        context.Launcher.Versions = [TestData.Version("EndlessMC", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)];
        context.Java.Runtimes.Add(TestData.Java(21));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Contains("实例隔离", context.ViewModel.SelectedVersionStorageLabel, StringComparison.Ordinal);
        Assert.Contains("EndlessMC", context.ViewModel.SelectedVersionStorageLabel, StringComparison.Ordinal);

        context.Launcher.LaunchHandler = (_, _) => Task.FromResult(LaunchResult.Failure("测试失败"));
        await context.ViewModel.LaunchCommand.ExecuteAsync(null);
        Assert.Equal(VersionIsolationMode.Auto, context.Launcher.LastRequest?.VersionIsolationMode);
    }

    [Fact]
    public async Task OnNavigatedToAsync_PlainVersionWithAutoMode_ReportsSharedLaunchDirectory()
    {
        using var context = new HomeContext();
        var gameDirectory = Path.Combine(context.Temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "versions", "1.20.1"));
        context.Settings.Settings = context.Settings.Settings with { GameDirectory = gameDirectory };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Contains("共享", context.ViewModel.SelectedVersionStorageLabel, StringComparison.Ordinal);
        Assert.DoesNotContain("实例隔离", context.ViewModel.SelectedVersionStorageLabel, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnNavigatedToAsync_NeverIsolation_KeepsInstanceVersionOnSharedDirectory()
    {
        using var context = new HomeContext();
        var gameDirectory = Path.Combine(context.Temp.Path, ".minecraft");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "versions", "EndlessMC", "mods"));
        context.Settings.Settings = context.Settings.Settings with
        {
            GameDirectory = gameDirectory,
            VersionIsolationMode = VersionIsolationMode.Never
        };
        context.Launcher.Versions = [TestData.Version("EndlessMC", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)];
        context.Java.Runtimes.Add(TestData.Java(21));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Contains("共享", context.ViewModel.SelectedVersionStorageLabel, StringComparison.Ordinal);
        Assert.Contains("始终共享", context.ViewModel.SelectedVersionStorageLabel, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LaunchCommand_WhenSucceeds_ShowsRunningThenExitReenablesLaunch()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.LaunchHandler = async (_, progress) =>
        {
            progress?.Report(new LaunchLogEntry(DateTimeOffset.Now, LaunchLogKind.Launcher, "测试进度"));
            await Task.Delay(20);
            return LaunchResult.Success(4242, TimeSpan.FromMilliseconds(10));
        };
        await context.ViewModel.OnNavigatedToAsync();

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(1, context.Launcher.LaunchCount);
        Assert.NotNull(context.Launcher.LastRequest);
        Assert.Equal("1.20.1", context.Launcher.LastRequest!.VersionId);
        Assert.Equal(context.Settings.Settings.GameDirectory, context.Launcher.LastRequest.GameDirectory);
        Assert.Equal("Foxes", context.Launcher.LastRequest.PlayerName);
        Assert.Equal(512, context.Launcher.LastRequest.MinMemoryMb);
        Assert.Equal(4096, context.Launcher.LastRequest.MaxMemoryMb);
        Assert.Equal(VersionIsolationMode.Auto, context.Launcher.LastRequest.VersionIsolationMode);
        Assert.True(context.ViewModel.IsGameRunning);
        Assert.False(context.ViewModel.IsLaunching);
        Assert.Equal("游戏运行中", context.ViewModel.LaunchButtonText);
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("PID 4242", context.ViewModel.StatusMessage, StringComparison.Ordinal);

        await AsyncTest.WaitUntilAsync(
            () => context.ViewModel.Logs.Any(line => line.Message == "测试进度"),
            "进度日志进入列表");

        Assert.True(context.ViewModel.HasLogs);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("PID 4242", StringComparison.Ordinal));

        context.Launcher.LastProgress!.Report(
            new LaunchLogEntry(DateTimeOffset.Now, LaunchLogKind.GameExited, "游戏进程已退出（退出码 0）。", 0));

        await AsyncTest.WaitUntilAsync(() => !context.ViewModel.IsGameRunning, "游戏退出后恢复状态");

        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.Equal("启动游戏", context.ViewModel.LaunchButtonText);
        Assert.Contains("退出码 0", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.False(context.ViewModel.StatusIsError);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("退出码 0", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LaunchCommand_WhenBackendFails_ShowsErrorAndAllowsRetry()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.LaunchHandler = (_, _) => Task.FromResult(LaunchResult.Failure("测试启动失败"));
        await context.ViewModel.OnNavigatedToAsync();

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsGameRunning);
        Assert.False(context.ViewModel.IsLaunching);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Equal("测试启动失败", context.ViewModel.StatusMessage);
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.Equal("启动游戏", context.ViewModel.LaunchButtonText);
        Assert.True(context.ViewModel.HasLogs);
    }

    [Fact]
    public async Task LaunchCommand_WhenHandlerThrows_ShowsErrorLogAndAllowsRetry()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.LaunchHandler = (_, _) => throw new InvalidOperationException("意外爆炸");
        await context.ViewModel.OnNavigatedToAsync();

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsGameRunning);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("意外爆炸", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.IsError && line.Message.Contains("意外爆炸", StringComparison.Ordinal));
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
    }

    [Fact]
    public async Task LaunchCommand_WhenExitArrivesBeforeLaunchReturns_DoesNotStickInRunningState()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        var allowReturn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Launcher.LaunchHandler = async (_, progress) =>
        {
            progress?.Report(new LaunchLogEntry(
                DateTimeOffset.Now,
                LaunchLogKind.GameExited,
                "游戏进程已退出（退出码 0）。",
                0));
            await allowReturn.Task;
            return LaunchResult.Success(4242, TimeSpan.FromMilliseconds(5));
        };
        await context.ViewModel.OnNavigatedToAsync();

        var launchTask = context.ViewModel.LaunchCommand.ExecuteAsync(null);

        await AsyncTest.WaitUntilAsync(
            () => context.ViewModel.Logs.Any(line => line.Message.Contains("退出码 0", StringComparison.Ordinal)),
            "退出回调先于启动返回被处理");
        allowReturn.SetResult();
        await launchTask;

        Assert.False(context.ViewModel.IsGameRunning);
        Assert.False(context.ViewModel.IsLaunching);
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.Equal("启动游戏", context.ViewModel.LaunchButtonText);
        Assert.Contains("退出码 0", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClearLogsCommand_EmptiesLogsAndShowsPlaceholderState()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.LaunchHandler = (_, progress) =>
        {
            progress?.Report(new LaunchLogEntry(DateTimeOffset.Now, LaunchLogKind.Launcher, "一行日志"));
            return Task.FromResult(LaunchResult.Failure("失败"));
        };
        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.LaunchCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(
            () => context.ViewModel.Logs.Any(line => line.Message == "一行日志"),
            "进度日志写入");

        context.ViewModel.ClearLogsCommand.Execute(null);

        Assert.Empty(context.ViewModel.Logs);
        Assert.False(context.ViewModel.HasLogs);
        Assert.True(context.ViewModel.HasNoLogs);
    }

    [Fact]
    public async Task OpenSettingsCommand_RequestsSettingsPage()
    {
        using var context = new HomeContext();
        string? requested = null;
        context.Navigation.NavigationRequested += (_, key) => requested = key;

        context.ViewModel.OpenSettingsCommand.Execute(null);

        Assert.Equal(PageKeys.Settings, requested);
    }

    private sealed class HomeContext : IDisposable
    {
        public HomeContext()
        {
            Settings = new FakeSettingsService(LauncherSettings.CreateDefault(Path.Combine(Temp.Path, "game")));
            ViewModel = new HomePageViewModel(
                Launcher,
                Java,
                Settings,
                Navigation,
                NullLogger<HomePageViewModel>.Instance);
        }

        public TempDirectory Temp { get; } = new();

        public FakeGameLauncher Launcher { get; } = new();

        public FakeJavaRuntimeProvider Java { get; } = new();

        public FakeSettingsService Settings { get; }

        public NavigationService Navigation { get; } = new();

        public HomePageViewModel ViewModel { get; }

        public void Dispose() => Temp.Dispose();
    }
}