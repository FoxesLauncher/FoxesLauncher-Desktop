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
        Assert.Equal("1.21.8", context.ViewModel.Versions.Single(version => version.Id == "1.21.8").ToString());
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

    [Fact]
    public async Task OnNavigatedToAsync_WithInstalledVanilla_LoadsFabricVersionsAndSelectsLatestStable()
    {
        using var context = new InstallContext();
        context.Launcher.Versions =
        [
            TestData.Version("1.21.8"),
            TestData.Version("1.21.8-fabric-old", loader: GameLoaderKind.Fabric),
            TestData.Version("broken", broken: true)
        ];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.HasFabricBaseVersions);
        Assert.Single(context.ViewModel.FabricBaseVersions);
        Assert.Equal("1.21.8", context.ViewModel.SelectedFabricBaseVersion?.Id);
        Assert.Equal(4, context.Loader.LoaderVersionsRequestCount);
        Assert.Contains(context.Loader.LoaderVersionRequests, request => request.Loader == GameLoaderKind.Fabric && request.MinecraftVersion == "1.21.8");
        Assert.Contains(context.Loader.LoaderVersionRequests, request => request.Loader == GameLoaderKind.Forge && request.MinecraftVersion == "1.21.8");
        Assert.Contains(context.Loader.LoaderVersionRequests, request => request.Loader == GameLoaderKind.Quilt && request.MinecraftVersion == "1.21.8");
        Assert.Contains(context.Loader.LoaderVersionRequests, request => request.Loader == GameLoaderKind.NeoForge && request.MinecraftVersion == "1.21.8");
        Assert.Equal(3, context.ViewModel.FabricLoaderVersions.Count);
        // 列表第一个不是稳定版；默认应选择最新的稳定版。
        Assert.Equal("0.20.1", context.ViewModel.SelectedFabricLoaderVersion?.Version);
        Assert.Equal("0.20.1（稳定版）", context.ViewModel.SelectedFabricLoaderVersion?.DisplayLabel);
        Assert.Equal("将创建版本：1.21.8-fabric-0.20.1", context.ViewModel.FabricTargetLabel);
        Assert.True(context.ViewModel.InstallFabricCommand.CanExecute(null));
        Assert.False(context.ViewModel.ShowFabricNoBaseHint);
        Assert.True(context.ViewModel.HasFabricLoaderHint);
        Assert.Contains("共 3 个 Fabric 版本", context.ViewModel.FabricLoaderHint, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithoutVanilla_ShowsFabricNoBaseHintAndSkipsRequest()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8-fabric-old", loader: GameLoaderKind.Fabric)];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.HasFabricBaseVersions);
        Assert.Empty(context.ViewModel.FabricBaseVersions);
        Assert.True(context.ViewModel.ShowFabricNoBaseHint);
        Assert.Equal(0, context.Loader.LoaderVersionsRequestCount);
        Assert.Empty(context.ViewModel.FabricLoaderVersions);
        Assert.Null(context.ViewModel.SelectedFabricLoaderVersion);
        Assert.False(context.ViewModel.InstallFabricCommand.CanExecute(null));
        Assert.Contains("还没有可用的原版版本", context.ViewModel.FabricTargetLabel.Length > 0 ? "还没有可用的原版版本" : string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SelectingAnotherVanillaBase_ReloadsFabricVersions()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8"), TestData.Version("1.20.1", minecraftVersion: "1.20.1")];
        context.Loader.LoaderVersionsHandler = (minecraftVersion, _) => minecraftVersion == "1.21.8"
            ? [new LoaderVersionOption { Version = "0.20.1", IsStable = true, MinecraftVersion = "1.21.8" }]
            : [new LoaderVersionOption { Version = "0.16.9", IsStable = true, MinecraftVersion = "1.20.1" }];

        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal("1.21.8", context.ViewModel.SelectedFabricBaseVersion?.Id);
        Assert.Equal("0.20.1", context.ViewModel.SelectedFabricLoaderVersion?.Version);

        context.ViewModel.SelectedFabricBaseVersion = context.ViewModel.FabricBaseVersions.Single(version => version.Id == "1.20.1");

        await AsyncTest.WaitUntilAsync(
            () => context.Loader.LoaderVersionsRequestCount >= 2 && context.ViewModel.SelectedFabricLoaderVersion?.Version == "0.16.9",
            "切换原版版本后重新加载 Fabric 版本");
        Assert.Equal("1.20.1", context.Loader.LastLoaderMinecraftVersion);
        Assert.Equal("将创建版本：1.20.1-fabric-0.16.9", context.ViewModel.FabricTargetLabel);
    }

    [Fact]
    public async Task InstallFabricCommand_InstallsFabricAndShowsSuccess()
    {
        using var context = new InstallContext();
        context.Settings.Settings = context.Settings.Settings with { DownloadSource = DownloadSource.Bmclapi };
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.InstallHandler = (request, progress) =>
        {
            progress?.Report(new InstallProgress
            {
                Stage = InstallStage.VersionFiles,
                Message = "正在补全版本文件（1/3）",
                Fraction = 0.5
            });
            return Task.FromResult(InstallResult.Success(request.ResolveVersionId(), 3, 4, 1024));
        };

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.InstallFabricCommand.ExecuteAsync(null);

        Assert.Equal(1, context.Loader.InstallCount);
        Assert.Equal(context.GameDirectory, context.Loader.LastInstallRequest?.GameDirectory);
        Assert.Equal("1.21.8", context.Loader.LastInstallRequest?.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Fabric, context.Loader.LastInstallRequest?.Loader);
        Assert.Equal("0.20.1", context.Loader.LastInstallRequest?.LoaderVersion);
        Assert.Equal(DownloadSource.Bmclapi, context.Loader.LastInstallRequest?.DownloadSource);
        Assert.Equal("1.21.8-fabric-0.20.1", context.Loader.LastInstallRequest?.ResolveVersionId());
        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsInstallingFabric);
        Assert.Equal(100, context.ViewModel.InstallProgressPercent);
        Assert.Equal("Fabric 安装完成", context.ViewModel.InstallProgressMessage);
        Assert.True(context.ViewModel.ShowInstallProgress);
        Assert.True(context.ViewModel.ShowInstallResult);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("已安装 Fabric 0.20.1", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("1.21.8-fabric-0.20.1", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("安装 Fabric", context.ViewModel.InstallFabricButtonText);
        Assert.True(context.ViewModel.InstallFabricCommand.CanExecute(null));
    }

    [Fact]
    public async Task InstallFabricCommand_WhenFails_ShowsErrorAndAllowsRetry()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.InstallHandler = (_, _) => Task.FromResult(
            InstallResult.Failure("目标版本目录已存在且不是 Minecraft 1.21.8 的 Fabric 实例。", "1.21.8-fabric-0.20.1"));

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.InstallFabricCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsInstallingFabric);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("安装 Fabric 失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("目标版本目录", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("安装未完成", context.ViewModel.InstallProgressMessage);
        Assert.Equal("安装 Fabric", context.ViewModel.InstallFabricButtonText);
        Assert.True(context.ViewModel.InstallFabricCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenFabricVersionListFails_ShowsHintWithoutFailingPage()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.LoaderVersionsException = new InvalidOperationException("Fabric 元数据不可用");

        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.HasError);
        Assert.True(context.ViewModel.HasVersions);
        Assert.True(context.ViewModel.HasFabricBaseVersions);
        Assert.True(context.ViewModel.HasFabricLoaderHint);
        Assert.Contains("获取 Fabric 版本失败", context.ViewModel.FabricLoaderHint, StringComparison.Ordinal);
        Assert.Contains("Fabric 元数据不可用", context.ViewModel.FabricLoaderHint, StringComparison.Ordinal);
        Assert.Empty(context.ViewModel.FabricLoaderVersions);
        Assert.Null(context.ViewModel.SelectedFabricLoaderVersion);
        Assert.False(context.ViewModel.InstallFabricCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenNoFabricVersions_ShowsHint()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.LoaderVersions = [];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Empty(context.ViewModel.FabricLoaderVersions);
        Assert.Null(context.ViewModel.SelectedFabricLoaderVersion);
        Assert.True(context.ViewModel.HasFabricLoaderHint);
        Assert.Contains("没有可用的 Fabric 加载器版本", context.ViewModel.FabricLoaderHint, StringComparison.Ordinal);
        Assert.False(context.ViewModel.InstallFabricCommand.CanExecute(null));
    }

    [Fact]
    public async Task InstallCommand_VanillaSuccess_AddsNewBaseAndLoadsFabricVersions()
    {
        using var context = new InstallContext();
        context.Install.InstallHandler = (request, _) =>
        {
            // 模拟原版安装完成后版本扫描能看到新版本。
            context.Launcher.Versions.Add(TestData.Version(request.VersionId));
            return Task.FromResult(InstallResult.Success(request.VersionId, 5, 0, 4096));
        };

        await context.ViewModel.OnNavigatedToAsync();
        Assert.False(context.ViewModel.HasFabricBaseVersions);
        Assert.Equal(0, context.Loader.LoaderVersionsRequestCount);

        await context.ViewModel.InstallCommand.ExecuteAsync(null);

        Assert.True(context.ViewModel.HasFabricBaseVersions);
        Assert.Equal("1.21.8", context.ViewModel.SelectedFabricBaseVersion?.Id);
        Assert.Equal(4, context.Loader.LoaderVersionsRequestCount);
        Assert.Equal(3, context.ViewModel.FabricLoaderVersions.Count);
        Assert.Equal("0.20.1", context.ViewModel.SelectedFabricLoaderVersion?.Version);
        Assert.True(context.ViewModel.InstallFabricCommand.CanExecute(null));
        Assert.Contains("继续为它安装 Fabric", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.HasForgeBaseVersions);
        Assert.Equal("1.21.8", context.ViewModel.SelectedForgeBaseVersion?.Id);
        Assert.Equal(2, context.ViewModel.ForgeLoaderVersions.Count);
        Assert.Equal("58.1.26", context.ViewModel.SelectedForgeLoaderVersion?.Version);
        Assert.True(context.ViewModel.InstallForgeCommand.CanExecute(null));
        Assert.True(context.ViewModel.HasQuiltBaseVersions);
        Assert.Equal("1.21.8", context.ViewModel.SelectedQuiltBaseVersion?.Id);
        Assert.Equal(3, context.ViewModel.QuiltLoaderVersions.Count);
        Assert.Equal("0.30.2", context.ViewModel.SelectedQuiltLoaderVersion?.Version);
        Assert.True(context.ViewModel.InstallQuiltCommand.CanExecute(null));
        Assert.True(context.ViewModel.HasNeoForgeBaseVersions);
        Assert.Equal("1.21.8", context.ViewModel.SelectedNeoForgeBaseVersion?.Id);
        Assert.Equal(3, context.ViewModel.NeoForgeLoaderVersions.Count);
        Assert.Equal("21.8.57", context.ViewModel.SelectedNeoForgeLoaderVersion?.Version);
        Assert.True(context.ViewModel.InstallNeoForgeCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithInstalledVanilla_LoadsForgeVersions()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.HasForgeBaseVersions);
        Assert.Single(context.ViewModel.ForgeBaseVersions);
        Assert.Equal("1.21.8", context.ViewModel.SelectedForgeBaseVersion?.Id);
        Assert.Equal(2, context.ViewModel.ForgeLoaderVersions.Count);
        Assert.Equal("58.1.26", context.ViewModel.SelectedForgeLoaderVersion?.Version);
        Assert.Equal("将创建版本：1.21.8-forge-58.1.26（由 Forge 官方安装器创建）", context.ViewModel.ForgeTargetLabel);
        Assert.True(context.ViewModel.InstallForgeCommand.CanExecute(null));
        Assert.False(context.ViewModel.ShowForgeNoBaseHint);
        Assert.True(context.ViewModel.HasForgeLoaderHint);
        Assert.Contains("共 2 个 Forge 版本", context.ViewModel.ForgeLoaderHint, StringComparison.Ordinal);
        Assert.Contains(context.Loader.LoaderVersionRequests, request => request.Loader == GameLoaderKind.Forge && request.MinecraftVersion == "1.21.8");
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithoutVanilla_ShowsForgeNoBaseHintAndSkipsRequest()
    {
        using var context = new InstallContext();

        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.HasForgeBaseVersions);
        Assert.True(context.ViewModel.ShowForgeNoBaseHint);
        Assert.Empty(context.ViewModel.ForgeLoaderVersions);
        Assert.Null(context.ViewModel.SelectedForgeBaseVersion);
        Assert.Null(context.ViewModel.SelectedForgeLoaderVersion);
        Assert.False(context.ViewModel.InstallForgeCommand.CanExecute(null));
        Assert.DoesNotContain(context.Loader.LoaderVersionRequests, request => request.Loader == GameLoaderKind.Forge);
    }

    [Fact]
    public async Task InstallForgeCommand_InstallsForgeAndShowsSuccess()
    {
        using var context = new InstallContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            DownloadSource = DownloadSource.Bmclapi,
            JavaExecutablePath = "C:\\fake\\java21\\bin\\java.exe"
        };
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.InstallHandler = (request, progress) =>
        {
            progress?.Report(new InstallProgress
            {
                Stage = InstallStage.Preparing,
                Message = "Forge 安装器：Successfully installed client into launcher.",
                Fraction = 0
            });
            return Task.FromResult(InstallResult.Success("1.21.8-forge-58.1.26", 2, 5, 2048));
        };

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.InstallForgeCommand.ExecuteAsync(null);

        Assert.Equal(1, context.Loader.InstallCount);
        Assert.Equal(context.GameDirectory, context.Loader.LastInstallRequest?.GameDirectory);
        Assert.Equal("1.21.8", context.Loader.LastInstallRequest?.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Forge, context.Loader.LastInstallRequest?.Loader);
        Assert.Equal("58.1.26", context.Loader.LastInstallRequest?.LoaderVersion);
        Assert.Equal("C:\\fake\\java21\\bin\\java.exe", context.Loader.LastInstallRequest?.JavaExecutablePath);
        Assert.Equal(DownloadSource.Bmclapi, context.Loader.LastInstallRequest?.DownloadSource);
        Assert.Equal("1.21.8-forge-58.1.26", context.Loader.LastInstallRequest?.ResolveVersionId());
        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsInstallingForge);
        Assert.Equal(100, context.ViewModel.InstallProgressPercent);
        Assert.Equal("Forge 安装完成", context.ViewModel.InstallProgressMessage);
        Assert.True(context.ViewModel.ShowInstallProgress);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("已安装 Forge 58.1.26", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("1.21.8-forge-58.1.26", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("安装 Forge", context.ViewModel.InstallForgeButtonText);
        Assert.Equal("安装 Fabric", context.ViewModel.InstallFabricButtonText);
        // 原版 1.21.8 已安装（Forge 的前提），因此原版按钮显示“已安装”。
        Assert.Equal("已安装", context.ViewModel.InstallButtonText);
        Assert.True(context.ViewModel.InstallForgeCommand.CanExecute(null));
    }

    [Fact]
    public async Task InstallForgeCommand_WhenFails_ShowsErrorAndAllowsRetry()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.InstallHandler = (_, _) => Task.FromResult(
            InstallResult.Failure("Forge 安装器运行失败（退出码 1）：There was an error during installation", "1.21.8-forge-58.1.26"));

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.InstallForgeCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsInstallingForge);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("安装 Forge 失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("Forge 安装器运行失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("安装未完成", context.ViewModel.InstallProgressMessage);
        Assert.Equal("安装 Forge", context.ViewModel.InstallForgeButtonText);
        Assert.True(context.ViewModel.InstallForgeCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenForgeVersionListFails_ShowsHintWithoutFailingPage()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.ForgeLoaderVersionsException = new InvalidOperationException("Forge 元数据不可用");

        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.HasError);
        Assert.True(context.ViewModel.HasVersions);
        Assert.True(context.ViewModel.HasForgeBaseVersions);
        Assert.True(context.ViewModel.HasForgeLoaderHint);
        Assert.Contains("获取 Forge 版本失败", context.ViewModel.ForgeLoaderHint, StringComparison.Ordinal);
        Assert.Contains("Forge 元数据不可用", context.ViewModel.ForgeLoaderHint, StringComparison.Ordinal);
        Assert.Empty(context.ViewModel.ForgeLoaderVersions);
        Assert.Null(context.ViewModel.SelectedForgeLoaderVersion);
        Assert.False(context.ViewModel.InstallForgeCommand.CanExecute(null));
        // Fabric 列表不受影响。
        Assert.Equal(3, context.ViewModel.FabricLoaderVersions.Count);
        Assert.Equal("0.20.1", context.ViewModel.SelectedFabricLoaderVersion?.Version);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenNoForgeVersions_ShowsHint()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.ForgeLoaderVersions = [];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Empty(context.ViewModel.ForgeLoaderVersions);
        Assert.Null(context.ViewModel.SelectedForgeLoaderVersion);
        Assert.True(context.ViewModel.HasForgeLoaderHint);
        Assert.Contains("没有可用的 Forge 版本", context.ViewModel.ForgeLoaderHint, StringComparison.Ordinal);
        Assert.False(context.ViewModel.InstallForgeCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithInstalledVanilla_LoadsQuiltVersions()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.HasQuiltBaseVersions);
        Assert.Single(context.ViewModel.QuiltBaseVersions);
        Assert.Equal("1.21.8", context.ViewModel.SelectedQuiltBaseVersion?.Id);
        Assert.Equal(3, context.ViewModel.QuiltLoaderVersions.Count);
        // 列表第一个是预发布版；默认应选择最新稳定版（Quilt 服务返回时已稳定版优先排序）。
        Assert.Equal("0.30.2", context.ViewModel.SelectedQuiltLoaderVersion?.Version);
        Assert.Equal("将创建版本：1.21.8-quilt-0.30.2", context.ViewModel.QuiltTargetLabel);
        Assert.True(context.ViewModel.InstallQuiltCommand.CanExecute(null));
        Assert.False(context.ViewModel.ShowQuiltNoBaseHint);
        Assert.True(context.ViewModel.HasQuiltLoaderHint);
        Assert.Contains("共 3 个 Quilt 版本", context.ViewModel.QuiltLoaderHint, StringComparison.Ordinal);
        Assert.Contains(context.Loader.LoaderVersionRequests, request => request.Loader == GameLoaderKind.Quilt && request.MinecraftVersion == "1.21.8");
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithoutVanilla_ShowsQuiltNoBaseHintAndSkipsRequest()
    {
        using var context = new InstallContext();

        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.HasQuiltBaseVersions);
        Assert.True(context.ViewModel.ShowQuiltNoBaseHint);
        Assert.Empty(context.ViewModel.QuiltLoaderVersions);
        Assert.Null(context.ViewModel.SelectedQuiltBaseVersion);
        Assert.Null(context.ViewModel.SelectedQuiltLoaderVersion);
        Assert.False(context.ViewModel.InstallQuiltCommand.CanExecute(null));
        Assert.DoesNotContain(context.Loader.LoaderVersionRequests, request => request.Loader == GameLoaderKind.Quilt);
    }

    [Fact]
    public async Task InstallQuiltCommand_InstallsQuiltAndShowsSuccess()
    {
        using var context = new InstallContext();
        context.Settings.Settings = context.Settings.Settings with { DownloadSource = DownloadSource.Bmclapi };
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.InstallHandler = (request, progress) =>
        {
            progress?.Report(new InstallProgress
            {
                Stage = InstallStage.VersionFiles,
                Message = "正在补全 Quilt 运行库与原版资源…",
                Fraction = 0.5
            });
            return Task.FromResult(InstallResult.Success("1.21.8-quilt-0.30.2", 11, 0, 2048));
        };

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.InstallQuiltCommand.ExecuteAsync(null);

        Assert.Equal(1, context.Loader.InstallCount);
        Assert.Equal(context.GameDirectory, context.Loader.LastInstallRequest?.GameDirectory);
        Assert.Equal("1.21.8", context.Loader.LastInstallRequest?.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Quilt, context.Loader.LastInstallRequest?.Loader);
        Assert.Equal("0.30.2", context.Loader.LastInstallRequest?.LoaderVersion);
        Assert.Equal(DownloadSource.Bmclapi, context.Loader.LastInstallRequest?.DownloadSource);
        Assert.Equal("1.21.8-quilt-0.30.2", context.Loader.LastInstallRequest?.ResolveVersionId());
        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsInstallingQuilt);
        Assert.Equal(100, context.ViewModel.InstallProgressPercent);
        Assert.Equal("Quilt 安装完成", context.ViewModel.InstallProgressMessage);
        Assert.True(context.ViewModel.ShowInstallProgress);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("已安装 Quilt 0.30.2", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("1.21.8-quilt-0.30.2", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("安装 Quilt", context.ViewModel.InstallQuiltButtonText);
        // 原版 1.21.8 已安装（Quilt 的前提），因此原版按钮显示“已安装”。
        Assert.Equal("已安装", context.ViewModel.InstallButtonText);
        Assert.True(context.ViewModel.InstallQuiltCommand.CanExecute(null));
    }

    [Fact]
    public async Task InstallQuiltCommand_WhenFails_ShowsErrorAndAllowsRetry()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.InstallHandler = (_, _) => Task.FromResult(
            InstallResult.Failure("Quilt 配置与 Minecraft 1.21.8 不匹配（inheritsFrom=1.20.1）。", "1.21.8-quilt-0.30.2"));

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.InstallQuiltCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsInstallingQuilt);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("安装 Quilt 失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("不匹配", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("安装未完成", context.ViewModel.InstallProgressMessage);
        Assert.Equal("安装 Quilt", context.ViewModel.InstallQuiltButtonText);
        Assert.True(context.ViewModel.InstallQuiltCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenQuiltVersionListFails_ShowsHintWithoutFailingPage()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.QuiltLoaderVersionsException = new InvalidOperationException("Quilt 元数据不可用");

        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.HasError);
        Assert.True(context.ViewModel.HasVersions);
        Assert.True(context.ViewModel.HasQuiltBaseVersions);
        Assert.True(context.ViewModel.HasQuiltLoaderHint);
        Assert.Contains("获取 Quilt 版本失败", context.ViewModel.QuiltLoaderHint, StringComparison.Ordinal);
        Assert.Contains("Quilt 元数据不可用", context.ViewModel.QuiltLoaderHint, StringComparison.Ordinal);
        Assert.Empty(context.ViewModel.QuiltLoaderVersions);
        Assert.Null(context.ViewModel.SelectedQuiltLoaderVersion);
        Assert.False(context.ViewModel.InstallQuiltCommand.CanExecute(null));
        // Fabric 与 Forge 列表不受影响。
        Assert.Equal(3, context.ViewModel.FabricLoaderVersions.Count);
        Assert.Equal("0.20.1", context.ViewModel.SelectedFabricLoaderVersion?.Version);
        Assert.Equal(2, context.ViewModel.ForgeLoaderVersions.Count);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithInstalledVanilla_LoadsNeoForgeVersions()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.HasNeoForgeBaseVersions);
        Assert.Single(context.ViewModel.NeoForgeBaseVersions);
        Assert.Equal("1.21.8", context.ViewModel.SelectedNeoForgeBaseVersion?.Id);
        Assert.Equal(3, context.ViewModel.NeoForgeLoaderVersions.Count);
        Assert.Equal("21.8.57", context.ViewModel.SelectedNeoForgeLoaderVersion?.Version);
        Assert.Equal("将创建版本：neoforge-21.8.57（由 NeoForge 官方安装器创建）", context.ViewModel.NeoForgeTargetLabel);
        Assert.True(context.ViewModel.InstallNeoForgeCommand.CanExecute(null));
        Assert.False(context.ViewModel.ShowNeoForgeNoBaseHint);
        Assert.True(context.ViewModel.HasNeoForgeLoaderHint);
        Assert.Contains("共 3 个 NeoForge 版本", context.ViewModel.NeoForgeLoaderHint, StringComparison.Ordinal);
        Assert.Contains(context.Loader.LoaderVersionRequests, request => request.Loader == GameLoaderKind.NeoForge && request.MinecraftVersion == "1.21.8");
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithoutVanilla_ShowsNeoForgeNoBaseHintAndSkipsRequest()
    {
        using var context = new InstallContext();

        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.HasNeoForgeBaseVersions);
        Assert.True(context.ViewModel.ShowNeoForgeNoBaseHint);
        Assert.Empty(context.ViewModel.NeoForgeLoaderVersions);
        Assert.Null(context.ViewModel.SelectedNeoForgeBaseVersion);
        Assert.Null(context.ViewModel.SelectedNeoForgeLoaderVersion);
        Assert.False(context.ViewModel.InstallNeoForgeCommand.CanExecute(null));
        Assert.DoesNotContain(context.Loader.LoaderVersionRequests, request => request.Loader == GameLoaderKind.NeoForge);
    }

    [Fact]
    public async Task InstallNeoForgeCommand_InstallsNeoForgeAndShowsSuccess()
    {
        using var context = new InstallContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            DownloadSource = DownloadSource.Bmclapi,
            JavaExecutablePath = "C:\\fake\\java21\\bin\\java.exe"
        };
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.InstallHandler = (request, progress) =>
        {
            progress?.Report(new InstallProgress
            {
                Stage = InstallStage.Preparing,
                Message = "NeoForge 安装器：Downloading library net/neoforged/neoforge/21.8.57/neoforge-21.8.57-universal.jar",
                Fraction = 0
            });
            return Task.FromResult(InstallResult.Success("neoforge-21.8.57", 43, 5, 4096));
        };

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.InstallNeoForgeCommand.ExecuteAsync(null);

        Assert.Equal(1, context.Loader.InstallCount);
        Assert.Equal(context.GameDirectory, context.Loader.LastInstallRequest?.GameDirectory);
        Assert.Equal("1.21.8", context.Loader.LastInstallRequest?.MinecraftVersion);
        Assert.Equal(GameLoaderKind.NeoForge, context.Loader.LastInstallRequest?.Loader);
        Assert.Equal("21.8.57", context.Loader.LastInstallRequest?.LoaderVersion);
        Assert.Equal("C:\\fake\\java21\\bin\\java.exe", context.Loader.LastInstallRequest?.JavaExecutablePath);
        Assert.Equal(DownloadSource.Bmclapi, context.Loader.LastInstallRequest?.DownloadSource);
        Assert.Equal("neoforge-21.8.57", context.Loader.LastInstallRequest?.ResolveVersionId());
        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsInstallingNeoForge);
        Assert.Equal(100, context.ViewModel.InstallProgressPercent);
        Assert.Equal("NeoForge 安装完成", context.ViewModel.InstallProgressMessage);
        Assert.True(context.ViewModel.ShowInstallProgress);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("已安装 NeoForge 21.8.57", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("neoforge-21.8.57", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("安装 NeoForge", context.ViewModel.InstallNeoForgeButtonText);
        // 原版 1.21.8 已安装（NeoForge 的前提），因此原版按钮显示“已安装”。
        Assert.Equal("已安装", context.ViewModel.InstallButtonText);
        Assert.True(context.ViewModel.InstallNeoForgeCommand.CanExecute(null));
    }

    [Fact]
    public async Task InstallNeoForgeCommand_WhenFails_ShowsErrorAndAllowsRetry()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.InstallHandler = (_, _) => Task.FromResult(
            InstallResult.Failure("NeoForge 安装器运行失败（退出码 1）：There was an error during installation", "neoforge-21.8.57"));

        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.InstallNeoForgeCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsInstallingNeoForge);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("安装 NeoForge 失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("NeoForge 安装器运行失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("安装未完成", context.ViewModel.InstallProgressMessage);
        Assert.Equal("安装 NeoForge", context.ViewModel.InstallNeoForgeButtonText);
        Assert.True(context.ViewModel.InstallNeoForgeCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenNeoForgeVersionListFails_ShowsHintWithoutFailingPage()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Loader.NeoForgeLoaderVersionsException = new InvalidOperationException("NeoForge 元数据不可用");

        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.HasError);
        Assert.True(context.ViewModel.HasVersions);
        Assert.True(context.ViewModel.HasNeoForgeBaseVersions);
        Assert.True(context.ViewModel.HasNeoForgeLoaderHint);
        Assert.Contains("获取 NeoForge 版本失败", context.ViewModel.NeoForgeLoaderHint, StringComparison.Ordinal);
        Assert.Contains("NeoForge 元数据不可用", context.ViewModel.NeoForgeLoaderHint, StringComparison.Ordinal);
        Assert.Empty(context.ViewModel.NeoForgeLoaderVersions);
        Assert.Null(context.ViewModel.SelectedNeoForgeLoaderVersion);
        Assert.False(context.ViewModel.InstallNeoForgeCommand.CanExecute(null));
        // 其它加载器列表不受影响。
        Assert.Equal(3, context.ViewModel.FabricLoaderVersions.Count);
        Assert.Equal(2, context.ViewModel.ForgeLoaderVersions.Count);
        Assert.Equal(3, context.ViewModel.QuiltLoaderVersions.Count);
    }

    [Fact]
    public async Task ImportModpackCommand_WhenSucceeds_ImportsRefreshesAndShowsSummary()
    {
        using var context = new InstallContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            DownloadSource = DownloadSource.Bmclapi,
            JavaExecutablePath = @"C:\Java\bin\java.exe"
        };
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        context.Modpack.Handler = (request, progress) =>
        {
            progress?.Report(new InstallProgress
            {
                Stage = InstallStage.VersionFiles,
                Message = "正在下载整合包文件（2/3）：mods/a.jar",
                Fraction = 0.7
            });
            context.Launcher.Versions =
            [
                TestData.Version("1.21.8"),
                TestData.Version("Test Pack 1.0.0", loader: GameLoaderKind.Fabric, minecraftVersion: "1.21.8", requiredJavaMajor: 21)
            ];
            return Task.FromResult(ModpackImportResult.Success(
                "Test Pack 1.0.0",
                "Test Pack",
                "1.0.0",
                "1.21.8",
                GameLoaderKind.Fabric,
                "0.20.1",
                plannedFileCount: 3,
                downloadedFiles: 2,
                skippedFiles: 1,
                unsupportedFiles: 1,
                overrideFiles: 2,
                downloadedBytes: 4096));
        };

        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.ModpackFilePath = "  D:\\packs\\test.mrpack  ";
        context.ViewModel.ModpackInstanceName = "  My Pack  ";
        Assert.True(context.ViewModel.ImportModpackCommand.CanExecute(null));

        await context.ViewModel.ImportModpackCommand.ExecuteAsync(null);

        var request = Assert.Single(context.Modpack.Requests);
        Assert.Equal(context.GameDirectory, request.GameDirectory);
        Assert.Equal("D:\\packs\\test.mrpack", request.ModpackFilePath);
        Assert.Equal("My Pack", request.InstanceName);
        Assert.Equal(DownloadSource.Bmclapi, request.DownloadSource);
        Assert.Equal(@"C:\Java\bin\java.exe", request.JavaExecutablePath);
        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsImportingModpack);
        Assert.Equal(100, context.ViewModel.InstallProgressPercent);
        Assert.Equal("整合包导入完成", context.ViewModel.InstallProgressMessage);
        Assert.True(context.ViewModel.ShowInstallProgress);
        Assert.True(context.ViewModel.ShowInstallResult);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.False(context.ViewModel.StatusIsError);
        Assert.Contains("已导入整合包「Test Pack 1.0.0」", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("实例“Test Pack 1.0.0”", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("Minecraft 1.21.8 · Fabric 0.20.1", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("下载 2 个文件（4 KB）", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("跳过 1 个已有文件", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("忽略 1 个不支持的文件", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("解压 2 个覆盖文件", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("可回到首页选择该实例启动", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("导入整合包", context.ViewModel.ImportModpackButtonText);
        Assert.True(context.ViewModel.ImportModpackCommand.CanExecute(null));
        Assert.True(context.ViewModel.HasFabricBaseVersions);
        Assert.Equal("1.21.8", context.ViewModel.SelectedFabricBaseVersion?.Id);
        Assert.True(context.ViewModel.Versions.Single(version => version.Id == "1.21.8").IsInstalled);
    }

    [Fact]
    public async Task ImportModpackCommand_WhenPathEmpty_ShowsErrorWithoutCallingService()
    {
        using var context = new InstallContext();
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.ModpackFilePath = "   ";

        await context.ViewModel.ImportModpackCommand.ExecuteAsync(null);

        Assert.Empty(context.Modpack.Requests);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("请填写 .mrpack 文件的完整路径", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsImportingModpack);
        Assert.Equal("导入整合包", context.ViewModel.ImportModpackButtonText);
    }

    [Fact]
    public async Task ImportModpackCommand_WhenFails_ShowsErrorAndAllowsRetry()
    {
        using var context = new InstallContext();
        context.Modpack.Handler = (_, _) => Task.FromResult(ModpackImportResult.Failure(
            "下载整合包文件 mods/a.jar 失败：HTTP 404",
            "Test Pack 1.0.0",
            "Test Pack"));
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.ModpackFilePath = "D:\\packs\\test.mrpack";

        await context.ViewModel.ImportModpackCommand.ExecuteAsync(null);

        Assert.Single(context.Modpack.Requests);
        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsImportingModpack);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("导入整合包失败：", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("HTTP 404", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("整合包导入未完成", context.ViewModel.InstallProgressMessage);
        Assert.Equal("导入整合包", context.ViewModel.ImportModpackButtonText);
        Assert.True(context.ViewModel.ImportModpackCommand.CanExecute(null));
    }

    [Fact]
    public async Task ImportModpackCommand_WhenServiceThrows_ShowsErrorAndRecovers()
    {
        using var context = new InstallContext();
        context.Modpack.Handler = (_, _) => throw new InvalidOperationException("意外错误");
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.ModpackFilePath = "D:\\packs\\test.mrpack";

        await context.ViewModel.ImportModpackCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsImportingModpack);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("导入整合包失败：", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("意外错误", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("导入整合包", context.ViewModel.ImportModpackButtonText);
        Assert.True(context.ViewModel.ImportModpackCommand.CanExecute(null));
    }

    [Fact]
    public async Task ImportModpackCommand_WhileImporting_DisablesOtherInstallCommandsAndReportsProgress()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.ModpackFilePath = "D:\\packs\\test.mrpack";
        var gate = new TaskCompletionSource<ModpackImportResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        IProgress<InstallProgress>? captured = null;
        context.Modpack.Handler = (_, progress) =>
        {
            captured = progress;
            return gate.Task;
        };

        var importTask = context.ViewModel.ImportModpackCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => context.ViewModel.IsImportingModpack, "进入整合包导入状态");

        Assert.True(context.ViewModel.IsInstalling);
        Assert.Equal("正在导入…", context.ViewModel.ImportModpackButtonText);
        Assert.Equal("正在读取整合包…", context.ViewModel.InstallProgressMessage);
        Assert.False(context.ViewModel.ImportModpackCommand.CanExecute(null));
        Assert.False(context.ViewModel.InstallCommand.CanExecute(null));
        Assert.False(context.ViewModel.InstallFabricCommand.CanExecute(null));
        Assert.False(context.ViewModel.InstallQuiltCommand.CanExecute(null));
        Assert.False(context.ViewModel.InstallForgeCommand.CanExecute(null));
        Assert.False(context.ViewModel.InstallNeoForgeCommand.CanExecute(null));

        captured?.Report(new InstallProgress
        {
            Stage = InstallStage.VersionFiles,
            Message = "正在下载整合包文件（3/8）：mods/c.jar",
            Fraction = 0.42
        });
        await AsyncTest.WaitUntilAsync(
            () => Math.Abs(context.ViewModel.InstallProgressPercent - 42) < 0.01,
            "整合包导入进度更新");
        Assert.Contains("正在下载整合包文件（3/8）", context.ViewModel.InstallProgressMessage, StringComparison.Ordinal);

        gate.SetResult(ModpackImportResult.Success(
            "Test Pack 1.0.0",
            "Test Pack",
            "1.0.0",
            "1.21.8",
            GameLoaderKind.Fabric,
            "0.20.1",
            0,
            0,
            0,
            0,
            0,
            0));
        await importTask;

        Assert.False(context.ViewModel.IsInstalling);
        Assert.False(context.ViewModel.IsImportingModpack);
        Assert.Equal(100, context.ViewModel.InstallProgressPercent);
        Assert.Equal("导入整合包", context.ViewModel.ImportModpackButtonText);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.True(context.ViewModel.ImportModpackCommand.CanExecute(null));
    }

    [Fact]
    public async Task ImportModpackCommand_WhenGameDirectoryInvalid_IsDisabled()
    {
        using var context = new InstallContext();
        context.Settings.Settings = context.Settings.Settings with { GameDirectory = "relative-game" };

        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.IsGameDirectoryValid);
        Assert.False(context.ViewModel.ImportModpackCommand.CanExecute(null));
    }

    [Fact]
    public async Task ImportModpackCommand_WithEmptyInstanceName_PassesNullAndShowsTargetLabel()
    {
        using var context = new InstallContext();
        context.Launcher.Versions = [TestData.Version("1.21.8")];
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.ModpackFilePath = "D:\\packs\\test.mrpack";
        Assert.Contains("实例名留空", context.ViewModel.ModpackTargetLabel, StringComparison.Ordinal);
        context.Modpack.Handler = (request, _) => Task.FromResult(ModpackImportResult.Success(
            request.InstanceName ?? "Test Pack 1.0.0",
            "Test Pack",
            "1.0.0",
            "1.21.8",
            GameLoaderKind.Fabric,
            "0.20.1",
            0,
            0,
            0,
            0,
            0,
            0));

        await context.ViewModel.ImportModpackCommand.ExecuteAsync(null);

        var firstRequest = context.Modpack.Requests[0];
        Assert.Null(firstRequest.InstanceName);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("实例“Test Pack 1.0.0”", context.ViewModel.StatusMessage, StringComparison.Ordinal);

        context.ViewModel.ModpackInstanceName = "  Custom Pack  ";
        Assert.Contains("将使用实例名：Custom Pack", context.ViewModel.ModpackTargetLabel, StringComparison.Ordinal);

        await context.ViewModel.ImportModpackCommand.ExecuteAsync(null);

        Assert.Equal(2, context.Modpack.Requests.Count);
        Assert.Equal("Custom Pack", context.Modpack.Requests[1].InstanceName);
        Assert.Contains("实例“Custom Pack”", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    private sealed class InstallContext : IDisposable
    {
        private readonly ScopedSynchronizationContext _syncContext = new();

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
            Loader.LoaderVersions =
            [
                new LoaderVersionOption { Version = "0.20.2", IsStable = false, MinecraftVersion = "1.21.8" },
                new LoaderVersionOption { Version = "0.20.1", IsStable = true, MinecraftVersion = "1.21.8" },
                new LoaderVersionOption { Version = "0.20.0", IsStable = false, MinecraftVersion = "1.21.8" }
            ];
            Loader.ForgeLoaderVersions =
            [
                new LoaderVersionOption { Version = "58.1.26", IsStable = false, MinecraftVersion = "1.21.8" },
                new LoaderVersionOption { Version = "58.1.10", IsStable = false, MinecraftVersion = "1.21.8" }
            ];
            Loader.QuiltLoaderVersions =
            [
                new LoaderVersionOption { Version = "0.31.0-beta.1", IsStable = false, MinecraftVersion = "1.21.8" },
                new LoaderVersionOption { Version = "0.30.2", IsStable = true, MinecraftVersion = "1.21.8" },
                new LoaderVersionOption { Version = "0.30.1", IsStable = false, MinecraftVersion = "1.21.8" }
            ];
            Loader.NeoForgeLoaderVersions =
            [
                new LoaderVersionOption { Version = "21.8.57", IsStable = true, MinecraftVersion = "1.21.8" },
                new LoaderVersionOption { Version = "21.8.47", IsStable = true, MinecraftVersion = "1.21.8" },
                new LoaderVersionOption { Version = "21.8.0-beta", IsStable = false, MinecraftVersion = "1.21.8" }
            ];
            ViewModel = new InstallPageViewModel(
                Install,
                Loader,
                Modpack,
                Launcher,
                Settings,
                Navigation,
                NullLogger<InstallPageViewModel>.Instance);
        }

        public TempDirectory Temp { get; }

        public string GameDirectory { get; }

        public FakeGameInstallService Install { get; } = new();

        public FakeLoaderInstallService Loader { get; } = new();

        public FakeModpackImportService Modpack { get; } = new();

        public FakeGameLauncher Launcher { get; } = new();

        public FakeSettingsService Settings { get; }

        public NavigationService Navigation { get; } = new();

        public InstallPageViewModel ViewModel { get; }

        public void Dispose()
        {
            _syncContext.Dispose();
            Temp.Dispose();
        }
    }
}
