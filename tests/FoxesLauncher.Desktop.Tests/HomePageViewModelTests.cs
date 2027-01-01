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
    public async Task LaunchCommand_PassesWindowGcAndJvmOptionsFromSettings()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            WindowWidth = 960,
            WindowHeight = 540,
            GcMode = GameGcMode.Zgc,
            AdditionalJvmArguments = "-Dfile.encoding=UTF-8 -Dfoxes.test=1"
        };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        await context.ViewModel.OnNavigatedToAsync();

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        var request = context.Launcher.LastRequest;
        Assert.NotNull(request);
        Assert.Equal(960, request!.WindowWidth);
        Assert.Equal(540, request.WindowHeight);
        Assert.Equal(GameGcMode.Zgc, request.GcMode);
        Assert.Equal("-Dfile.encoding=UTF-8 -Dfoxes.test=1", request.AdditionalJvmArguments);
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

    [Fact]
    public async Task OnNavigatedToAsync_WhenPreflightHasRepairableErrors_DisablesLaunchAndOffersRepair()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.PreflightHandler = _ => Task.FromResult(new LaunchPreflightResult
        {
            Errors = ["缺少客户端 jar：versions/1.20.1/1.20.1.jar"],
            Warnings = ["未找到资源索引 assets/indexes/5.json，游戏可能缺少贴图/声音等资源。"],
            CanRepair = true
        });

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.HasPreflightInfo);
        Assert.True(context.ViewModel.PreflightHasErrors);
        Assert.True(context.ViewModel.PreflightHasWarnings);
        Assert.True(context.ViewModel.PreflightCanRepair);
        Assert.Contains("可补全资源", context.ViewModel.PreflightHeadline, StringComparison.Ordinal);
        Assert.Contains("缺少客户端 jar", context.ViewModel.PreflightDetail, StringComparison.Ordinal);
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.True(context.ViewModel.RepairResourcesCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("补全资源", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal(1, context.Launcher.PreflightRequestCount);
        Assert.Equal("1.20.1", context.Launcher.LastPreflightRequest?.VersionId);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenPreflightHasOnlyIsolationWarning_LaunchStaysEnabled()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.PreflightHandler = _ => Task.FromResult(new LaunchPreflightResult
        {
            Warnings = ["版本目录含 mods、config、saves 等实例数据，但当前以共享 .minecraft 目录启动。"],
            CanRepair = false
        });

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.PreflightHasWarnings);
        Assert.False(context.ViewModel.PreflightHasErrors);
        Assert.False(context.ViewModel.PreflightCanRepair);
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.False(context.ViewModel.RepairResourcesCommand.CanExecute(null));
        Assert.Contains("提示", context.ViewModel.PreflightHeadline, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsSuccess);
    }

    [Fact]
    public async Task RepairResourcesCommand_CompletesResourcesRechecksPreflightAndEnablesLaunch()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with { DownloadSource = DownloadSource.Bmclapi };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        var preflightCalls = 0;
        context.Launcher.PreflightHandler = _ =>
        {
            preflightCalls++;
            return Task.FromResult(preflightCalls == 1
                ? new LaunchPreflightResult { Errors = ["缺少客户端 jar：versions/1.20.1/1.20.1.jar"], CanRepair = true }
                : LaunchPreflightResult.Clean);
        };
        context.InstallService.CompleteHandler = (request, progress) =>
        {
            progress?.Report(new InstallProgress
            {
                Stage = InstallStage.VersionFiles,
                Message = "正在补全版本文件（1/2）",
                Fraction = 0.5
            });
            return Task.FromResult(InstallResult.Success(request.VersionId, 1, 3, 2048));
        };

        await context.ViewModel.OnNavigatedToAsync();
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));

        await context.ViewModel.RepairResourcesCommand.ExecuteAsync(null);

        Assert.Equal(1, context.InstallService.CompleteCount);
        Assert.Equal("1.20.1", context.InstallService.LastCompleteRequest?.VersionId);
        Assert.Equal(DownloadSource.Bmclapi, context.InstallService.LastCompleteRequest?.DownloadSource);
        Assert.Equal(2, context.Launcher.PreflightRequestCount);
        Assert.False(context.ViewModel.PreflightHasErrors);
        Assert.False(context.ViewModel.IsRepairing);
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("资源已补全", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("资源补全完成", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RepairResourcesCommand_WhenRepairFails_ShowsErrorAndKeepsLaunchBlocked()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.PreflightHandler = _ => Task.FromResult(new LaunchPreflightResult
        {
            Errors = ["缺少运行库/本地库：org/example/demo/1.0/demo-1.0.jar"],
            CanRepair = true
        });
        context.InstallService.CompleteHandler = (_, _) => Task.FromResult(InstallResult.Failure("有 1 个文件下载失败：libraries/demo.jar。请检查网络后重试。"));

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.RepairResourcesCommand.ExecuteAsync(null);

        Assert.True(context.ViewModel.PreflightHasErrors);
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("补全资源失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("补全资源失败", StringComparison.Ordinal));
        Assert.True(context.ViewModel.RepairResourcesCommand.CanExecute(null));
        Assert.False(context.ViewModel.IsRepairing);
    }

    [Fact]
    public async Task LaunchCommand_WhenBackendPreflightFails_RefreshesPreflightAndShowsError()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        var preflightCalls = 0;
        context.Launcher.PreflightHandler = _ =>
        {
            preflightCalls++;
            return Task.FromResult(preflightCalls == 1
                ? LaunchPreflightResult.Clean
                : new LaunchPreflightResult { Errors = ["缺少运行库/本地库：org/example/demo/1.0/demo-1.0.jar"], CanRepair = true });
        };
        context.Launcher.LaunchHandler = (_, _) => Task.FromResult(LaunchResult.Failure("启动前检查未通过：缺少运行库/本地库：org/example/demo/1.0/demo-1.0.jar"));

        await context.ViewModel.OnNavigatedToAsync();
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(2, context.Launcher.PreflightRequestCount);
        Assert.True(context.ViewModel.PreflightHasErrors);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("启动前检查未通过", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
    }

    [Fact]
    public async Task SelectingAnotherVersion_RefreshesPreflight()
    {
        using var context = new HomeContext();
        context.Launcher.Versions =
        [
            TestData.Version("1.20.1"),
            TestData.Version("1.20.1-forge-47.2.0", loader: GameLoaderKind.Forge)
        ];
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal("1.20.1", context.Launcher.LastPreflightRequest?.VersionId);

        context.ViewModel.SelectedVersion = context.ViewModel.Versions.Single(version => version.Id == "1.20.1-forge-47.2.0");

        await AsyncTest.WaitUntilAsync(
            () => context.Launcher.PreflightRequestCount >= 2 && context.Launcher.LastPreflightRequest?.VersionId == "1.20.1-forge-47.2.0",
            "切换版本后刷新启动前检查");
        Assert.True(context.ViewModel.PreflightHasErrors == false);
    }

    [Fact]
    public async Task OnNavigatedToAsync_CountsModsForSelectedVersion()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.InstanceService.ModCount = 53;

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal("mods：53 个", context.ViewModel.SelectedVersionModsLabel);
        Assert.Equal(1, context.InstanceService.ModCountRequestCount);
        Assert.Equal(context.Settings.Settings.GameDirectory, context.InstanceService.LastModCountGameDirectory);
        Assert.Equal("1.20.1", context.InstanceService.LastModCountVersionId);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithoutMods_ShowsNoModsLabel()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal("mods：无", context.ViewModel.SelectedVersionModsLabel);
    }

    [Fact]
    public async Task OpenInstanceFolderCommand_OpensSelectedVersionDirectory()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        var versionDir = Path.Combine(context.Settings.Settings.GameDirectory, "versions", "1.20.1");
        Directory.CreateDirectory(versionDir);

        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.OpenInstanceFolderCommand.Execute(null);

        Assert.Equal([versionDir], context.Shell.OpenedDirectories);
    }

    [Fact]
    public async Task OpenInstanceFolderCommand_WhenShellFails_ShowsError()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Shell.Exception = new InvalidOperationException("无法打开文件管理器");

        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.OpenInstanceFolderCommand.Execute(null);

        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("打开实例目录失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("无法打开文件管理器", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("打开实例目录失败", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RequestDeleteVersionCommand_ShowsConfirmationAndBlocksLaunch()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.OnNavigatedToAsync();
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));

        context.ViewModel.RequestDeleteVersionCommand.Execute(null);

        Assert.True(context.ViewModel.IsConfirmingDelete);
        Assert.Contains("1.20.1", context.ViewModel.DeleteConfirmationText, StringComparison.Ordinal);
        Assert.Contains("无法恢复", context.ViewModel.DeleteConfirmationText, StringComparison.Ordinal);
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.True(context.ViewModel.ConfirmDeleteVersionCommand.CanExecute(null));

        context.ViewModel.CancelDeleteVersionCommand.Execute(null);

        Assert.False(context.ViewModel.IsConfirmingDelete);
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.False(context.ViewModel.ConfirmDeleteVersionCommand.CanExecute(null));
    }

    [Fact]
    public async Task ConfirmDeleteVersionCommand_Success_DeletesRefreshesAndSelectsNextVersion()
    {
        using var context = new HomeContext();
        context.Launcher.Versions =
        [
            TestData.Version("1.20.1"),
            TestData.Version("1.20.1-forge-47.2.0", loader: GameLoaderKind.Forge)
        ];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.InstanceService.DeleteHandler = (_, versionId) =>
        {
            context.Launcher.Versions.RemoveAll(version => version.Id == versionId);
            return Task.FromResult(InstanceDeleteResult.Success(versionId));
        };

        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.RequestDeleteVersionCommand.Execute(null);
        await context.ViewModel.ConfirmDeleteVersionCommand.ExecuteAsync(null);

        Assert.Equal(1, context.InstanceService.DeleteCount);
        Assert.Equal(context.Settings.Settings.GameDirectory, context.InstanceService.LastDeleteGameDirectory);
        Assert.Equal("1.20.1", context.InstanceService.LastDeleteVersionId);
        Assert.Equal(2, context.Launcher.VersionRequestCount);
        Assert.Single(context.ViewModel.Versions);
        Assert.Equal("1.20.1-forge-47.2.0", context.ViewModel.SelectedVersion?.Id);
        Assert.False(context.ViewModel.IsConfirmingDelete);
        Assert.False(context.ViewModel.IsDeletingVersion);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("已删除版本 1.20.1", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已删除版本 1.20.1", StringComparison.Ordinal));
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
    }

    [Fact]
    public async Task ConfirmDeleteVersionCommand_WhenFails_ShowsErrorAndKeepsList()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.InstanceService.DeleteHandler = (_, _) =>
            Task.FromResult(InstanceDeleteResult.Failure("版本目录是链接（junction/符号链接），已取消删除。"));

        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.RequestDeleteVersionCommand.Execute(null);
        await context.ViewModel.ConfirmDeleteVersionCommand.ExecuteAsync(null);

        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("删除版本失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("链接", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Single(context.ViewModel.Versions);
        Assert.Equal("1.20.1", context.ViewModel.SelectedVersion?.Id);
        Assert.False(context.ViewModel.IsDeletingVersion);
        Assert.False(context.ViewModel.IsConfirmingDelete);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("删除版本失败", StringComparison.Ordinal));
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
    }

    [Fact]
    public async Task ConfirmDeleteVersionCommand_WhenGameRunning_CannotDelete()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.LaunchHandler = (_, _) => Task.FromResult(LaunchResult.Success(1234, TimeSpan.FromMilliseconds(5)));

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.True(context.ViewModel.IsGameRunning);
        Assert.False(context.ViewModel.RequestDeleteVersionCommand.CanExecute(null));
        Assert.False(context.ViewModel.ConfirmDeleteVersionCommand.CanExecute(null));
    }

    [Fact]
    public async Task ConfirmDeleteVersionCommand_WhenLastVersion_ShowsEmptyState()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.InstanceService.DeleteHandler = (_, versionId) =>
        {
            context.Launcher.Versions.RemoveAll(version => version.Id == versionId);
            return Task.FromResult(InstanceDeleteResult.Success(versionId));
        };

        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.RequestDeleteVersionCommand.Execute(null);
        await context.ViewModel.ConfirmDeleteVersionCommand.ExecuteAsync(null);

        Assert.Empty(context.ViewModel.Versions);
        Assert.Null(context.ViewModel.SelectedVersion);
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.False(context.ViewModel.HasPreflightInfo);
        Assert.Equal("已删除版本 1.20.1。", context.ViewModel.StatusMessage);
    }

    [Fact]
    public async Task ToggleModsPanelCommand_ListsModsAndCloses()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.InstanceService.Mods =
        [
            new ModFileInfo { FileName = "sodium.jar", DisplayName = "sodium", IsEnabled = true, SizeBytes = 2048 },
            new ModFileInfo { FileName = "lithium.jar.disabled", DisplayName = "lithium", IsEnabled = false, SizeBytes = 1024 }
        ];
        await context.ViewModel.OnNavigatedToAsync();

        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        Assert.True(context.ViewModel.IsModsPanelOpen);
        Assert.Equal("收起 mod 列表", context.ViewModel.ModsPanelButtonText);
        Assert.True(context.ViewModel.HasMods);
        Assert.False(context.ViewModel.ShowNoModsHint);
        Assert.Equal(2, context.ViewModel.Mods.Count);
        Assert.Equal("共 2 个 mod：1 个已启用，1 个已禁用。", context.ViewModel.ModsPanelSummary);
        var sodium = context.ViewModel.Mods[0];
        Assert.Equal("sodium", sodium.DisplayName);
        Assert.True(sodium.IsEnabled);
        Assert.Equal("禁用", sodium.ToggleButtonText);
        Assert.Contains("已启用", sodium.StatusLabel, StringComparison.Ordinal);
        Assert.Contains("2 KB", sodium.DetailLabel, StringComparison.Ordinal);
        var lithium = context.ViewModel.Mods[1];
        Assert.False(lithium.IsEnabled);
        Assert.Equal("启用", lithium.ToggleButtonText);
        Assert.Equal("已禁用", lithium.StatusLabel);
        Assert.Equal(1, context.InstanceService.ListModsCount);

        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsModsPanelOpen);
        Assert.Equal("管理 mod", context.ViewModel.ModsPanelButtonText);
        Assert.Empty(context.ViewModel.Mods);
        Assert.False(context.ViewModel.HasMods);
    }

    [Fact]
    public async Task ToggleModCommand_DisablesAndReEnablesModAndRefreshesCount()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.InstanceService.ModCount = 1;
        context.InstanceService.Mods =
        [
            new ModFileInfo { FileName = "sodium.jar", DisplayName = "sodium", IsEnabled = true, SizeBytes = 2048 }
        ];
        context.InstanceService.SetModHandler = (_, _, _, enabled) =>
        {
            context.InstanceService.Mods =
            [
                new ModFileInfo
                {
                    FileName = enabled ? "sodium.jar" : "sodium.jar.disabled",
                    DisplayName = "sodium",
                    IsEnabled = enabled,
                    SizeBytes = 2048
                }
            ];
            context.InstanceService.ModCount = enabled ? 1 : 0;
            return ModFileOperationResult.Success(enabled ? "sodium.jar" : "sodium.jar.disabled");
        };
        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        await context.ViewModel.Mods[0].ToggleCommand.ExecuteAsync(null);

        Assert.Equal(
            [(context.Settings.Settings.GameDirectory, "1.20.1", "sodium.jar", false)],
            context.InstanceService.SetModRequests);
        Assert.Single(context.ViewModel.Mods);
        Assert.False(context.ViewModel.Mods[0].IsEnabled);
        Assert.Equal("启用", context.ViewModel.Mods[0].ToggleButtonText);
        Assert.Equal("mods：无", context.ViewModel.SelectedVersionModsLabel);
        Assert.Equal("已禁用 mod sodium。", context.ViewModel.StatusMessage);
        Assert.False(context.ViewModel.StatusIsError);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已禁用 mod：sodium", StringComparison.Ordinal));

        await context.ViewModel.Mods[0].ToggleCommand.ExecuteAsync(null);

        Assert.Equal(
            [
                (context.Settings.Settings.GameDirectory, "1.20.1", "sodium.jar", false),
                (context.Settings.Settings.GameDirectory, "1.20.1", "sodium.jar.disabled", true)
            ],
            context.InstanceService.SetModRequests);
        Assert.True(context.ViewModel.Mods[0].IsEnabled);
        Assert.Equal("mods：1 个", context.ViewModel.SelectedVersionModsLabel);
        Assert.Equal("已启用 mod sodium。", context.ViewModel.StatusMessage);
    }

    [Fact]
    public async Task ToggleModCommand_WhenBackendFails_ShowsErrorAndKeepsList()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.InstanceService.Mods =
        [
            new ModFileInfo { FileName = "sodium.jar", DisplayName = "sodium", IsEnabled = true, SizeBytes = 2048 }
        ];
        context.InstanceService.SetModHandler = (_, _, _, _) =>
            ModFileOperationResult.Failure("目标文件已存在：sodium.jar.disabled。");
        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        await context.ViewModel.Mods[0].ToggleCommand.ExecuteAsync(null);

        Assert.True(context.ViewModel.HasModsPanelError);
        Assert.Contains("目标文件已存在", context.ViewModel.ModsPanelError, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("修改 mod 失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Single(context.ViewModel.Mods);
        Assert.True(context.ViewModel.Mods[0].IsEnabled);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("修改 mod 失败", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DeleteModCommand_RequiresInlineConfirmation_CancelsAndDeletes()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.InstanceService.ModCount = 2;
        context.InstanceService.Mods =
        [
            new ModFileInfo { FileName = "sodium.jar", DisplayName = "sodium", IsEnabled = true, SizeBytes = 2048 },
            new ModFileInfo { FileName = "lithium.jar", DisplayName = "lithium", IsEnabled = true, SizeBytes = 1024 }
        ];
        context.InstanceService.DeleteModHandler = (_, _, fileName) =>
        {
            context.InstanceService.Mods = context.InstanceService.Mods.Where(mod => mod.FileName != fileName).ToList();
            context.InstanceService.ModCount = context.InstanceService.Mods.Count;
            return ModFileOperationResult.Success(fileName);
        };
        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        await context.ViewModel.Mods[0].RequestDeleteCommand.ExecuteAsync(null);
        Assert.True(context.ViewModel.Mods[0].IsConfirmingDelete);
        Assert.False(context.ViewModel.Mods[1].IsConfirmingDelete);
        Assert.Empty(context.InstanceService.DeleteModRequests);

        context.ViewModel.Mods[0].CancelDeleteCommand.Execute(null);
        Assert.False(context.ViewModel.Mods[0].IsConfirmingDelete);

        await context.ViewModel.Mods[0].RequestDeleteCommand.ExecuteAsync(null);
        await context.ViewModel.Mods[0].ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.Equal(
            [(context.Settings.Settings.GameDirectory, "1.20.1", "sodium.jar")],
            context.InstanceService.DeleteModRequests);
        Assert.Single(context.ViewModel.Mods);
        Assert.Equal("lithium", context.ViewModel.Mods[0].DisplayName);
        Assert.Equal("mods：1 个", context.ViewModel.SelectedVersionModsLabel);
        Assert.Equal("已删除 mod sodium。", context.ViewModel.StatusMessage);
        Assert.False(context.ViewModel.StatusIsError);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已删除 mod：sodium", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ModCommands_WhenGameIsRunning_DoNotModifyFiles()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.InstanceService.Mods =
        [
            new ModFileInfo { FileName = "sodium.jar", DisplayName = "sodium", IsEnabled = true, SizeBytes = 2048 }
        ];
        context.Launcher.LaunchHandler = async (_, _) =>
        {
            await Task.Delay(20);
            return LaunchResult.Success(4242, TimeSpan.FromMilliseconds(10));
        };
        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.LaunchCommand.ExecuteAsync(null);
        Assert.True(context.ViewModel.IsGameRunning);
        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        await context.ViewModel.Mods[0].ToggleCommand.ExecuteAsync(null);
        Assert.Empty(context.InstanceService.SetModRequests);
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("暂不能修改 mod", context.ViewModel.StatusMessage, StringComparison.Ordinal);

        await context.ViewModel.Mods[0].RequestDeleteCommand.ExecuteAsync(null);
        await context.ViewModel.Mods[0].ConfirmDeleteCommand.ExecuteAsync(null);
        Assert.Empty(context.InstanceService.DeleteModRequests);
        Assert.False(context.ViewModel.Mods[0].IsConfirmingDelete);
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("暂不能删除 mod", context.ViewModel.StatusMessage, StringComparison.Ordinal);

        context.Launcher.LastProgress!.Report(
            new LaunchLogEntry(DateTimeOffset.Now, LaunchLogKind.GameExited, "游戏进程已退出（退出码 0）。", 0));
        await AsyncTest.WaitUntilAsync(() => !context.ViewModel.IsGameRunning, "游戏退出后恢复状态");
    }

    [Fact]
    public async Task OpenModsFolderCommand_CreatesMissingDirectoryAndOpensIt()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        var modsDir = Path.Combine(context.Settings.Settings.GameDirectory, "versions", "1.20.1", "mods");
        await context.ViewModel.OnNavigatedToAsync();

        context.ViewModel.OpenModsFolderCommand.Execute(null);

        Assert.True(Directory.Exists(modsDir));
        Assert.Equal([modsDir], context.Shell.OpenedDirectories);
    }

    [Fact]
    public async Task SwitchingVersion_ClosesModsPanel()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1"), TestData.Version("1.20.2")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.InstanceService.Mods =
        [
            new ModFileInfo { FileName = "sodium.jar", DisplayName = "sodium", IsEnabled = true, SizeBytes = 2048 }
        ];
        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);
        Assert.True(context.ViewModel.IsModsPanelOpen);
        Assert.NotEmpty(context.ViewModel.Mods);

        context.ViewModel.SelectedVersion = context.ViewModel.Versions.Single(version => version.Id == "1.20.2");

        Assert.False(context.ViewModel.IsModsPanelOpen);
        Assert.Empty(context.ViewModel.Mods);
        Assert.Equal("管理 mod", context.ViewModel.ModsPanelButtonText);
    }

    private sealed class HomeContext : IDisposable
    {
        public HomeContext()
        {
            Settings = new FakeSettingsService(LauncherSettings.CreateDefault(Path.Combine(Temp.Path, "game")));
            ViewModel = new HomePageViewModel(
                Launcher,
                InstallService,
                InstanceService,
                Shell,
                Java,
                Settings,
                Navigation,
                NullLogger<HomePageViewModel>.Instance);
        }

        public TempDirectory Temp { get; } = new();

        public FakeGameLauncher Launcher { get; } = new();

        public FakeGameInstallService InstallService { get; } = new();

        public FakeGameInstanceService InstanceService { get; } = new();

        public FakeExternalShell Shell { get; } = new();

        public FakeJavaRuntimeProvider Java { get; } = new();

        public FakeSettingsService Settings { get; }

        public NavigationService Navigation { get; } = new();

        public HomePageViewModel ViewModel { get; }

        public void Dispose() => Temp.Dispose();
    }
}
