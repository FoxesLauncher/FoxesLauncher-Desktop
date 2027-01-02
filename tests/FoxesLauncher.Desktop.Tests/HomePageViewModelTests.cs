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
    public async Task OnNavigatedToAsync_NoJava_ShowsDownloadPanelAndTargetsRequiredMajor()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal("未检测到 Java", context.ViewModel.JavaHeadline);
        Assert.Contains("可下载托管 Java 运行时", context.ViewModel.JavaDetail, StringComparison.Ordinal);
        Assert.True(context.ViewModel.NeedsJavaDownload);
        Assert.True(context.ViewModel.ShowJavaDownloadPanel);
        Assert.Equal("缺少可用的 Java 运行时", context.ViewModel.JavaDownloadHeadline);
        Assert.Contains("需要 Java 21", context.ViewModel.JavaDownloadDetail, StringComparison.Ordinal);
        Assert.Contains("Minecraft 官方 Java 21", context.ViewModel.JavaDownloadDetail, StringComparison.Ordinal);
        Assert.Equal("下载 Java 21", context.ViewModel.JavaDownloadButtonText);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("可点击「下载 Java 21」", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.False(context.ViewModel.HasJavaDownloadMessage);
        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.ShowJavaDownloadProgress);
        Assert.Equal(0, context.ViewModel.JavaDownloadProgressPercent);
    }

    [Fact]
    public async Task OnNavigatedToAsync_JavaTooOld_OffersDownloadForRequiredMajor()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal("Java 17", context.ViewModel.JavaHeadline);
        Assert.Contains("低于版本要求", context.ViewModel.JavaDetail, StringComparison.Ordinal);
        Assert.True(context.ViewModel.NeedsJavaDownload);
        Assert.Equal("下载 Java 21", context.ViewModel.JavaDownloadButtonText);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("当前 Java 版本低于所选版本的要求", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("可点击「下载 Java 21」", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithSuitableJava_HidesDownloadPanel()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];
        context.Java.Runtimes.Add(TestData.Java(21));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal("Java 21", context.ViewModel.JavaHeadline);
        Assert.Contains("自动选择", context.ViewModel.JavaDetail, StringComparison.Ordinal);
        Assert.False(context.ViewModel.NeedsJavaDownload);
        Assert.False(context.ViewModel.ShowJavaDownloadPanel);
        Assert.False(context.ViewModel.DownloadJavaCommand.CanExecute(null));
        Assert.False(context.ViewModel.HasJavaDownloadMessage);
        Assert.True(context.ViewModel.StatusIsSuccess);
    }

    [Theory]
    [InlineData(8, "下载 Java 8")]
    [InlineData(17, "下载 Java 17")]
    [InlineData(21, "下载 Java 21")]
    [InlineData(22, "下载 Java 25")]
    [InlineData(25, "下载 Java 25")]
    [InlineData(null, "下载 Java 21")]
    public async Task JavaDownloadButtonText_MapsVersionRequirementToSupportedMajor(int? required, string expected)
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("custom", requiredJavaMajor: required)];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.NeedsJavaDownload);
        Assert.Equal(expected, context.ViewModel.JavaDownloadButtonText);
    }

    [Fact]
    public async Task OnNavigatedToAsync_RequirementAboveSupportedDownload_DoesNotOfferDownload()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("future", requiredJavaMajor: 30)];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal("未检测到 Java", context.ViewModel.JavaHeadline);
        Assert.False(context.ViewModel.NeedsJavaDownload);
        Assert.False(context.ViewModel.ShowJavaDownloadPanel);
        Assert.False(context.ViewModel.DownloadJavaCommand.CanExecute(null));
        Assert.Contains("请在设置中指定 Java 路径后再启动", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnNavigatedToAsync_ManualJavaPath_DoesNotOfferAutoDownload()
    {
        using (var tooOld = new HomeContext())
        {
            var javaPath = Path.Combine(tooOld.Temp.Path, "custom-java", "bin", "java");
            Directory.CreateDirectory(Path.GetDirectoryName(javaPath)!);
            await File.WriteAllTextAsync(javaPath, "stub");
            tooOld.Settings.Settings = tooOld.Settings.Settings with { JavaExecutablePath = javaPath };
            tooOld.Java.ProbeResult = TestData.Java(17, javaPath);
            tooOld.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];

            await tooOld.ViewModel.OnNavigatedToAsync();

            Assert.Equal("Java 17", tooOld.ViewModel.JavaHeadline);
            Assert.Contains("手动指定 · 低于版本要求 Java 21+", tooOld.ViewModel.JavaDetail, StringComparison.Ordinal);
            Assert.False(tooOld.ViewModel.NeedsJavaDownload);
            Assert.False(tooOld.ViewModel.ShowJavaDownloadPanel);
            Assert.False(tooOld.ViewModel.DownloadJavaCommand.CanExecute(null));
            Assert.Contains("请在设置中指定合适的 Java", tooOld.ViewModel.StatusMessage, StringComparison.Ordinal);
        }

        using var invalid = new HomeContext();
        invalid.Settings.Settings = invalid.Settings.Settings with
        {
            JavaExecutablePath = Path.Combine(invalid.Temp.Path, "missing-java", "bin", "java")
        };
        invalid.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];

        await invalid.ViewModel.OnNavigatedToAsync();

        Assert.Equal("Java 不可用", invalid.ViewModel.JavaHeadline);
        Assert.False(invalid.ViewModel.NeedsJavaDownload);
        Assert.False(invalid.ViewModel.ShowJavaDownloadPanel);
        Assert.False(invalid.ViewModel.DownloadJavaCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_NoVersionSelected_DoesNotOfferDownload()
    {
        using var context = new HomeContext();
        context.Java.Runtimes.Clear();

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Null(context.ViewModel.SelectedVersion);
        Assert.False(context.ViewModel.NeedsJavaDownload);
        Assert.False(context.ViewModel.ShowJavaDownloadPanel);
        Assert.False(context.ViewModel.DownloadJavaCommand.CanExecute(null));
    }

    [Fact]
    public async Task DownloadJavaCommand_WhenSucceeds_AutoSelectsAndRefreshesEnvironment()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];
        await context.ViewModel.OnNavigatedToAsync();
        var downloaded = Path.Combine(context.Temp.Path, "data", "java", "java-runtime-delta", "bin", "java.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
        await File.WriteAllTextAsync(downloaded, "stub");
        context.JavaInstall.Handler = (major, source, progress, ct) =>
        {
            progress?.Report(new JavaInstallProgress(0.5, "正在下载 Java 21 运行时…"));
            context.Java.Runtimes.Add(TestData.Java(21, downloaded));
            return Task.FromResult(JavaInstallResult.Success(downloaded, 21, "Eclipse Adoptium 21.0.13.1 (x64)", 1048576, 10));
        };

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        await Task.Delay(100);

        Assert.Equal([21], context.JavaInstall.RequestedMajors);
        Assert.Equal([JavaDownloadSource.Mojang], context.JavaInstall.RequestedSources);
        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.ShowJavaDownloadProgress);
        Assert.Equal(100, context.ViewModel.JavaDownloadProgressPercent);
        Assert.False(context.ViewModel.NeedsJavaDownload);
        Assert.True(context.ViewModel.HasJavaDownloadMessage);
        Assert.False(context.ViewModel.JavaDownloadMessageIsError);
        Assert.True(context.ViewModel.JavaDownloadMessageIsSuccess);
        Assert.Contains("已下载并安装 Java 21", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.Contains(downloaded, context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.Contains("已自动选用", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.Equal("Java 21", context.ViewModel.JavaHeadline);
        Assert.Contains("自动选择", context.ViewModel.JavaDetail, StringComparison.Ordinal);
        Assert.Equal("Java 运行时已就绪", context.ViewModel.JavaDownloadHeadline);
        Assert.True(context.ViewModel.ShowJavaDownloadPanel);
        Assert.False(context.ViewModel.DownloadJavaCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("Java 21 已就绪", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已下载 Minecraft 官方 Java 21 运行时", StringComparison.Ordinal));
        Assert.Equal(0, context.Settings.SaveCount);
    }

    [Fact]
    public async Task DownloadJavaCommand_WhenFails_ShowsErrorAndAllowsRetry()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];
        await context.ViewModel.OnNavigatedToAsync();
        context.JavaInstall.Handler = (_, _, progress, ct) =>
        {
            progress?.Report(new JavaInstallProgress(0.2, "正在下载 Java 21 运行时…"));
            return Task.FromResult(JavaInstallResult.Failure("下载 Java 运行时失败：连接超时"));
        };

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        await Task.Delay(100);

        Assert.Equal([21], context.JavaInstall.RequestedMajors);
        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.ShowJavaDownloadProgress);
        Assert.Equal(0, context.ViewModel.JavaDownloadProgressPercent);
        Assert.True(context.ViewModel.NeedsJavaDownload);
        Assert.True(context.ViewModel.HasJavaDownloadMessage);
        Assert.True(context.ViewModel.JavaDownloadMessageIsError);
        Assert.False(context.ViewModel.JavaDownloadMessageIsSuccess);
        Assert.Contains("下载 Java 失败", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.Contains("连接超时", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.Equal("下载 Java 21", context.ViewModel.JavaDownloadButtonText);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("下载 Java 失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.IsError && line.Message.Contains("下载 Java 失败", StringComparison.Ordinal));
        Assert.Equal("未检测到 Java", context.ViewModel.JavaHeadline);

        var downloaded = Path.Combine(context.Temp.Path, "data", "java", "java-runtime-delta", "bin", "java.exe");
        context.JavaInstall.Handler = (_, _, _, _) =>
        {
            context.Java.Runtimes.Add(TestData.Java(21, downloaded));
            return Task.FromResult(JavaInstallResult.Success(downloaded, 21, "Eclipse Adoptium 21.0.13.1 (x64)", 1048576, 10));
        };

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);

        Assert.Equal([21, 21], context.JavaInstall.RequestedMajors);
        Assert.False(context.ViewModel.NeedsJavaDownload);
        Assert.False(context.ViewModel.JavaDownloadMessageIsError);
        Assert.True(context.ViewModel.JavaDownloadMessageIsSuccess);
        Assert.Equal("Java 21", context.ViewModel.JavaHeadline);
        Assert.True(context.ViewModel.StatusIsSuccess);
    }

    [Fact]
    public async Task DownloadJavaCommand_WhenLateProgressArrivesAfterCompletion_DoesNotOverwriteTerminalState()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];
        await context.ViewModel.OnNavigatedToAsync();
        IProgress<JavaInstallProgress>? captured = null;
        context.JavaInstall.Handler = (_, _, progress, ct) =>
        {
            captured = progress;
            progress?.Report(new JavaInstallProgress(0.2, "正在下载 Java 21 运行时…"));
            return Task.FromResult(JavaInstallResult.Failure("下载 Java 运行时失败：连接超时"));
        };

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        await Task.Delay(100);
        captured?.Report(new JavaInstallProgress(0.8, "迟到的进度"));
        await Task.Delay(100);

        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.ShowJavaDownloadProgress);
        Assert.Equal(0, context.ViewModel.JavaDownloadProgressPercent);
        Assert.True(context.ViewModel.HasJavaDownloadMessage);
        Assert.True(context.ViewModel.JavaDownloadMessageIsError);
        Assert.Contains("下载 Java 失败", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.Contains("连接超时", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("迟到的进度", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DownloadJavaCommand_WhileDownloading_DisablesCommandAndReportsProgress()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];
        await context.ViewModel.OnNavigatedToAsync();
        var gate = new TaskCompletionSource<JavaInstallResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        IProgress<JavaInstallProgress>? captured = null;
        context.JavaInstall.Handler = (_, _, progress, ct) =>
        {
            captured = progress;
            return gate.Task;
        };

        var downloadTask = context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => context.ViewModel.IsDownloadingJava, "进入 Java 下载状态");

        Assert.True(context.ViewModel.ShowJavaDownloadProgress);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null) == false);
        Assert.Equal("正在下载…", context.ViewModel.JavaDownloadButtonText);
        Assert.Contains("正在准备下载 Java 21", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.ShowJavaDownloadPanel);

        captured?.Report(new JavaInstallProgress(0.4, "正在下载 Java 21 运行时（1/3）…"));
        await AsyncTest.WaitUntilAsync(() => context.ViewModel.JavaDownloadProgressPercent == 40, "Java 下载进度更新");
        Assert.Equal(40, context.ViewModel.JavaDownloadProgressPercent);
        Assert.Contains("正在下载 Java 21 运行时（1/3）", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.NeedsJavaDownload);

        gate.SetResult(JavaInstallResult.Failure("用户取消"));
        await downloadTask;

        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.ShowJavaDownloadProgress);
        Assert.True(context.ViewModel.HasJavaDownloadMessage);
        Assert.True(context.ViewModel.JavaDownloadMessageIsError);
        Assert.Equal("下载 Java 21", context.ViewModel.JavaDownloadButtonText);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));
    }

    [Fact]
    public async Task DownloadJavaCommand_WhileLaunching_IsDisabled()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];
        await context.ViewModel.OnNavigatedToAsync();
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));

        context.ViewModel.IsLaunching = true;

        Assert.False(context.ViewModel.DownloadJavaCommand.CanExecute(null));
        context.ViewModel.IsLaunching = false;
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));
    }

    [Fact]
    public async Task DownloadJavaCommand_WhenDownloadedJavaStillUnsatisfied_KeepsDownloadAvailable()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("future", requiredJavaMajor: 25)];
        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal("下载 Java 25", context.ViewModel.JavaDownloadButtonText);
        context.JavaInstall.Handler = (_, _, _, _) =>
        {
            context.Java.Runtimes.Add(TestData.Java(21));
            return Task.FromResult(JavaInstallResult.Success("/tmp/java21/bin/java", 21, "Test Runtime 21", 1024, 3));
        };

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);

        Assert.Equal([25], context.JavaInstall.RequestedMajors);
        Assert.True(context.ViewModel.NeedsJavaDownload);
        Assert.True(context.ViewModel.HasJavaDownloadMessage);
        Assert.True(context.ViewModel.JavaDownloadMessageIsError);
        Assert.Contains("但仍未找到满足所选版本要求", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.Equal("下载 Java 25", context.ViewModel.JavaDownloadButtonText);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("Java 已下载，但仍不满足", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SelectedVersionChangeAndRefresh_ClearJavaDownloadMessagesAndRetarget()
    {
        using var context = new HomeContext();
        context.Launcher.Versions =
        [
            TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21),
            TestData.Version("1.20.1", minecraftVersion: "1.20.1", requiredJavaMajor: 17)
        ];
        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal("1.21.8", context.ViewModel.SelectedVersion?.Id);
        Assert.Equal("下载 Java 21", context.ViewModel.JavaDownloadButtonText);
        context.JavaInstall.Handler = (_, _, _, _) => Task.FromResult(JavaInstallResult.Failure("网络错误"));
        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        Assert.True(context.ViewModel.HasJavaDownloadMessage);
        Assert.True(context.ViewModel.JavaDownloadMessageIsError);

        context.ViewModel.SelectedVersion = context.ViewModel.Versions.Single(version => version.Id == "1.20.1");

        Assert.False(context.ViewModel.HasJavaDownloadMessage);
        Assert.Equal(string.Empty, context.ViewModel.JavaDownloadMessage);
        Assert.False(context.ViewModel.JavaDownloadMessageIsError);
        Assert.False(context.ViewModel.JavaDownloadMessageIsSuccess);
        Assert.True(context.ViewModel.NeedsJavaDownload);
        Assert.Equal("下载 Java 17", context.ViewModel.JavaDownloadButtonText);
        Assert.Contains("需要 Java 17", context.ViewModel.JavaDownloadDetail, StringComparison.Ordinal);

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        Assert.True(context.ViewModel.HasJavaDownloadMessage);
        await context.ViewModel.RefreshCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.HasJavaDownloadMessage);
        Assert.Equal(string.Empty, context.ViewModel.JavaDownloadMessage);
        Assert.True(context.ViewModel.NeedsJavaDownload);
        Assert.Equal("下载 Java 17", context.ViewModel.JavaDownloadButtonText);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));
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
        Assert.False(context.ViewModel.ShowAutoRepairHint);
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
        Assert.Contains("回收站", context.ViewModel.DeleteConfirmationText, StringComparison.Ordinal);
        Assert.Contains("恢复", context.ViewModel.DeleteConfirmationText, StringComparison.Ordinal);
        Assert.Contains("启动设置会保留", context.ViewModel.DeleteConfirmationText, StringComparison.Ordinal);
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
        context.InstanceService.TrashHandler = (_, versionId) =>
        {
            context.Launcher.Versions.RemoveAll(version => version.Id == versionId);
            return Task.FromResult(InstanceTrashResult.Success(
                $"{versionId}-20270102-120000",
                versionId,
                Path.Combine(context.Settings.Settings.GameDirectory, "trash", $"{versionId}-20270102-120000"),
                4,
                4096));
        };

        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.RequestDeleteVersionCommand.Execute(null);
        await context.ViewModel.ConfirmDeleteVersionCommand.ExecuteAsync(null);

        Assert.Equal(1, context.InstanceService.TrashCount);
        Assert.Equal(context.Settings.Settings.GameDirectory, context.InstanceService.LastTrashGameDirectory);
        Assert.Equal("1.20.1", context.InstanceService.LastTrashVersionId);
        Assert.Equal(0, context.VersionLaunchOptions.DeleteCount);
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
        context.InstanceService.TrashHandler = (_, _) =>
            Task.FromResult(InstanceTrashResult.Failure("版本目录是链接（junction/符号链接），已取消删除。"));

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
        context.InstanceService.TrashHandler = (_, versionId) =>
        {
            context.Launcher.Versions.RemoveAll(version => version.Id == versionId);
            return Task.FromResult(InstanceTrashResult.Success($"{versionId}-20270102-120000", versionId, Path.Combine(context.Settings.Settings.GameDirectory, "trash"), 1, 10));
        };

        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.RequestDeleteVersionCommand.Execute(null);
        await context.ViewModel.ConfirmDeleteVersionCommand.ExecuteAsync(null);

        Assert.Empty(context.ViewModel.Versions);
        Assert.Null(context.ViewModel.SelectedVersion);
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.False(context.ViewModel.HasPreflightInfo);
        Assert.Equal("已删除版本 1.20.1（已移到回收站，可在「游戏版本」页恢复）。", context.ViewModel.StatusMessage);
        Assert.Equal(1, context.InstanceService.TrashCount);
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

    private static VersionLaunchOptions VersionOverride(int minMemoryMb = 1536, int maxMemoryMb = 2560) => new()
    {
        MinMemoryMb = minMemoryMb,
        MaxMemoryMb = maxMemoryMb,
        WindowWidth = 1024,
        WindowHeight = 576,
        GcMode = GameGcMode.Parallel,
        AdditionalJvmArguments = "-Dfoxes.version=1"
    };

    [Fact]
    public async Task OnNavigatedToAsync_WithoutVersionOverride_FollowsGlobalLaunchOptions()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            MinMemoryMb = 1024,
            MaxMemoryMb = 2048,
            WindowWidth = 800,
            WindowHeight = 600,
            GcMode = GameGcMode.Zgc,
            AdditionalJvmArguments = "-Dfoxes.global=1"
        };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal(1, context.VersionLaunchOptions.LoadCount);
        Assert.False(context.ViewModel.HasVersionLaunchOverride);
        Assert.Contains("跟随全局", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("内存 1024–2048 MB", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("GC ZGC", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("窗口 800×600", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("额外 JVM 参数 1 项", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.False(context.ViewModel.IsVersionLaunchPanelOpen);
        Assert.Equal("启动设置", context.ViewModel.VersionLaunchPanelButtonText);
        Assert.True(context.ViewModel.ToggleVersionLaunchPanelCommand.CanExecute(null));
        Assert.False(context.ViewModel.ClearVersionLaunchOverrideCommand.CanExecute(null));
        Assert.False(context.ViewModel.VersionLaunchFullscreen);
    }

    [Fact]
    public async Task VersionLaunchPanel_OpensWithGlobalValues_WhenNoOverride()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            MinMemoryMb = 1024,
            MaxMemoryMb = 2048,
            AdditionalJvmArguments = "-Dfoxes.global=1"
        };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        await context.ViewModel.OnNavigatedToAsync();

        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);

        Assert.True(context.ViewModel.IsVersionLaunchPanelOpen);
        Assert.Equal("收起设置", context.ViewModel.VersionLaunchPanelButtonText);
        Assert.Equal("当前版本：1.20.1", context.ViewModel.VersionLaunchPanelVersionLabel);
        Assert.Equal(1024m, context.ViewModel.VersionLaunchMinMemoryMb);
        Assert.Equal(2048m, context.ViewModel.VersionLaunchMaxMemoryMb);
        Assert.Equal(0m, context.ViewModel.VersionLaunchWindowWidth);
        Assert.Equal(0m, context.ViewModel.VersionLaunchWindowHeight);
        Assert.False(context.ViewModel.VersionLaunchFullscreen);
        Assert.Equal(GameGcMode.G1, context.ViewModel.SelectedVersionLaunchGcMode.Mode);
        Assert.Equal("-Dfoxes.global=1", context.ViewModel.VersionLaunchAdditionalJvmArguments);
        Assert.Contains("全局启动选项", context.ViewModel.VersionLaunchPanelGlobalHint, StringComparison.Ordinal);
        Assert.Contains("内存 1024–2048 MB", context.ViewModel.VersionLaunchPanelGlobalHint, StringComparison.Ordinal);
        Assert.Contains("窗口 游戏默认", context.ViewModel.VersionLaunchPanelGlobalHint, StringComparison.Ordinal);
        Assert.False(context.ViewModel.HasVersionLaunchOverride);
        Assert.False(context.ViewModel.HasVersionLaunchPanelError);
        Assert.False(context.ViewModel.ClearVersionLaunchOverrideCommand.CanExecute(null));

        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);

        Assert.False(context.ViewModel.IsVersionLaunchPanelOpen);
        Assert.Equal("启动设置", context.ViewModel.VersionLaunchPanelButtonText);
        Assert.Equal(string.Empty, context.ViewModel.VersionLaunchPanelVersionLabel);
    }

    [Fact]
    public async Task SaveVersionLaunchOptions_PersistsOverrideAndLaunchUsesIt()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            MinMemoryMb = 1024,
            MaxMemoryMb = 2048,
            AdditionalJvmArguments = "-Dfoxes.global=1"
        };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.LaunchHandler = (_, _) => Task.FromResult(LaunchResult.Success(4242, TimeSpan.Zero));
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);

        context.ViewModel.VersionLaunchMinMemoryMb = 1536;
        context.ViewModel.VersionLaunchMaxMemoryMb = 2560;
        context.ViewModel.VersionLaunchWindowWidth = 1024;
        context.ViewModel.VersionLaunchWindowHeight = 576;
        context.ViewModel.SelectedVersionLaunchGcMode =
            context.ViewModel.GcModeOptions.Single(option => option.Mode == GameGcMode.Parallel);
        context.ViewModel.VersionLaunchAdditionalJvmArguments = "  -Dfoxes.version=1  ";
        context.ViewModel.VersionLaunchFullscreen = true;

        await context.ViewModel.SaveVersionLaunchOptionsCommand.ExecuteAsync(null);

        Assert.Equal(1, context.VersionLaunchOptions.SaveCount);
        Assert.Equal("1.20.1", context.VersionLaunchOptions.LastSavedVersionId);
        var saved = context.VersionLaunchOptions.LastSavedOptions;
        Assert.NotNull(saved);
        Assert.Equal(1536, saved!.MinMemoryMb);
        Assert.Equal(2560, saved.MaxMemoryMb);
        Assert.Equal(1024, saved.WindowWidth);
        Assert.Equal(576, saved.WindowHeight);
        Assert.Equal(GameGcMode.Parallel, saved.GcMode);
        Assert.Equal("-Dfoxes.version=1", saved.AdditionalJvmArguments);
        Assert.True(saved.LaunchFullscreen);
        Assert.Equal("-Dfoxes.version=1", context.ViewModel.VersionLaunchAdditionalJvmArguments);
        Assert.True(context.ViewModel.VersionLaunchFullscreen);
        Assert.False(context.ViewModel.HasVersionLaunchPanelError);
        Assert.True(context.ViewModel.HasVersionLaunchOverride);
        Assert.Contains("按版本覆盖", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("内存 1536–2560 MB", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("GC Parallel", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("窗口 全屏", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.DoesNotContain("1024×576", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("额外 JVM 参数 1 项", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("已为版本 1.20.1 保存启动设置", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("保存启动设置", StringComparison.Ordinal));
        Assert.True(context.ViewModel.ClearVersionLaunchOverrideCommand.CanExecute(null));

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        var request = context.Launcher.LastRequest;
        Assert.NotNull(request);
        Assert.Equal(1, context.Launcher.LaunchCount);
        Assert.Equal(1536, request!.MinMemoryMb);
        Assert.Equal(2560, request.MaxMemoryMb);
        Assert.Equal(1024, request.WindowWidth);
        Assert.Equal(576, request.WindowHeight);
        Assert.Equal(GameGcMode.Parallel, request.GcMode);
        Assert.Equal("-Dfoxes.version=1", request.AdditionalJvmArguments);
        Assert.True(request.LaunchFullscreen);
        // 其它启动设置仍来自全局。
        Assert.Equal(VersionIsolationMode.Auto, request.VersionIsolationMode);
        Assert.Equal("Foxes", request.PlayerName);
        Assert.Null(request.JavaExecutablePath);
        Assert.False(context.ViewModel.IsVersionLaunchPanelOpen);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("使用版本 1.20.1 的专属设置", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SaveVersionLaunchOptions_WithInvalidValues_ShowsErrorsAndDoesNotSave()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);

        context.ViewModel.VersionLaunchMinMemoryMb = 4096;
        context.ViewModel.VersionLaunchMaxMemoryMb = 2048;
        await context.ViewModel.SaveVersionLaunchOptionsCommand.ExecuteAsync(null);
        Assert.True(context.ViewModel.HasVersionLaunchPanelError);
        Assert.Contains("最小内存不能大于最大内存", context.ViewModel.VersionLaunchPanelError, StringComparison.Ordinal);
        Assert.Equal(0, context.VersionLaunchOptions.SaveCount);
        Assert.True(context.ViewModel.IsVersionLaunchPanelOpen);

        context.ViewModel.VersionLaunchMinMemoryMb = 1024;
        context.ViewModel.VersionLaunchWindowWidth = 1024;
        context.ViewModel.VersionLaunchWindowHeight = 0;
        await context.ViewModel.SaveVersionLaunchOptionsCommand.ExecuteAsync(null);
        Assert.Contains("窗口", context.ViewModel.VersionLaunchPanelError, StringComparison.Ordinal);
        Assert.Equal(0, context.VersionLaunchOptions.SaveCount);

        context.ViewModel.VersionLaunchWindowWidth = 0;
        context.ViewModel.VersionLaunchWindowHeight = 0;
        context.ViewModel.VersionLaunchAdditionalJvmArguments = "-Xmx2G";
        await context.ViewModel.SaveVersionLaunchOptionsCommand.ExecuteAsync(null);
        Assert.Contains("内存请在内存设置中调整", context.ViewModel.VersionLaunchPanelError, StringComparison.Ordinal);
        Assert.Equal(0, context.VersionLaunchOptions.SaveCount);
        Assert.False(context.ViewModel.HasVersionLaunchOverride);

        context.ViewModel.VersionLaunchAdditionalJvmArguments = "-Dfoxes.version=1";
        await context.ViewModel.SaveVersionLaunchOptionsCommand.ExecuteAsync(null);
        Assert.Equal(1, context.VersionLaunchOptions.SaveCount);
        Assert.False(context.ViewModel.HasVersionLaunchPanelError);
        Assert.True(context.ViewModel.HasVersionLaunchOverride);
    }

    [Fact]
    public async Task ClearVersionLaunchOverride_RestoresGlobalOptions()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            MinMemoryMb = 1024,
            MaxMemoryMb = 2048,
            AdditionalJvmArguments = "-Dfoxes.global=1"
        };
        context.VersionLaunchOptions.Overrides["1.20.1"] = VersionOverride() with { LaunchFullscreen = true };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.HasVersionLaunchOverride);
        Assert.Contains("按版本覆盖", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);
        Assert.Equal(1536m, context.ViewModel.VersionLaunchMinMemoryMb);
        Assert.Equal(2560m, context.ViewModel.VersionLaunchMaxMemoryMb);
        Assert.Equal(1024m, context.ViewModel.VersionLaunchWindowWidth);
        Assert.Equal(576m, context.ViewModel.VersionLaunchWindowHeight);
        Assert.Equal(GameGcMode.Parallel, context.ViewModel.SelectedVersionLaunchGcMode.Mode);
        Assert.Equal("-Dfoxes.version=1", context.ViewModel.VersionLaunchAdditionalJvmArguments);
        Assert.True(context.ViewModel.VersionLaunchFullscreen);
        Assert.True(context.ViewModel.ClearVersionLaunchOverrideCommand.CanExecute(null));

        await context.ViewModel.ClearVersionLaunchOverrideCommand.ExecuteAsync(null);

        Assert.Equal(1, context.VersionLaunchOptions.DeleteCount);
        Assert.Contains("1.20.1", context.VersionLaunchOptions.DeletedVersionIds);
        Assert.False(context.VersionLaunchOptions.Overrides.ContainsKey("1.20.1"));
        Assert.False(context.ViewModel.HasVersionLaunchOverride);
        Assert.Contains("跟随全局", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Equal(1024m, context.ViewModel.VersionLaunchMinMemoryMb);
        Assert.Equal(2048m, context.ViewModel.VersionLaunchMaxMemoryMb);
        Assert.Equal(0m, context.ViewModel.VersionLaunchWindowWidth);
        Assert.Equal(0m, context.ViewModel.VersionLaunchWindowHeight);
        Assert.Equal(GameGcMode.G1, context.ViewModel.SelectedVersionLaunchGcMode.Mode);
        Assert.Equal("-Dfoxes.global=1", context.ViewModel.VersionLaunchAdditionalJvmArguments);
        Assert.False(context.ViewModel.ClearVersionLaunchOverrideCommand.CanExecute(null));
        Assert.False(context.ViewModel.VersionLaunchFullscreen);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("恢复为全局设置", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("恢复使用全局启动选项", StringComparison.Ordinal));

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);
        var request = context.Launcher.LastRequest;
        Assert.NotNull(request);
        Assert.Equal(1024, request!.MinMemoryMb);
        Assert.Equal(2048, request.MaxMemoryMb);
        Assert.Equal(0, request.WindowWidth);
        Assert.Equal(GameGcMode.G1, request.GcMode);
        Assert.Equal("-Dfoxes.global=1", request.AdditionalJvmArguments);
        Assert.False(request.LaunchFullscreen);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("使用全局设置", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SwitchingVersion_ClosesVersionLaunchPanelAndUsesThatVersionsOverride()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with { MinMemoryMb = 1024, MaxMemoryMb = 2048 };
        context.VersionLaunchOptions.Overrides["1.20.2"] = VersionOverride(2048, 4096) with
        {
            WindowWidth = 1280,
            WindowHeight = 720,
            GcMode = GameGcMode.Zgc,
            AdditionalJvmArguments = "-Dfoxes.v2=1",
            LaunchFullscreen = true
        };
        context.Launcher.Versions = [TestData.Version("1.20.1"), TestData.Version("1.20.2")];
        context.Java.Runtimes.Add(TestData.Java(17));
        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal("1.20.1", context.ViewModel.SelectedVersion?.Id);
        Assert.False(context.ViewModel.HasVersionLaunchOverride);
        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);
        Assert.True(context.ViewModel.IsVersionLaunchPanelOpen);

        context.ViewModel.SelectedVersion = context.ViewModel.Versions.Single(version => version.Id == "1.20.2");

        Assert.False(context.ViewModel.IsVersionLaunchPanelOpen);
        Assert.Equal(string.Empty, context.ViewModel.VersionLaunchPanelVersionLabel);
        Assert.True(context.ViewModel.HasVersionLaunchOverride);
        Assert.Contains("按版本覆盖", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("内存 2048–4096 MB", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("GC ZGC", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("窗口 全屏", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.True(context.ViewModel.ClearVersionLaunchOverrideCommand.CanExecute(null));

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);
        var request = context.Launcher.LastRequest;
        Assert.NotNull(request);
        Assert.Equal("1.20.2", request!.VersionId);
        Assert.Equal(2048, request.MinMemoryMb);
        Assert.Equal(4096, request.MaxMemoryMb);
        Assert.Equal(1280, request.WindowWidth);
        Assert.Equal(720, request.WindowHeight);
        Assert.Equal(GameGcMode.Zgc, request.GcMode);
        Assert.Equal("-Dfoxes.v2=1", request.AdditionalJvmArguments);
        Assert.True(request.LaunchFullscreen);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("使用版本 1.20.2 的专属设置", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConfirmDeleteVersion_MovesToTrashAndKeepsThatVersionsLaunchOverride()
    {
        using var context = new HomeContext();
        context.VersionLaunchOptions.Overrides["1.20.1"] = VersionOverride();
        context.VersionLaunchOptions.Overrides["1.20.2"] = VersionOverride(2048, 4096);
        context.Launcher.Versions = [TestData.Version("1.20.1"), TestData.Version("1.20.2")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.InstanceService.TrashHandler = (_, versionId) =>
        {
            context.Launcher.Versions = context.Launcher.Versions.Where(version => version.Id != versionId).ToList();
            return Task.FromResult(InstanceTrashResult.Success($"{versionId}-20270102-120000", versionId, Path.Combine(context.Settings.Settings.GameDirectory, "trash"), 1, 10));
        };
        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal("1.20.1", context.ViewModel.SelectedVersion?.Id);

        context.ViewModel.RequestDeleteVersionCommand.Execute(null);
        Assert.True(context.ViewModel.IsConfirmingDelete);
        await context.ViewModel.ConfirmDeleteVersionCommand.ExecuteAsync(null);

        Assert.Equal(0, context.VersionLaunchOptions.DeleteCount);
        Assert.Empty(context.VersionLaunchOptions.DeletedVersionIds);
        Assert.True(context.VersionLaunchOptions.Overrides.ContainsKey("1.20.1"));
        Assert.True(context.VersionLaunchOptions.Overrides.ContainsKey("1.20.2"));
        Assert.Equal("1.20.2", context.ViewModel.SelectedVersion?.Id);
        Assert.True(context.ViewModel.HasVersionLaunchOverride);
        Assert.Contains("内存 2048–4096 MB", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenOverrideLoadFails_StillLoadsEnvironmentAndUsesGlobal()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with { MinMemoryMb = 1024, MaxMemoryMb = 2048 };
        context.VersionLaunchOptions.LoadException = new IOException("模拟读取失败");
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.HasVersions);
        Assert.Equal("1.20.1", context.ViewModel.SelectedVersion?.Id);
        Assert.False(context.ViewModel.HasVersionLaunchOverride);
        Assert.Contains("跟随全局", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);
        Assert.Equal(1024m, context.ViewModel.VersionLaunchMinMemoryMb);
        Assert.Equal(2048m, context.ViewModel.VersionLaunchMaxMemoryMb);
    }

    [Fact]
    public async Task SaveVersionLaunchOptions_WhenServiceThrows_ShowsPanelErrorAndKeepsOverrideAbsent()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.VersionLaunchOptions.SaveException = new IOException("磁盘只读");
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);
        context.ViewModel.VersionLaunchMinMemoryMb = 1536;
        context.ViewModel.VersionLaunchMaxMemoryMb = 2560;

        await context.ViewModel.SaveVersionLaunchOptionsCommand.ExecuteAsync(null);

        Assert.Equal(0, context.VersionLaunchOptions.SaveCount);
        Assert.True(context.ViewModel.IsVersionLaunchPanelOpen);
        Assert.True(context.ViewModel.HasVersionLaunchPanelError);
        Assert.Contains("保存启动设置失败", context.ViewModel.VersionLaunchPanelError, StringComparison.Ordinal);
        Assert.Contains("磁盘只读", context.ViewModel.VersionLaunchPanelError, StringComparison.Ordinal);
        Assert.False(context.ViewModel.HasVersionLaunchOverride);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.False(context.ViewModel.IsSavingVersionLaunchOptions);
        Assert.True(context.ViewModel.SaveVersionLaunchOptionsCommand.CanExecute(null));
    }

    [Fact]
    public async Task LaunchCommand_WithUnsavedVersionEdits_ClosesPanelAndUsesSavedGlobalOptions()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with { MinMemoryMb = 1024, MaxMemoryMb = 2048 };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);
        context.ViewModel.VersionLaunchMinMemoryMb = 3000;
        Assert.True(context.ViewModel.IsVersionLaunchPanelOpen);

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsVersionLaunchPanelOpen);
        Assert.Equal(0, context.VersionLaunchOptions.SaveCount);
        var request = context.Launcher.LastRequest;
        Assert.NotNull(request);
        Assert.Equal(1024, request!.MinMemoryMb);
        Assert.Equal(2048, request.MaxMemoryMb);
        Assert.False(context.ViewModel.HasVersionLaunchOverride);
    }

    [Fact]
    public async Task VersionLaunchPanel_AndDeleteConfirmation_AreMutuallyExclusive()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);
        Assert.True(context.ViewModel.IsVersionLaunchPanelOpen);

        context.ViewModel.RequestDeleteVersionCommand.Execute(null);
        Assert.True(context.ViewModel.IsConfirmingDelete);
        Assert.False(context.ViewModel.IsVersionLaunchPanelOpen);

        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);
        Assert.True(context.ViewModel.IsVersionLaunchPanelOpen);
        Assert.False(context.ViewModel.IsConfirmingDelete);
        Assert.Equal(string.Empty, context.ViewModel.DeleteConfirmationText);
    }

    [Fact]
    public async Task VersionLaunchPanel_AndModsPanel_AreMutuallyExclusive()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        await context.ViewModel.OnNavigatedToAsync();

        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);
        Assert.True(context.ViewModel.IsModsPanelOpen);
        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);
        Assert.True(context.ViewModel.IsVersionLaunchPanelOpen);
        Assert.False(context.ViewModel.IsModsPanelOpen);

        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);
        Assert.True(context.ViewModel.IsModsPanelOpen);
        Assert.False(context.ViewModel.IsVersionLaunchPanelOpen);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithGlobalFullscreen_ShowsFullscreenSummaryAndPrefillsPanel()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            MinMemoryMb = 1024,
            MaxMemoryMb = 2048,
            WindowWidth = 800,
            WindowHeight = 600,
            LaunchFullscreen = true
        };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.HasVersionLaunchOverride);
        Assert.Contains("跟随全局", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("窗口 全屏", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.DoesNotContain("800×600", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);

        context.ViewModel.ToggleVersionLaunchPanelCommand.Execute(null);
        Assert.True(context.ViewModel.VersionLaunchFullscreen);
        Assert.Equal(800m, context.ViewModel.VersionLaunchWindowWidth);
        Assert.Equal(600m, context.ViewModel.VersionLaunchWindowHeight);
        Assert.Contains("窗口 全屏", context.ViewModel.VersionLaunchPanelGlobalHint, StringComparison.Ordinal);

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);
        var request = context.Launcher.LastRequest;
        Assert.NotNull(request);
        Assert.True(request!.LaunchFullscreen);
        Assert.Equal(800, request.WindowWidth);
        Assert.Equal(600, request.WindowHeight);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("使用全局设置", StringComparison.Ordinal));
    }

    [Fact]
    public async Task VersionOverrideWithoutFullscreen_OverridesGlobalFullscreen()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            MinMemoryMb = 1024,
            MaxMemoryMb = 2048,
            WindowWidth = 800,
            WindowHeight = 600,
            LaunchFullscreen = true
        };
        context.VersionLaunchOptions.Overrides["1.20.1"] = VersionOverride() with { LaunchFullscreen = false };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.HasVersionLaunchOverride);
        Assert.Contains("按版本覆盖", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.Contains("窗口 1024×576", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);
        Assert.DoesNotContain("全屏", context.ViewModel.SelectedVersionLaunchLabel, StringComparison.Ordinal);

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);
        var request = context.Launcher.LastRequest;
        Assert.NotNull(request);
        Assert.False(request!.LaunchFullscreen);
        Assert.Equal(1024, request.WindowWidth);
        Assert.Equal(576, request.WindowHeight);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithAutoRepairEnabled_RepairableErrorsEnableLaunchAndShowHint()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with { AutoRepairBeforeLaunch = true };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.PreflightHandler = _ => Task.FromResult(new LaunchPreflightResult
        {
            Errors = ["缺少客户端 jar：versions/1.20.1/1.20.1.jar"],
            CanRepair = true
        });

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.PreflightHasErrors);
        Assert.True(context.ViewModel.PreflightCanRepair);
        Assert.True(context.ViewModel.ShowAutoRepairHint);
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.True(context.ViewModel.RepairResourcesCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("自动补全", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("先补全再启动", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LaunchCommand_WithAutoRepairEnabled_RepairsThenLaunches()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            AutoRepairBeforeLaunch = true,
            DownloadSource = DownloadSource.Bmclapi
        };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        var preflightCalls = 0;
        context.Launcher.PreflightHandler = _ =>
        {
            preflightCalls++;
            return Task.FromResult(preflightCalls < 3
                ? new LaunchPreflightResult { Errors = ["缺少运行库/本地库：org/example/demo/1.0/demo-1.0.jar"], CanRepair = true }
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
        context.Launcher.LaunchHandler = (_, _) => Task.FromResult(LaunchResult.Success(4242, TimeSpan.FromMilliseconds(10)));
        await context.ViewModel.OnNavigatedToAsync();
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(1, context.InstallService.CompleteCount);
        Assert.Equal("1.20.1", context.InstallService.LastCompleteRequest?.VersionId);
        Assert.Equal(context.Settings.Settings.GameDirectory, context.InstallService.LastCompleteRequest?.GameDirectory);
        Assert.Equal(DownloadSource.Bmclapi, context.InstallService.LastCompleteRequest?.DownloadSource);
        Assert.Equal(1, context.Launcher.LaunchCount);
        Assert.Equal("1.20.1", context.Launcher.LastRequest?.VersionId);
        Assert.Equal(3, context.Launcher.PreflightRequestCount);
        Assert.False(context.ViewModel.PreflightHasErrors);
        Assert.False(context.ViewModel.ShowAutoRepairHint);
        Assert.Equal("启动前检查通过", context.ViewModel.PreflightHeadline);
        Assert.False(context.ViewModel.IsRepairing);
        Assert.False(context.ViewModel.IsLaunching);
        Assert.True(context.ViewModel.IsGameRunning);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("PID 4242", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal(0, context.ViewModel.RepairProgressPercent);
        var logs = context.ViewModel.Logs.Select(line => line.Message).ToList();
        Assert.Contains(logs, message => message.Contains("先补全资源，再启动游戏", StringComparison.Ordinal));
        Assert.Contains(logs, message => message.Contains("自动补全 1.20.1 的缺失资源", StringComparison.Ordinal));
        Assert.Contains(logs, message => message.Contains("资源补全完成", StringComparison.Ordinal));
        Assert.Contains(logs, message => message.Contains("游戏进程已启动", StringComparison.Ordinal));
        // Logs 新的在前：补全日志必须早于启动日志。
        var repairIndex = logs.FindIndex(message => message.Contains("自动补全 1.20.1 的缺失资源", StringComparison.Ordinal));
        var launchedIndex = logs.FindIndex(message => message.Contains("游戏进程已启动", StringComparison.Ordinal));
        Assert.True(repairIndex > launchedIndex);
    }

    [Fact]
    public async Task LaunchCommand_WithAutoRepairEnabled_WhenNoRepairNeeded_LaunchesWithoutRepair()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with { AutoRepairBeforeLaunch = true };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.LaunchHandler = (_, _) => Task.FromResult(LaunchResult.Success(4242, TimeSpan.Zero));
        await context.ViewModel.OnNavigatedToAsync();

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(0, context.InstallService.CompleteCount);
        Assert.Equal(1, context.Launcher.LaunchCount);
        Assert.Equal(2, context.Launcher.PreflightRequestCount);
        Assert.True(context.ViewModel.IsGameRunning);
        Assert.False(context.ViewModel.IsRepairing);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.DoesNotContain(context.ViewModel.Logs, line => line.Message.Contains("自动补全", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LaunchCommand_WithAutoRepairEnabled_WhenRepairFails_ShowsErrorAndDoesNotLaunch()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with { AutoRepairBeforeLaunch = true };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.PreflightHandler = _ => Task.FromResult(new LaunchPreflightResult
        {
            Errors = ["缺少运行库/本地库：org/example/demo/1.0/demo-1.0.jar"],
            CanRepair = true
        });
        context.InstallService.CompleteHandler = (_, _) => Task.FromResult(
            InstallResult.Failure("有 1 个文件下载失败：libraries/demo.jar。请检查网络后重试。"));
        context.Launcher.LaunchHandler = (_, _) => Task.FromResult(LaunchResult.Success(4242, TimeSpan.Zero));
        await context.ViewModel.OnNavigatedToAsync();
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(1, context.InstallService.CompleteCount);
        Assert.Equal(0, context.Launcher.LaunchCount);
        Assert.False(context.ViewModel.IsRepairing);
        Assert.False(context.ViewModel.IsLaunching);
        Assert.False(context.ViewModel.IsGameRunning);
        Assert.True(context.ViewModel.PreflightHasErrors);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("启动前自动补全失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("请检查网络后重试", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("启动前自动补全失败", StringComparison.Ordinal));
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.True(context.ViewModel.RepairResourcesCommand.CanExecute(null));
    }

    [Fact]
    public async Task LaunchCommand_WithAutoRepairEnabled_WhenPreflightStillFailsAfterRepair_DoesNotLaunch()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with { AutoRepairBeforeLaunch = true };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.PreflightHandler = _ => Task.FromResult(new LaunchPreflightResult
        {
            Errors = ["缺少客户端 jar：versions/1.20.1/1.20.1.jar"],
            CanRepair = true
        });
        context.InstallService.CompleteHandler = (request, _) => Task.FromResult(InstallResult.Success(request.VersionId, 0, 3, 0));
        context.Launcher.LaunchHandler = (_, _) => Task.FromResult(LaunchResult.Success(4242, TimeSpan.Zero));
        await context.ViewModel.OnNavigatedToAsync();

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(1, context.InstallService.CompleteCount);
        Assert.Equal(0, context.Launcher.LaunchCount);
        Assert.False(context.ViewModel.IsRepairing);
        Assert.False(context.ViewModel.IsLaunching);
        Assert.True(context.ViewModel.PreflightHasErrors);
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("自动补全后仍未通过启动前检查", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("资源补全完成", StringComparison.Ordinal));
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
    }

    [Fact]
    public async Task LaunchCommand_WithAutoRepairEnabled_WhenPreflightBecomesNonRepairable_ShowsErrorWithoutRepairOrLaunch()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with { AutoRepairBeforeLaunch = true };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        var preflightCalls = 0;
        context.Launcher.PreflightHandler = _ =>
        {
            preflightCalls++;
            return Task.FromResult(preflightCalls == 1
                ? LaunchPreflightResult.Clean
                : new LaunchPreflightResult { Errors = ["版本 JSON 缺少 mainClass，无法启动。"], CanRepair = false });
        };
        context.Launcher.LaunchHandler = (_, _) => Task.FromResult(LaunchResult.Success(4242, TimeSpan.Zero));
        await context.ViewModel.OnNavigatedToAsync();
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(0, context.InstallService.CompleteCount);
        Assert.Equal(0, context.Launcher.LaunchCount);
        Assert.Equal(2, context.Launcher.PreflightRequestCount);
        Assert.False(context.ViewModel.IsRepairing);
        Assert.False(context.ViewModel.IsLaunching);
        Assert.True(context.ViewModel.PreflightHasErrors);
        Assert.False(context.ViewModel.PreflightCanRepair);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("启动前检查未通过", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.DoesNotContain(context.ViewModel.Logs, line => line.Message.Contains("自动补全", StringComparison.Ordinal));
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
    }


    private static ModUpdateInfo ModUpdate(
        string currentFileName = "sodium-fabric-0.7.2+mc1.21.8.jar",
        string latestVersion = "mc1.21.8-0.7.3-fabric",
        string latestFileName = "sodium-fabric-0.7.3+mc1.21.8.jar",
        string currentSha1 = "ee58562bc918993d62ca457e46b2782fbdde3aaf",
        string latestSha1 = "c9ed2b00385ea191e81ea4da51c008755fe90a26",
        string projectId = "AANobbMI",
        string title = "Sodium") => new()
    {
        ProjectId = projectId,
        ProjectTitle = title,
        CurrentFileName = currentFileName,
        CurrentSha1 = currentSha1,
        LatestVersionNumber = latestVersion,
        LatestVersionType = "release",
        LatestFileName = latestFileName,
        LatestFileSha1 = latestSha1
    };

    [Fact]
    public async Task CheckModrinthUpdatesCommand_WhenUpdatesAvailable_ListsThemAndReportsCounts()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckUpdatesHandler = _ => Task.FromResult(
            ModUpdateCheckResult.Success(3, 2, [ModUpdate()]));
        Assert.True(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
        Assert.Equal("检查更新", context.ViewModel.ModrinthUpdateButtonText);

        await context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.CheckUpdatesCount);
        var request = context.ModCatalog.LastCheckRequest;
        Assert.NotNull(request);
        Assert.Equal(context.Settings.Settings.GameDirectory, request!.GameDirectory);
        Assert.Equal("1.21.8-fabric-0.20.1", request.VersionId);
        Assert.Equal("1.21.8", request.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Fabric, request.Loader);
        var item = Assert.Single(context.ViewModel.ModrinthUpdates);
        Assert.Equal("Sodium", item.Title);
        Assert.Equal("AANobbMI", item.ProjectId);
        Assert.Equal("sodium-fabric-0.7.2+mc1.21.8.jar", item.CurrentFileName);
        Assert.Equal("ee58562bc918993d62ca457e46b2782fbdde3aaf", item.CurrentSha1);
        Assert.Equal("mc1.21.8-0.7.3-fabric", item.LatestVersionNumber);
        Assert.Equal("sodium-fabric-0.7.3+mc1.21.8.jar", item.LatestFileName);
        Assert.Equal("c9ed2b00385ea191e81ea4da51c008755fe90a26", item.LatestFileSha1);
        Assert.Contains("当前 sodium-fabric-0.7.2+mc1.21.8.jar", item.ChangeLabel, StringComparison.Ordinal);
        Assert.Contains("最新 mc1.21.8-0.7.3-fabric", item.ChangeLabel, StringComparison.Ordinal);
        Assert.Contains("sodium-fabric-0.7.3+mc1.21.8.jar", item.ChangeLabel, StringComparison.Ordinal);
        Assert.True(item.UpdateCommand.CanExecute(null));
        Assert.Equal("更新", item.UpdateButtonText);
        Assert.True(context.ViewModel.HasModrinthUpdates);
        Assert.True(context.ViewModel.HasModrinthUpdateMessage);
        Assert.False(context.ViewModel.ModrinthUpdateMessageIsError);
        Assert.Contains("发现 1 个可用更新", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.Contains("已检查 3 个已启用 jar", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.Contains("识别 2 个 Modrinth mod", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.False(context.ViewModel.IsCheckingModrinthUpdates);
        Assert.Equal("检查更新", context.ViewModel.ModrinthUpdateButtonText);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("发现 1 个 mod 可用更新", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("Modrinth 更新检查完成", StringComparison.Ordinal));
        Assert.True(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckModrinthUpdatesCommand_WhenNoUpdates_ReportsCheckedCounts()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckUpdatesHandler = _ => Task.FromResult(
            ModUpdateCheckResult.Success(2, 2, []));

        await context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);

        Assert.Empty(context.ViewModel.ModrinthUpdates);
        Assert.False(context.ViewModel.HasModrinthUpdates);
        Assert.True(context.ViewModel.HasModrinthUpdateMessage);
        Assert.False(context.ViewModel.ModrinthUpdateMessageIsError);
        Assert.Contains("未发现可用更新", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.Contains("已检查 2 个已启用 jar", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.Contains("识别 2 个 Modrinth mod", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("未发现 Modrinth mod 可用更新", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.False(context.ViewModel.IsCheckingModrinthUpdates);
        Assert.True(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckModrinthUpdatesCommand_WhenServiceReturnsFailure_ShowsErrorAndAllowsRetry()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckUpdatesHandler = _ => Task.FromResult(
            ModUpdateCheckResult.Failure("检查 Modrinth 更新失败（HTTP 500）。请稍后重试。", 1, 0));

        await context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);

        Assert.Empty(context.ViewModel.ModrinthUpdates);
        Assert.False(context.ViewModel.HasModrinthUpdates);
        Assert.True(context.ViewModel.HasModrinthUpdateMessage);
        Assert.True(context.ViewModel.ModrinthUpdateMessageIsError);
        Assert.Contains("HTTP 500", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains(context.ViewModel.Logs, line => line.IsError && line.Message.Contains("检查 Modrinth 更新失败", StringComparison.Ordinal));
        Assert.False(context.ViewModel.IsCheckingModrinthUpdates);
        Assert.True(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckModrinthUpdatesCommand_WhenServiceThrows_ShowsError()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckUpdatesHandler = _ =>
            throw new InvalidOperationException("检查 Modrinth 更新超时，请检查网络后重试。");

        await context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);

        Assert.True(context.ViewModel.HasModrinthUpdateMessage);
        Assert.True(context.ViewModel.ModrinthUpdateMessageIsError);
        Assert.Contains("检查 Modrinth 更新超时", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.False(context.ViewModel.IsCheckingModrinthUpdates);
        Assert.True(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckModrinthUpdatesCommand_RequiresOpenPanelAndSupportedLoader()
    {
        using (var closed = new HomeContext())
        {
            closed.Launcher.Versions =
            [
                TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
            ];
            closed.Java.Runtimes.Add(TestData.Java(21));
            await closed.ViewModel.OnNavigatedToAsync();

            Assert.False(closed.ViewModel.IsModsPanelOpen);
            Assert.False(closed.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
        }

        using var vanilla = new HomeContext();
        vanilla.Launcher.Versions = [TestData.Version("1.20.1")];
        vanilla.Java.Runtimes.Add(TestData.Java(17));
        await vanilla.ViewModel.OnNavigatedToAsync();
        await vanilla.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        Assert.True(vanilla.ViewModel.IsModsPanelOpen);
        Assert.False(vanilla.ViewModel.IsModrinthSupported);
        Assert.False(vanilla.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckModrinthUpdatesCommand_WhileChecking_DisablesSearchAndCheck()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        var gate = new TaskCompletionSource<ModUpdateCheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.ModCatalog.CheckUpdatesHandler = _ => gate.Task;

        var checkTask = context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => context.ViewModel.IsCheckingModrinthUpdates, "进入检查更新状态");

        Assert.Equal("检查中…", context.ViewModel.ModrinthUpdateButtonText);
        Assert.False(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
        Assert.False(context.ViewModel.SearchModrinthCommand.CanExecute(null));

        gate.SetResult(ModUpdateCheckResult.Success(1, 0, []));
        await checkTask;

        Assert.False(context.ViewModel.IsCheckingModrinthUpdates);
        Assert.Equal("检查更新", context.ViewModel.ModrinthUpdateButtonText);
        Assert.True(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
        Assert.True(context.ViewModel.SearchModrinthCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckModrinthUpdatesCommand_WhenPanelClosedBeforeResult_IsDiscarded()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        var gate = new TaskCompletionSource<ModUpdateCheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.ModCatalog.CheckUpdatesHandler = _ => gate.Task;
        var checkTask = context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => context.ViewModel.IsCheckingModrinthUpdates, "进入检查更新状态");

        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsModsPanelOpen);
        Assert.False(context.ViewModel.IsCheckingModrinthUpdates);
        gate.SetResult(ModUpdateCheckResult.Success(1, 1, [ModUpdate()]));
        await checkTask;

        Assert.Empty(context.ViewModel.ModrinthUpdates);
        Assert.False(context.ViewModel.HasModrinthUpdates);
        Assert.False(context.ViewModel.HasModrinthUpdateMessage);
    }

    [Fact]
    public async Task UpdateModrinthCommand_UpdatesFileRefreshesModsAndMarksItemUpdated()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckUpdatesHandler = _ => Task.FromResult(
            ModUpdateCheckResult.Success(1, 1, [ModUpdate()]));
        context.ModCatalog.UpdateHandler = request =>
        {
            context.InstanceService.Mods =
            [
                new ModFileInfo
                {
                    FileName = "sodium-fabric-0.7.3+mc1.21.8.jar",
                    DisplayName = "sodium-fabric-0.7.3+mc1.21.8",
                    IsEnabled = true,
                    SizeBytes = 1621285
                }
            ];
            context.InstanceService.ModCount = 1;
            return Task.FromResult(ModUpdateResult.Success(
                request.CurrentFileName,
                "sodium-fabric-0.7.3+mc1.21.8.jar",
                "mc1.21.8-0.7.3-fabric",
                "release",
                1621285));
        };
        await context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);
        var item = Assert.Single(context.ViewModel.ModrinthUpdates);

        await item.UpdateCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.UpdateCount);
        var request = context.ModCatalog.LastUpdateRequest;
        Assert.NotNull(request);
        Assert.Equal(context.Settings.Settings.GameDirectory, request!.GameDirectory);
        Assert.Equal("1.21.8-fabric-0.20.1", request.VersionId);
        Assert.Equal("1.21.8", request.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Fabric, request.Loader);
        Assert.Equal("AANobbMI", request.ProjectId);
        Assert.Equal("Sodium", request.ProjectTitle);
        Assert.Equal("sodium-fabric-0.7.2+mc1.21.8.jar", request.CurrentFileName);
        Assert.Equal("ee58562bc918993d62ca457e46b2782fbdde3aaf", request.CurrentSha1);
        Assert.Equal("c9ed2b00385ea191e81ea4da51c008755fe90a26", request.ExpectedLatestSha1);
        Assert.True(item.IsUpdated);
        Assert.False(item.IsUpdating);
        Assert.Equal("已更新", item.UpdateButtonText);
        Assert.False(item.UpdateCommand.CanExecute(null));
        Assert.False(context.ViewModel.IsInstallingModrinthMod);
        Assert.True(context.ViewModel.HasModrinthUpdateMessage);
        Assert.False(context.ViewModel.ModrinthUpdateMessageIsError);
        Assert.Contains("已更新 Sodium 至 mc1.21.8-0.7.3-fabric", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.Contains("sodium-fabric-0.7.3+mc1.21.8.jar", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.Contains("旧文件 sodium-fabric-0.7.2+mc1.21.8.jar 已移除", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.Equal(2, context.InstanceService.ListModsCount);
        Assert.True(context.ViewModel.HasMods);
        Assert.Equal("共 1 个 mod：1 个已启用，0 个已禁用。", context.ViewModel.ModsPanelSummary);
        Assert.Equal("mods：1 个", context.ViewModel.SelectedVersionModsLabel);
        Assert.Equal("sodium-fabric-0.7.3+mc1.21.8.jar", Assert.Single(context.ViewModel.Mods).FileName);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("已更新 mod Sodium", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已更新 Modrinth mod：Sodium", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UpdateModrinthCommand_WhenNewFileAlreadyPresent_ReportsItWithoutReDownload()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckUpdatesHandler = _ => Task.FromResult(
            ModUpdateCheckResult.Success(1, 1, [ModUpdate()]));
        context.ModCatalog.UpdateHandler = request => Task.FromResult(ModUpdateResult.Success(
            request.CurrentFileName,
            "sodium-fabric-0.7.3+mc1.21.8.jar",
            "mc1.21.8-0.7.3-fabric",
            "release",
            0,
            newFileAlreadyPresent: true));
        await context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);
        var item = Assert.Single(context.ViewModel.ModrinthUpdates);

        await item.UpdateCommand.ExecuteAsync(null);

        Assert.True(item.IsUpdated);
        Assert.True(context.ViewModel.HasModrinthUpdateMessage);
        Assert.False(context.ViewModel.ModrinthUpdateMessageIsError);
        Assert.Contains("已存在新文件 sodium-fabric-0.7.3+mc1.21.8.jar", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.Contains("旧文件 sodium-fabric-0.7.2+mc1.21.8.jar 已移除", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.Contains("已更新 mod Sodium", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateModrinthCommand_WhenFails_ShowsErrorRefreshesModsAndAllowsRetry()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckUpdatesHandler = _ => Task.FromResult(
            ModUpdateCheckResult.Success(1, 1, [ModUpdate()]));
        context.ModCatalog.UpdateHandler = _ => Task.FromResult(
            ModUpdateResult.Failure("该 mod 的最新版本已变化，请重新检查更新。", "sodium-fabric-0.7.2+mc1.21.8.jar"));
        await context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);
        var item = Assert.Single(context.ViewModel.ModrinthUpdates);

        await item.UpdateCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.UpdateCount);
        Assert.False(item.IsUpdated);
        Assert.False(item.IsUpdating);
        Assert.Equal("更新", item.UpdateButtonText);
        Assert.True(item.UpdateCommand.CanExecute(null));
        Assert.False(context.ViewModel.IsInstallingModrinthMod);
        Assert.True(context.ViewModel.HasModrinthUpdateMessage);
        Assert.True(context.ViewModel.ModrinthUpdateMessageIsError);
        Assert.Contains("更新 Sodium 失败", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.Contains("最新版本已变化", context.ViewModel.ModrinthUpdateMessage, StringComparison.Ordinal);
        Assert.Single(context.ViewModel.ModrinthUpdates);
        Assert.Equal(2, context.InstanceService.ListModsCount);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains(context.ViewModel.Logs, line => line.IsError && line.Message.Contains("更新 Modrinth mod 失败：Sodium", StringComparison.Ordinal));
        Assert.True(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task UpdateModrinthCommand_WhenGameRunning_IsRefused()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckUpdatesHandler = _ => Task.FromResult(
            ModUpdateCheckResult.Success(1, 1, [ModUpdate()]));
        await context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);
        var item = Assert.Single(context.ViewModel.ModrinthUpdates);
        context.ViewModel.IsGameRunning = true;

        await item.UpdateCommand.ExecuteAsync(null);

        Assert.Equal(0, context.ModCatalog.UpdateCount);
        Assert.False(item.IsUpdated);
        Assert.False(item.IsUpdating);
        Assert.False(context.ViewModel.IsInstallingModrinthMod);
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("暂不能更新 mod", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToggleMod_AfterUpdateCheck_ClearsStaleUpdateEntries()
    {
        using var context = new HomeContext();
        context.Launcher.Versions =
        [
            TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
        ];
        context.Java.Runtimes.Add(TestData.Java(21));
        context.InstanceService.Mods =
        [
            new ModFileInfo
            {
                FileName = "sodium-fabric-0.7.2+mc1.21.8.jar",
                DisplayName = "sodium-fabric-0.7.2+mc1.21.8",
                IsEnabled = true,
                SizeBytes = 1620053
            }
        ];
        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);
        context.ModCatalog.CheckUpdatesHandler = _ => Task.FromResult(
            ModUpdateCheckResult.Success(1, 1, [ModUpdate()]));
        await context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);
        Assert.Single(context.ViewModel.ModrinthUpdates);
        Assert.True(context.ViewModel.HasModrinthUpdateMessage);
        context.InstanceService.SetModHandler = (_, _, fileName, enabled) =>
        {
            var newName = enabled ? fileName : fileName + ".disabled";
            context.InstanceService.Mods =
            [
                new ModFileInfo { FileName = newName, DisplayName = "sodium", IsEnabled = enabled, SizeBytes = 1620053 }
            ];
            context.InstanceService.ModCount = enabled ? 1 : 0;
            return ModFileOperationResult.Success(newName);
        };

        await context.ViewModel.Mods[0].ToggleCommand.ExecuteAsync(null);

        Assert.Empty(context.ViewModel.ModrinthUpdates);
        Assert.False(context.ViewModel.HasModrinthUpdates);
        Assert.False(context.ViewModel.HasModrinthUpdateMessage);
        Assert.False(context.ViewModel.ModrinthUpdateMessageIsError);
    }

    [Fact]
    public async Task ToggleVersionsCommand_LoadsHistoryVersionsAndShowsDetails()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        var item = Assert.Single(context.ViewModel.ModrinthResults);
        var published = new DateTimeOffset(2025, 11, 10, 18, 49, 39, TimeSpan.Zero);
        context.ModCatalog.GetVersionsHandler = (_, _, _, _) => Task.FromResult<IReadOnlyList<ModVersionSummary>>(
        [
            ModVersion("7pwil2dy", "mc1.21.8-0.7.3-fabric", "release", "sodium-fabric-0.7.3+mc1.21.8.jar", "c9ed2b00385ea191e81ea4da51c008755fe90a26", 1621285, published),
            ModVersion("pJRT8Zxt", "mc1.21.8-0.7.2-fabric", "beta")
        ]);
        Assert.Equal("历史版本", item.ToggleVersionsButtonText);

        await item.ToggleVersionsCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.VersionListCount);
        Assert.Equal(("AANobbMI", "1.21.8", GameLoaderKind.Fabric, 10), Assert.Single(context.ModCatalog.VersionListRequests));
        Assert.True(item.IsVersionListOpen);
        Assert.False(item.IsLoadingVersions);
        Assert.True(item.HasVersions);
        Assert.False(item.HasVersionError);
        Assert.False(item.ShowVersionsEmptyHint);
        Assert.Equal("收起版本", item.ToggleVersionsButtonText);
        Assert.Equal(2, item.Versions.Count);
        var newest = item.Versions[0];
        Assert.Equal("7pwil2dy", newest.VersionId);
        Assert.Equal("mc1.21.8-0.7.3-fabric", newest.VersionNumber);
        Assert.Equal("sodium-fabric-0.7.3+mc1.21.8.jar", newest.FileName);
        Assert.Equal("正式版", newest.TypeLabel);
        Assert.Contains("正式版", newest.DetailLabel, StringComparison.Ordinal);
        Assert.Contains("1.5 MB", newest.DetailLabel, StringComparison.Ordinal);
        Assert.Contains(published.ToLocalTime().ToString("yyyy-MM-dd"), newest.DetailLabel, StringComparison.Ordinal);
        Assert.Contains("sodium-fabric-0.7.3+mc1.21.8.jar", newest.DetailLabel, StringComparison.Ordinal);
        Assert.Equal("安装", newest.InstallButtonText);
        Assert.True(newest.InstallCommand.CanExecute(null));
        var older = item.Versions[1];
        Assert.Equal("pJRT8Zxt", older.VersionId);
        Assert.Equal("测试版", older.TypeLabel);
        Assert.Contains("sodium-fabric-0.7.2+mc1.21.8.jar", older.DetailLabel, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToggleVersionsCommand_WhenNoVersions_ShowsEmptyHintAndCollapsesOnSecondToggle()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        var item = Assert.Single(context.ViewModel.ModrinthResults);
        context.ModCatalog.GetVersionsHandler = (_, _, _, _) => Task.FromResult<IReadOnlyList<ModVersionSummary>>([]);

        await item.ToggleVersionsCommand.ExecuteAsync(null);

        Assert.True(item.IsVersionListOpen);
        Assert.False(item.HasVersions);
        Assert.True(item.ShowVersionsEmptyHint);
        Assert.False(item.HasVersionError);
        Assert.False(context.ViewModel.IsInstallingModrinthMod);
        Assert.Equal("收起版本", item.ToggleVersionsButtonText);

        await item.ToggleVersionsCommand.ExecuteAsync(null);

        Assert.False(item.IsVersionListOpen);
        Assert.False(item.HasVersions);
        Assert.Equal("历史版本", item.ToggleVersionsButtonText);
        Assert.Equal(1, context.ModCatalog.VersionListCount);
    }

    [Fact]
    public async Task ToggleVersionsCommand_WhenServiceThrows_ShowsError()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        var item = Assert.Single(context.ViewModel.ModrinthResults);
        context.ModCatalog.GetVersionsHandler = (_, _, _, _) =>
            throw new InvalidOperationException("获取 Modrinth 版本列表失败（HTTP 500）。请稍后重试。");

        await item.ToggleVersionsCommand.ExecuteAsync(null);

        Assert.True(item.IsVersionListOpen);
        Assert.True(item.HasVersionError);
        Assert.Contains("HTTP 500", item.VersionError, StringComparison.Ordinal);
        Assert.False(item.HasVersions);
        Assert.False(item.IsLoadingVersions);
        Assert.False(item.ShowVersionsEmptyHint);
        Assert.Equal("收起版本", item.ToggleVersionsButtonText);
        Assert.True(item.ToggleVersionsCommand.CanExecute(null));
    }

    [Fact]
    public async Task ToggleVersionsCommand_WhenPanelClosedDuringLoad_DiscardsResult()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        var item = Assert.Single(context.ViewModel.ModrinthResults);
        var gate = new TaskCompletionSource<IReadOnlyList<ModVersionSummary>>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.ModCatalog.GetVersionsHandler = (_, _, _, _) => gate.Task;

        var loadTask = item.ToggleVersionsCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => item.IsLoadingVersions, "开始读取历史版本");
        Assert.Equal("读取中…", item.ToggleVersionsButtonText);

        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);
        Assert.False(context.ViewModel.IsModsPanelOpen);
        gate.SetResult([ModVersion()]);
        await loadTask;

        Assert.Empty(item.Versions);
        Assert.False(item.HasVersions);
        Assert.False(item.HasVersionError);
        Assert.Empty(context.ViewModel.ModrinthResults);
    }

    [Fact]
    public async Task InstallModrinthVersionCommand_InstallsSelectedVersionAndRefreshes()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        var project = Assert.Single(context.ViewModel.ModrinthResults);
        context.ModCatalog.GetVersionsHandler = (_, _, _, _) => Task.FromResult<IReadOnlyList<ModVersionSummary>>(
        [
            ModVersion("7pwil2dy", "mc1.21.8-0.7.3-fabric", "release", "sodium-fabric-0.7.3+mc1.21.8.jar", "c9ed2b00385ea191e81ea4da51c008755fe90a26", 1621285),
            ModVersion()
        ]);
        await project.ToggleVersionsCommand.ExecuteAsync(null);
        var older = project.Versions[1];
        const string oldFileName = "sodium-fabric-0.7.2+mc1.21.8.jar";
        context.ModCatalog.SpecificInstallHandler = _ =>
        {
            context.InstanceService.Mods =
            [
                new ModFileInfo { FileName = oldFileName, DisplayName = "sodium-fabric-0.7.2+mc1.21.8", IsEnabled = true, SizeBytes = 1620053 }
            ];
            context.InstanceService.ModCount = 1;
            return Task.FromResult(ModInstallResult.Success(oldFileName, "mc1.21.8-0.7.2-fabric", "release", 1620053));
        };

        await older.InstallCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.SpecificInstallCount);
        var request = Assert.Single(context.ModCatalog.SpecificInstallRequests);
        Assert.Equal(context.Settings.Settings.GameDirectory, request.GameDirectory);
        Assert.Equal("1.21.8-fabric-0.20.1", request.VersionId);
        Assert.Equal("1.21.8", request.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Fabric, request.Loader);
        Assert.Equal("AANobbMI", request.ProjectId);
        Assert.Equal("Sodium", request.ProjectTitle);
        Assert.Equal("pJRT8Zxt", request.ModVersionId);
        Assert.True(older.IsInstalled);
        Assert.False(older.IsInstalling);
        Assert.Equal("已安装", older.InstallButtonText);
        Assert.False(older.InstallCommand.CanExecute(null));
        Assert.False(project.IsInstalled);
        Assert.Equal("安装最新版", project.InstallButtonText);
        Assert.False(context.ViewModel.IsInstallingModrinthMod);
        Assert.True(context.ViewModel.HasModrinthMessage);
        Assert.False(context.ViewModel.ModrinthMessageIsError);
        Assert.Contains("已安装 Sodium mc1.21.8-0.7.2-fabric", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains(oldFileName, context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains("1.5 MB", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.HasMods);
        Assert.Equal("共 1 个 mod：1 个已启用，0 个已禁用。", context.ViewModel.ModsPanelSummary);
        Assert.Equal("mods：1 个", context.ViewModel.SelectedVersionModsLabel);
        Assert.Equal(oldFileName, Assert.Single(context.ViewModel.Mods).FileName);
        Assert.Equal(2, context.InstanceService.ListModsCount);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("已安装 mod：Sodium mc1.21.8-0.7.2-fabric", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已从 Modrinth 安装 mod：Sodium mc1.21.8-0.7.2-fabric", StringComparison.Ordinal));
        Assert.True(project.HasVersions);
        Assert.True(project.IsVersionListOpen);
    }

    [Fact]
    public async Task InstallModrinthVersionCommand_WithDependencies_ReportsAndRefreshesAllMods()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        var project = Assert.Single(context.ViewModel.ModrinthResults);
        context.ModCatalog.GetVersionsHandler = (_, _, _, _) => Task.FromResult<IReadOnlyList<ModVersionSummary>>([ModVersion()]);
        await project.ToggleVersionsCommand.ExecuteAsync(null);
        var older = Assert.Single(project.Versions);
        const string oldFileName = "sodium-fabric-0.7.2+mc1.21.8.jar";
        const string dependencyFileName = "fabric-api-0.136.1+1.21.8.jar";
        context.ModCatalog.SpecificInstallHandler = _ => Task.FromResult(ModInstallResult.Success(
            oldFileName,
            "mc1.21.8-0.7.2-fabric",
            "release",
            1620053,
            dependencies:
            [
                ModDependencyInstallResult.Success("P7dR8mSH", "Fabric API", dependencyFileName, "0.136.1+1.21.8", false)
            ]));

        await older.InstallCommand.ExecuteAsync(null);

        Assert.True(older.IsInstalled);
        Assert.Contains("必需依赖：Fabric API 0.136.1+1.21.8", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains("可选/嵌入依赖不会自动安装", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("已安装 mod：Sodium mc1.21.8-0.7.2-fabric（含 1 个必需依赖）", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已从 Modrinth 安装必需依赖：Fabric API 0.136.1+1.21.8", StringComparison.Ordinal));
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已从 Modrinth 安装 mod：Sodium mc1.21.8-0.7.2-fabric", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InstallModrinthVersionCommand_WhenFails_ShowsErrorAndAllowsRetry()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        var project = Assert.Single(context.ViewModel.ModrinthResults);
        context.ModCatalog.GetVersionsHandler = (_, _, _, _) => Task.FromResult<IReadOnlyList<ModVersionSummary>>([ModVersion()]);
        await project.ToggleVersionsCommand.ExecuteAsync(null);
        var older = Assert.Single(project.Versions);
        context.ModCatalog.SpecificInstallHandler = _ => Task.FromResult(
            ModInstallResult.Failure("下载 mod 失败（HTTP 404）。请稍后重试。"));

        await older.InstallCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.SpecificInstallCount);
        Assert.False(older.IsInstalled);
        Assert.False(older.IsInstalling);
        Assert.True(older.InstallCommand.CanExecute(null));
        Assert.Equal("安装", older.InstallButtonText);
        Assert.False(context.ViewModel.IsInstallingModrinthMod);
        Assert.True(context.ViewModel.HasModrinthMessage);
        Assert.True(context.ViewModel.ModrinthMessageIsError);
        Assert.Contains("安装 Sodium 失败", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains("HTTP 404", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("安装 mod 失败", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.IsError && line.Message.Contains("安装 Modrinth mod 失败：Sodium", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InstallModrinthVersionCommand_WhenGameRunning_IsRefused()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        var project = Assert.Single(context.ViewModel.ModrinthResults);
        context.ModCatalog.GetVersionsHandler = (_, _, _, _) => Task.FromResult<IReadOnlyList<ModVersionSummary>>([ModVersion()]);
        await project.ToggleVersionsCommand.ExecuteAsync(null);
        var older = Assert.Single(project.Versions);
        context.ViewModel.IsGameRunning = true;

        await older.InstallCommand.ExecuteAsync(null);

        Assert.Equal(0, context.ModCatalog.SpecificInstallCount);
        Assert.False(older.IsInstalled);
        Assert.False(older.IsInstalling);
        Assert.False(context.ViewModel.IsInstallingModrinthMod);
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("暂不能安装 mod", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchModrinthCommand_WhenNewSearch_ClosesAndResetsVersionLists()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        var oldItem = Assert.Single(context.ViewModel.ModrinthResults);
        context.ModCatalog.GetVersionsHandler = (_, _, _, _) => Task.FromResult<IReadOnlyList<ModVersionSummary>>([ModVersion()]);
        await oldItem.ToggleVersionsCommand.ExecuteAsync(null);
        Assert.True(oldItem.IsVersionListOpen);
        context.ModCatalog.SearchResults = [ModrinthProject(id: "gvQqBUqZ", title: "Lithium")];

        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);

        var newItem = Assert.Single(context.ViewModel.ModrinthResults);
        Assert.Equal("Lithium", newItem.Title);
        Assert.False(newItem.IsVersionListOpen);
        Assert.Empty(newItem.Versions);
        Assert.False(oldItem.IsVersionListOpen);
        Assert.False(oldItem.IsLoadingVersions);
    }

    [Fact]
    public async Task ToggleVersionsCommand_WhenAnotherProjectOpened_ClosesPreviousList()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.SearchResults =
        [
            ModrinthProject(),
            ModrinthProject(id: "gvQqBUqZ", title: "Lithium")
        ];
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        Assert.Equal(2, context.ViewModel.ModrinthResults.Count);
        context.ModCatalog.GetVersionsHandler = (projectId, _, _, _) => Task.FromResult<IReadOnlyList<ModVersionSummary>>(
            [ModVersion(versionId: "ver-" + projectId)]);
        var sodium = context.ViewModel.ModrinthResults[0];
        var lithium = context.ViewModel.ModrinthResults[1];

        await sodium.ToggleVersionsCommand.ExecuteAsync(null);
        await lithium.ToggleVersionsCommand.ExecuteAsync(null);

        Assert.False(sodium.IsVersionListOpen);
        Assert.False(sodium.IsLoadingVersions);
        Assert.True(lithium.IsVersionListOpen);
        Assert.Single(lithium.Versions);
        Assert.Equal("ver-gvQqBUqZ", Assert.Single(lithium.Versions).VersionId);
        Assert.Equal(("gvQqBUqZ", "1.21.8", GameLoaderKind.Fabric, 10), context.ModCatalog.VersionListRequests[^1]);
    }

    private static ModDuplicateFile DupFile(
        string fileName,
        string versionNumber,
        string versionType = "release",
        string versionId = "ver",
        DateTimeOffset? publishedAt = null) => new()
    {
        FileName = fileName,
        VersionNumber = versionNumber,
        VersionType = versionType,
        VersionId = versionId,
        PublishedAt = publishedAt
    };

    private static ModDuplicateGroup DupGroup(
        string projectId = "AANobbMI",
        string title = "Sodium",
        IReadOnlyList<ModDuplicateFile>? files = null) => new()
    {
        ProjectId = projectId,
        ProjectTitle = title,
        Files = files ??
        [
            DupFile("sodium-fabric-0.7.3+mc1.21.8.jar", "mc1.21.8-0.7.3-fabric", "release", "7pwil2dy", new DateTimeOffset(2025, 11, 10, 18, 49, 39, TimeSpan.Zero)),
            DupFile("sodium-fabric-0.7.2+mc1.21.8.jar", "mc1.21.8-0.7.2-fabric", "beta", "pJRT8Zxt", new DateTimeOffset(2025, 10, 9, 20, 37, 15, TimeSpan.Zero))
        ]
    };

    [Fact]
    public async Task CheckDuplicatesCommand_ListsGroupsWithVersionDetails()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDuplicatesHandler = _ => Task.FromResult(
            ModDuplicateCheckResult.Success(3, 3, [DupGroup()]));
        Assert.True(context.ViewModel.CheckModrinthDuplicatesCommand.CanExecute(null));
        Assert.Equal("检测重复 mod", context.ViewModel.ModrinthDuplicateButtonText);

        await context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.CheckDuplicatesCount);
        var request = context.ModCatalog.LastDuplicateCheckRequest;
        Assert.NotNull(request);
        Assert.Equal(context.Settings.Settings.GameDirectory, request!.GameDirectory);
        Assert.Equal("1.21.8-fabric-0.20.1", request.VersionId);
        Assert.Empty(context.InstanceService.DeleteModRequests);
        var group = Assert.Single(context.ViewModel.ModrinthDuplicates);
        Assert.Equal("Sodium", group.Title);
        Assert.Equal("AANobbMI", group.ProjectId);
        Assert.Equal("同时启用 2 个版本", group.SummaryLabel);
        Assert.Equal(2, group.Files.Count);
        var newest = group.Files[0];
        Assert.Equal("mc1.21.8-0.7.3-fabric", newest.VersionNumber);
        Assert.Equal("正式版", newest.TypeLabel);
        Assert.Equal("sodium-fabric-0.7.3+mc1.21.8.jar", newest.FileName);
        Assert.Contains("mc1.21.8-0.7.3-fabric", newest.DetailLabel, StringComparison.Ordinal);
        Assert.Contains("正式版", newest.DetailLabel, StringComparison.Ordinal);
        Assert.Contains("sodium-fabric-0.7.3+mc1.21.8.jar", newest.DetailLabel, StringComparison.Ordinal);
        Assert.Contains(
            new DateTimeOffset(2025, 11, 10, 18, 49, 39, TimeSpan.Zero).ToLocalTime().ToString("yyyy-MM-dd"),
            newest.DetailLabel,
            StringComparison.Ordinal);
        var older = group.Files[1];
        Assert.Equal("mc1.21.8-0.7.2-fabric", older.VersionNumber);
        Assert.Equal("测试版", older.TypeLabel);
        Assert.True(context.ViewModel.HasModrinthDuplicates);
        Assert.True(context.ViewModel.HasModrinthDuplicateMessage);
        Assert.False(context.ViewModel.ModrinthDuplicateMessageIsError);
        Assert.Contains("发现 1 组重复 mod", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.Contains("已扫描 3 个已启用 jar", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.Contains("识别 3 个 Modrinth mod", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("发现 1 组重复 mod", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("Modrinth 重复 mod 检查完成", StringComparison.Ordinal));
        Assert.False(context.ViewModel.IsCheckingModrinthDuplicates);
        Assert.Equal("检测重复 mod", context.ViewModel.ModrinthDuplicateButtonText);
        Assert.True(context.ViewModel.CheckModrinthDuplicatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckDuplicatesCommand_WhenNoDuplicates_ReportsScannedCounts()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDuplicatesHandler = _ => Task.FromResult(
            ModDuplicateCheckResult.Success(2, 2, []));

        await context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);

        Assert.Empty(context.ViewModel.ModrinthDuplicates);
        Assert.False(context.ViewModel.HasModrinthDuplicates);
        Assert.True(context.ViewModel.HasModrinthDuplicateMessage);
        Assert.False(context.ViewModel.ModrinthDuplicateMessageIsError);
        Assert.Contains("未发现重复 mod", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.Contains("已扫描 2 个已启用 jar", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.Contains("识别 2 个 Modrinth mod", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Equal("未发现重复 mod。", context.ViewModel.StatusMessage);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("Modrinth 重复 mod 检查完成：未发现重复", StringComparison.Ordinal));
        Assert.False(context.ViewModel.IsCheckingModrinthDuplicates);
    }

    [Fact]
    public async Task CheckDuplicatesCommand_WhenServiceReturnsFailure_ShowsErrorAndAllowsRetry()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDuplicatesHandler = _ => Task.FromResult(
            ModDuplicateCheckResult.Failure("检查 Modrinth 重复 mod 失败（HTTP 500）。请稍后重试。", 2, 0));

        await context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);

        Assert.Empty(context.ViewModel.ModrinthDuplicates);
        Assert.False(context.ViewModel.HasModrinthDuplicates);
        Assert.True(context.ViewModel.HasModrinthDuplicateMessage);
        Assert.True(context.ViewModel.ModrinthDuplicateMessageIsError);
        Assert.Contains("HTTP 500", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains(context.ViewModel.Logs, line => line.IsError && line.Message.Contains("检查 Modrinth 重复 mod 失败", StringComparison.Ordinal));
        Assert.False(context.ViewModel.IsCheckingModrinthDuplicates);
        Assert.True(context.ViewModel.CheckModrinthDuplicatesCommand.CanExecute(null));

        context.ModCatalog.CheckDuplicatesHandler = _ => Task.FromResult(
            ModDuplicateCheckResult.Success(2, 2, [DupGroup()]));
        await context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);

        Assert.Equal(2, context.ModCatalog.CheckDuplicatesCount);
        Assert.Single(context.ViewModel.ModrinthDuplicates);
        Assert.True(context.ViewModel.HasModrinthDuplicates);
        Assert.False(context.ViewModel.ModrinthDuplicateMessageIsError);
        Assert.Contains("发现 1 组重复 mod", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckDuplicatesCommand_WhenServiceThrows_ShowsError()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDuplicatesHandler = _ =>
            throw new InvalidOperationException("检查 Modrinth 重复 mod 超时，请检查网络后重试。");

        await context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);

        Assert.True(context.ViewModel.HasModrinthDuplicateMessage);
        Assert.True(context.ViewModel.ModrinthDuplicateMessageIsError);
        Assert.Contains("检查 Modrinth 重复 mod 超时", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.False(context.ViewModel.IsCheckingModrinthDuplicates);
        Assert.True(context.ViewModel.CheckModrinthDuplicatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckDuplicatesCommand_RequiresOpenPanelAndSupportedLoader()
    {
        using (var closed = new HomeContext())
        {
            closed.Launcher.Versions =
            [
                TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
            ];
            closed.Java.Runtimes.Add(TestData.Java(21));
            await closed.ViewModel.OnNavigatedToAsync();

            Assert.False(closed.ViewModel.IsModsPanelOpen);
            Assert.False(closed.ViewModel.CheckModrinthDuplicatesCommand.CanExecute(null));
        }

        using var vanilla = new HomeContext();
        vanilla.Launcher.Versions = [TestData.Version("1.20.1")];
        vanilla.Java.Runtimes.Add(TestData.Java(17));
        await vanilla.ViewModel.OnNavigatedToAsync();
        await vanilla.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        Assert.True(vanilla.ViewModel.IsModsPanelOpen);
        Assert.False(vanilla.ViewModel.IsModrinthSupported);
        Assert.False(vanilla.ViewModel.CheckModrinthDuplicatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckDuplicatesCommand_WhileChecking_DisablesSearchUpdateAndDuplicate()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        var gate = new TaskCompletionSource<ModDuplicateCheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.ModCatalog.CheckDuplicatesHandler = _ => gate.Task;

        var checkTask = context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => context.ViewModel.IsCheckingModrinthDuplicates, "进入重复 mod 检测状态");

        Assert.Equal("检测中…", context.ViewModel.ModrinthDuplicateButtonText);
        Assert.False(context.ViewModel.CheckModrinthDuplicatesCommand.CanExecute(null));
        Assert.False(context.ViewModel.SearchModrinthCommand.CanExecute(null));
        Assert.False(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));

        gate.SetResult(ModDuplicateCheckResult.Success(1, 0, []));
        await checkTask;

        Assert.False(context.ViewModel.IsCheckingModrinthDuplicates);
        Assert.Equal("检测重复 mod", context.ViewModel.ModrinthDuplicateButtonText);
        Assert.True(context.ViewModel.CheckModrinthDuplicatesCommand.CanExecute(null));
        Assert.True(context.ViewModel.SearchModrinthCommand.CanExecute(null));
        Assert.True(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckDuplicatesCommand_WhenPanelClosedBeforeResult_IsDiscarded()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        var gate = new TaskCompletionSource<ModDuplicateCheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.ModCatalog.CheckDuplicatesHandler = _ => gate.Task;
        var checkTask = context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => context.ViewModel.IsCheckingModrinthDuplicates, "进入重复 mod 检测状态");

        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsModsPanelOpen);
        Assert.False(context.ViewModel.IsCheckingModrinthDuplicates);
        gate.SetResult(ModDuplicateCheckResult.Success(2, 2, [DupGroup()]));
        await checkTask;

        Assert.Empty(context.ViewModel.ModrinthDuplicates);
        Assert.False(context.ViewModel.HasModrinthDuplicates);
        Assert.False(context.ViewModel.HasModrinthDuplicateMessage);
    }

    [Fact]
    public async Task DeleteDuplicateModFile_ConfirmsThenRemovesFileGroupAndStaleUpdate()
    {
        using var context = new HomeContext();
        context.Launcher.Versions =
        [
            TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
        ];
        context.Java.Runtimes.Add(TestData.Java(21));
        context.InstanceService.Mods =
        [
            new ModFileInfo { FileName = "sodium-fabric-0.7.3+mc1.21.8.jar", DisplayName = "sodium-fabric-0.7.3+mc1.21.8", IsEnabled = true, SizeBytes = 1621285 },
            new ModFileInfo { FileName = "sodium-fabric-0.7.2+mc1.21.8.jar", DisplayName = "sodium-fabric-0.7.2+mc1.21.8", IsEnabled = true, SizeBytes = 1620053 }
        ];
        context.InstanceService.ModCount = 2;
        context.InstanceService.DeleteModHandler = (_, _, fileName) =>
        {
            context.InstanceService.Mods = context.InstanceService.Mods.Where(mod => mod.FileName != fileName).ToList();
            context.InstanceService.ModCount = context.InstanceService.Mods.Count;
            return ModFileOperationResult.Success(fileName);
        };
        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);
        context.ModCatalog.CheckDuplicatesHandler = _ => Task.FromResult(
            ModDuplicateCheckResult.Success(2, 2, [DupGroup()]));
        await context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);
        context.ModCatalog.CheckUpdatesHandler = _ => Task.FromResult(
            ModUpdateCheckResult.Success(2, 2, [ModUpdate()]));
        await context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);
        Assert.Single(context.ViewModel.ModrinthUpdates);
        var group = Assert.Single(context.ViewModel.ModrinthDuplicates);
        var older = group.Files[1];
        Assert.Equal("sodium-fabric-0.7.2+mc1.21.8.jar", older.FileName);

        await older.RequestDeleteCommand.ExecuteAsync(null);
        Assert.True(older.IsConfirmingDelete);
        Assert.False(group.Files[0].IsConfirmingDelete);
        Assert.Empty(context.InstanceService.DeleteModRequests);
        older.CancelDeleteCommand.Execute(null);
        Assert.False(older.IsConfirmingDelete);

        await older.RequestDeleteCommand.ExecuteAsync(null);
        await older.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.Equal(
            [(context.Settings.Settings.GameDirectory, "1.21.8-fabric-0.20.1", "sodium-fabric-0.7.2+mc1.21.8.jar")],
            context.InstanceService.DeleteModRequests);
        Assert.Empty(context.ViewModel.ModrinthDuplicates);
        Assert.False(context.ViewModel.HasModrinthDuplicates);
        Assert.True(context.ViewModel.HasModrinthDuplicateMessage);
        Assert.False(context.ViewModel.ModrinthDuplicateMessageIsError);
        Assert.Contains("已删除重复 mod 文件 sodium-fabric-0.7.2+mc1.21.8.jar", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.Contains("Sodium 仅保留 sodium-fabric-0.7.3+mc1.21.8.jar", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.Empty(context.ViewModel.ModrinthUpdates);
        Assert.False(context.ViewModel.HasModrinthUpdates);
        Assert.False(context.ViewModel.HasModrinthUpdateMessage);
        var remainingMod = Assert.Single(context.ViewModel.Mods);
        Assert.Equal("sodium-fabric-0.7.3+mc1.21.8", remainingMod.DisplayName);
        Assert.Equal("mods：1 个", context.ViewModel.SelectedVersionModsLabel);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Equal("已删除重复 mod 文件 sodium-fabric-0.7.2+mc1.21.8.jar。", context.ViewModel.StatusMessage);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已删除重复 mod 文件：sodium-fabric-0.7.2+mc1.21.8.jar", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DeleteDuplicateModFile_WithThreeVersions_KeepsGroupAndUpdatesSummary()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        var files = new List<ModDuplicateFile>
        {
            DupFile("sodium-fabric-0.7.3+mc1.21.8.jar", "mc1.21.8-0.7.3-fabric", "release", "7pwil2dy", new DateTimeOffset(2025, 11, 10, 18, 49, 39, TimeSpan.Zero)),
            DupFile("sodium-fabric-0.7.2+mc1.21.8.jar", "mc1.21.8-0.7.2-fabric", "release", "pJRT8Zxt", new DateTimeOffset(2025, 10, 9, 20, 37, 15, TimeSpan.Zero)),
            DupFile("sodium-fabric-0.7.0+mc1.21.8.jar", "mc1.21.8-0.7.0-fabric", "release", "24jH02Sf", new DateTimeOffset(2025, 9, 30, 15, 7, 1, TimeSpan.Zero))
        };
        context.ModCatalog.CheckDuplicatesHandler = _ => Task.FromResult(
            ModDuplicateCheckResult.Success(3, 3, [DupGroup(files: files)]));
        await context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);
        var group = Assert.Single(context.ViewModel.ModrinthDuplicates);
        Assert.Equal("同时启用 3 个版本", group.SummaryLabel);

        var middle = group.Files[1];
        await middle.RequestDeleteCommand.ExecuteAsync(null);
        await middle.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.Equal(
            [(context.Settings.Settings.GameDirectory, "1.21.8-fabric-0.20.1", "sodium-fabric-0.7.2+mc1.21.8.jar")],
            context.InstanceService.DeleteModRequests);
        var remainingGroup = Assert.Single(context.ViewModel.ModrinthDuplicates);
        Assert.Equal(2, remainingGroup.Files.Count);
        Assert.Equal("同时启用 2 个版本", remainingGroup.SummaryLabel);
        Assert.True(context.ViewModel.HasModrinthDuplicates);
        Assert.Contains("Sodium 仍有 2 个版本", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsSuccess);
    }

    [Fact]
    public async Task DeleteDuplicateModFile_WhenDeleteFails_ShowsErrorAndKeepsFile()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDuplicatesHandler = _ => Task.FromResult(
            ModDuplicateCheckResult.Success(2, 2, [DupGroup()]));
        await context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);
        var group = Assert.Single(context.ViewModel.ModrinthDuplicates);
        var older = group.Files[1];
        context.InstanceService.DeleteModHandler = (_, _, _) =>
            ModFileOperationResult.Failure("无法删除该 mod 文件：测试。");

        await older.RequestDeleteCommand.ExecuteAsync(null);
        await older.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.Single(context.InstanceService.DeleteModRequests);
        Assert.Same(group, Assert.Single(context.ViewModel.ModrinthDuplicates));
        Assert.Equal(2, group.Files.Count);
        Assert.False(older.IsConfirmingDelete);
        Assert.True(context.ViewModel.HasModrinthDuplicates);
        Assert.True(context.ViewModel.HasModrinthDuplicateMessage);
        Assert.True(context.ViewModel.ModrinthDuplicateMessageIsError);
        Assert.Contains("删除重复 mod 文件 sodium-fabric-0.7.2+mc1.21.8.jar 失败", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.Contains("测试", context.ViewModel.ModrinthDuplicateMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains(context.ViewModel.Logs, line => line.IsError && line.Message.Contains("删除重复 mod 文件失败", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DeleteDuplicateModFile_WhenGameRunning_IsRefused()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDuplicatesHandler = _ => Task.FromResult(
            ModDuplicateCheckResult.Success(2, 2, [DupGroup()]));
        await context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);
        var group = Assert.Single(context.ViewModel.ModrinthDuplicates);
        var older = group.Files[1];
        context.ViewModel.IsGameRunning = true;

        await older.RequestDeleteCommand.ExecuteAsync(null);
        await older.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.Empty(context.InstanceService.DeleteModRequests);
        Assert.Same(group, Assert.Single(context.ViewModel.ModrinthDuplicates));
        Assert.Equal(2, group.Files.Count);
        Assert.False(older.IsConfirmingDelete);
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("暂不能删除 mod", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToggleMod_AfterDuplicateCheck_ClearsStaleDuplicateEntries()
    {
        using var context = new HomeContext();
        context.Launcher.Versions =
        [
            TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
        ];
        context.Java.Runtimes.Add(TestData.Java(21));
        context.InstanceService.Mods =
        [
            new ModFileInfo { FileName = "sodium-fabric-0.7.3+mc1.21.8.jar", DisplayName = "sodium-fabric-0.7.3+mc1.21.8", IsEnabled = true, SizeBytes = 1621285 },
            new ModFileInfo { FileName = "sodium-fabric-0.7.2+mc1.21.8.jar", DisplayName = "sodium-fabric-0.7.2+mc1.21.8", IsEnabled = true, SizeBytes = 1620053 }
        ];
        context.InstanceService.ModCount = 2;
        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);
        context.ModCatalog.CheckDuplicatesHandler = _ => Task.FromResult(
            ModDuplicateCheckResult.Success(2, 2, [DupGroup()]));
        await context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);
        Assert.Single(context.ViewModel.ModrinthDuplicates);
        Assert.True(context.ViewModel.HasModrinthDuplicates);
        Assert.True(context.ViewModel.HasModrinthDuplicateMessage);
        context.InstanceService.SetModHandler = (_, _, fileName, enabled) =>
        {
            var newName = enabled ? fileName : fileName + ".disabled";
            context.InstanceService.Mods =
            [
                new ModFileInfo { FileName = newName, DisplayName = "sodium", IsEnabled = enabled, SizeBytes = 1620053 }
            ];
            context.InstanceService.ModCount = enabled ? 1 : 0;
            return ModFileOperationResult.Success(newName);
        };

        await context.ViewModel.Mods[0].ToggleCommand.ExecuteAsync(null);

        Assert.Empty(context.ViewModel.ModrinthDuplicates);
        Assert.False(context.ViewModel.HasModrinthDuplicates);
        Assert.False(context.ViewModel.HasModrinthDuplicateMessage);
        Assert.False(context.ViewModel.ModrinthDuplicateMessageIsError);
    }

    private static ModMissingDependency MissingDependency(
        string projectId = "AANobbMI",
        string title = "Sodium",
        string? pinnedVersionId = "pJRT8Zxt",
        IReadOnlyList<string>? requiredByFiles = null) => new()
    {
        ProjectId = projectId,
        ProjectTitle = title,
        PinnedVersionId = pinnedVersionId,
        RequiredByFiles = requiredByFiles ?? ["iris-fabric-1.9.6+mc1.21.8.jar"]
    };

    [Fact]
    public async Task CheckDependenciesCommand_ListsMissingDependenciesWithPinnedVersionAndRequiredBy()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDependenciesHandler = _ => Task.FromResult(
            ModDependencyCheckResult.Success(2, 2, [MissingDependency()]));
        Assert.True(context.ViewModel.CheckModrinthDependenciesCommand.CanExecute(null));
        Assert.Equal("检查依赖", context.ViewModel.ModrinthDependencyButtonText);

        await context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.CheckDependenciesCount);
        var request = context.ModCatalog.LastDependencyCheckRequest;
        Assert.NotNull(request);
        Assert.Equal(context.Settings.Settings.GameDirectory, request!.GameDirectory);
        Assert.Equal("1.21.8-fabric-0.20.1", request.VersionId);
        Assert.Equal("1.21.8", request.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Fabric, request.Loader);
        var item = Assert.Single(context.ViewModel.ModrinthMissingDependencies);
        Assert.Equal("AANobbMI", item.ProjectId);
        Assert.Equal("Sodium", item.Title);
        Assert.Equal("pJRT8Zxt", item.PinnedVersionId);
        Assert.Equal("被 iris-fabric-1.9.6+mc1.21.8.jar 依赖（固定版本 pJRT8Zxt）", item.RequiredByLabel);
        Assert.Equal("安装", item.InstallButtonText);
        Assert.True(item.InstallCommand.CanExecute(null));
        Assert.True(context.ViewModel.HasModrinthMissingDependencies);
        Assert.True(context.ViewModel.HasModrinthDependencyMessage);
        Assert.False(context.ViewModel.ModrinthDependencyMessageIsError);
        Assert.Contains("发现 1 个缺失的必需依赖", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
        Assert.Contains("已扫描 2 个已启用 jar", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
        Assert.Contains("识别 2 个 Modrinth mod", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Equal("发现 1 个缺失的必需依赖。", context.ViewModel.StatusMessage);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("Modrinth 依赖检查完成", StringComparison.Ordinal));
        Assert.False(context.ViewModel.IsCheckingModrinthDependencies);
        Assert.Equal("检查依赖", context.ViewModel.ModrinthDependencyButtonText);
        Assert.True(context.ViewModel.CheckModrinthDependenciesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckDependenciesCommand_WithoutPinnedVersion_ListsAllRequiringFiles()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDependenciesHandler = _ => Task.FromResult(
            ModDependencyCheckResult.Success(2, 2, [MissingDependency(pinnedVersionId: null, requiredByFiles: ["alpha-mod.jar", "beta-mod.jar"])]));

        await context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);

        var item = Assert.Single(context.ViewModel.ModrinthMissingDependencies);
        Assert.Null(item.PinnedVersionId);
        Assert.Equal("被 alpha-mod.jar、beta-mod.jar 依赖", item.RequiredByLabel);
    }

    [Fact]
    public async Task CheckDependenciesCommand_WhenNoneMissing_ReportsScannedCounts()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDependenciesHandler = _ => Task.FromResult(
            ModDependencyCheckResult.Success(2, 2, []));

        await context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);

        Assert.Empty(context.ViewModel.ModrinthMissingDependencies);
        Assert.False(context.ViewModel.HasModrinthMissingDependencies);
        Assert.True(context.ViewModel.HasModrinthDependencyMessage);
        Assert.False(context.ViewModel.ModrinthDependencyMessageIsError);
        Assert.Contains("未发现缺失的必需依赖", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
        Assert.Contains("已扫描 2 个已启用 jar", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
        Assert.Contains("识别 2 个 Modrinth mod", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Equal("未发现缺失的依赖。", context.ViewModel.StatusMessage);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("Modrinth 依赖检查完成：未发现缺失的必需依赖", StringComparison.Ordinal));
        Assert.False(context.ViewModel.IsCheckingModrinthDependencies);
    }

    [Fact]
    public async Task CheckDependenciesCommand_WhenServiceReturnsFailure_ShowsErrorAndAllowsRetry()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDependenciesHandler = _ => Task.FromResult(
            ModDependencyCheckResult.Failure("检查 Modrinth 依赖失败（HTTP 500）。请稍后重试。", 2, 0));

        await context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);

        Assert.Empty(context.ViewModel.ModrinthMissingDependencies);
        Assert.False(context.ViewModel.HasModrinthMissingDependencies);
        Assert.True(context.ViewModel.HasModrinthDependencyMessage);
        Assert.True(context.ViewModel.ModrinthDependencyMessageIsError);
        Assert.Contains("HTTP 500", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains(context.ViewModel.Logs, line => line.IsError && line.Message.Contains("检查 Modrinth 依赖失败", StringComparison.Ordinal));
        Assert.False(context.ViewModel.IsCheckingModrinthDependencies);
        Assert.True(context.ViewModel.CheckModrinthDependenciesCommand.CanExecute(null));

        context.ModCatalog.CheckDependenciesHandler = _ => Task.FromResult(
            ModDependencyCheckResult.Success(1, 1, [MissingDependency()]));
        await context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);

        Assert.Equal(2, context.ModCatalog.CheckDependenciesCount);
        Assert.Single(context.ViewModel.ModrinthMissingDependencies);
        Assert.True(context.ViewModel.HasModrinthMissingDependencies);
        Assert.False(context.ViewModel.ModrinthDependencyMessageIsError);
        Assert.Contains("发现 1 个缺失的必需依赖", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckDependenciesCommand_WhenServiceThrows_ShowsError()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDependenciesHandler = _ =>
            throw new InvalidOperationException("检查 Modrinth 依赖超时，请检查网络后重试。");

        await context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);

        Assert.True(context.ViewModel.HasModrinthDependencyMessage);
        Assert.True(context.ViewModel.ModrinthDependencyMessageIsError);
        Assert.Contains("检查 Modrinth 依赖超时", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.False(context.ViewModel.IsCheckingModrinthDependencies);
        Assert.True(context.ViewModel.CheckModrinthDependenciesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckDependenciesCommand_RequiresOpenPanelAndSupportedLoader()
    {
        using (var closed = new HomeContext())
        {
            closed.Launcher.Versions =
            [
                TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
            ];
            closed.Java.Runtimes.Add(TestData.Java(21));
            await closed.ViewModel.OnNavigatedToAsync();

            Assert.False(closed.ViewModel.IsModsPanelOpen);
            Assert.False(closed.ViewModel.CheckModrinthDependenciesCommand.CanExecute(null));
        }

        using var vanilla = new HomeContext();
        vanilla.Launcher.Versions = [TestData.Version("1.20.1")];
        vanilla.Java.Runtimes.Add(TestData.Java(17));
        await vanilla.ViewModel.OnNavigatedToAsync();
        await vanilla.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        Assert.True(vanilla.ViewModel.IsModsPanelOpen);
        Assert.False(vanilla.ViewModel.IsModrinthSupported);
        Assert.False(vanilla.ViewModel.CheckModrinthDependenciesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckDependenciesCommand_WhileChecking_DisablesSearchUpdateDuplicatesAndDependencies()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        var gate = new TaskCompletionSource<ModDependencyCheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.ModCatalog.CheckDependenciesHandler = _ => gate.Task;

        var checkTask = context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => context.ViewModel.IsCheckingModrinthDependencies, "进入依赖检查状态");

        Assert.Equal("检测中…", context.ViewModel.ModrinthDependencyButtonText);
        Assert.False(context.ViewModel.CheckModrinthDependenciesCommand.CanExecute(null));
        Assert.False(context.ViewModel.SearchModrinthCommand.CanExecute(null));
        Assert.False(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
        Assert.False(context.ViewModel.CheckModrinthDuplicatesCommand.CanExecute(null));

        gate.SetResult(ModDependencyCheckResult.Success(1, 0, []));
        await checkTask;

        Assert.False(context.ViewModel.IsCheckingModrinthDependencies);
        Assert.Equal("检查依赖", context.ViewModel.ModrinthDependencyButtonText);
        Assert.True(context.ViewModel.CheckModrinthDependenciesCommand.CanExecute(null));
        Assert.True(context.ViewModel.SearchModrinthCommand.CanExecute(null));
        Assert.True(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
        Assert.True(context.ViewModel.CheckModrinthDuplicatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task CheckDependenciesCommand_WhenPanelClosedBeforeResult_IsDiscarded()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        var gate = new TaskCompletionSource<ModDependencyCheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        context.ModCatalog.CheckDependenciesHandler = _ => gate.Task;
        var checkTask = context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => context.ViewModel.IsCheckingModrinthDependencies, "进入依赖检查状态");

        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsModsPanelOpen);
        Assert.False(context.ViewModel.IsCheckingModrinthDependencies);
        gate.SetResult(ModDependencyCheckResult.Success(1, 1, [MissingDependency()]));
        await checkTask;

        Assert.Empty(context.ViewModel.ModrinthMissingDependencies);
        Assert.False(context.ViewModel.HasModrinthMissingDependencies);
        Assert.False(context.ViewModel.HasModrinthDependencyMessage);
    }

    [Fact]
    public async Task InstallMissingDependencyCommand_InstallsPinnedDependencyAndRefreshes()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDuplicatesHandler = _ => Task.FromResult(
            ModDuplicateCheckResult.Success(2, 2, [DupGroup()]));
        await context.ViewModel.CheckModrinthDuplicatesCommand.ExecuteAsync(null);
        context.ModCatalog.CheckUpdatesHandler = _ => Task.FromResult(
            ModUpdateCheckResult.Success(2, 2, [ModUpdate()]));
        await context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);
        context.ModCatalog.CheckDependenciesHandler = _ => Task.FromResult(
            ModDependencyCheckResult.Success(1, 1, [MissingDependency()]));
        await context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);
        Assert.Single(context.ViewModel.ModrinthDuplicates);
        Assert.Single(context.ViewModel.ModrinthUpdates);
        var missing = Assert.Single(context.ViewModel.ModrinthMissingDependencies);
        var listModsBefore = context.InstanceService.ListModsCount;
        context.InstanceService.ModCount = 2;
        context.ModCatalog.InstallMissingDependencyHandler = _ => Task.FromResult(
            ModInstallResult.Success("sodium-fabric-0.7.2+mc1.21.8.jar", "mc1.21.8-0.7.2-fabric", "release", 1620053));

        await missing.InstallCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.InstallMissingDependencyCount);
        var request = context.ModCatalog.LastMissingDependencyInstallRequest;
        Assert.NotNull(request);
        Assert.Equal(context.Settings.Settings.GameDirectory, request!.GameDirectory);
        Assert.Equal("1.21.8-fabric-0.20.1", request.VersionId);
        Assert.Equal("1.21.8", request.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Fabric, request.Loader);
        Assert.Equal("AANobbMI", request.ProjectId);
        Assert.Equal("Sodium", request.ProjectTitle);
        Assert.Equal("pJRT8Zxt", request.PinnedVersionId);
        Assert.True(missing.IsInstalled);
        Assert.False(missing.IsInstalling);
        Assert.Equal("已安装", missing.InstallButtonText);
        Assert.False(missing.InstallCommand.CanExecute(null));
        Assert.True(context.ViewModel.HasModrinthDependencyMessage);
        Assert.False(context.ViewModel.ModrinthDependencyMessageIsError);
        Assert.Equal("已安装缺失依赖 Sodium mc1.21.8-0.7.2-fabric（sodium-fabric-0.7.2+mc1.21.8.jar，1.5 MB）。", context.ViewModel.ModrinthDependencyMessage);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Equal("已安装缺失依赖：Sodium mc1.21.8-0.7.2-fabric。", context.ViewModel.StatusMessage);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已从 Modrinth 安装缺失依赖：Sodium mc1.21.8-0.7.2-fabric", StringComparison.Ordinal));
        Assert.Equal(listModsBefore + 1, context.InstanceService.ListModsCount);
        Assert.Equal("mods：2 个", context.ViewModel.SelectedVersionModsLabel);
        // 安装后清理过期的重复与更新状态，但保留依赖结果（该项标记为已安装）。
        Assert.Empty(context.ViewModel.ModrinthUpdates);
        Assert.False(context.ViewModel.HasModrinthUpdates);
        Assert.False(context.ViewModel.HasModrinthUpdateMessage);
        Assert.Empty(context.ViewModel.ModrinthDuplicates);
        Assert.False(context.ViewModel.HasModrinthDuplicates);
        Assert.False(context.ViewModel.HasModrinthDuplicateMessage);
        Assert.Same(missing, Assert.Single(context.ViewModel.ModrinthMissingDependencies));
        Assert.True(context.ViewModel.HasModrinthMissingDependencies);
        Assert.False(context.ViewModel.IsInstallingModrinthMod);
    }

    [Fact]
    public async Task InstallMissingDependencyCommand_WithRequiredDependencies_ReportsThem()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDependenciesHandler = _ => Task.FromResult(
            ModDependencyCheckResult.Success(1, 1, [MissingDependency()]));
        await context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);
        var missing = Assert.Single(context.ViewModel.ModrinthMissingDependencies);
        context.ModCatalog.InstallMissingDependencyHandler = _ => Task.FromResult(
            ModInstallResult.Success(
                "sodium-fabric-0.7.2+mc1.21.8.jar",
                "mc1.21.8-0.7.2-fabric",
                "release",
                1620053,
                dependencies: [ModDependencyInstallResult.Success("P7dR8mSH", "Fabric API", "fabric-api-0.136.1+1.21.8.jar", "0.136.1+1.21.8", false)]));

        await missing.InstallCommand.ExecuteAsync(null);

        Assert.True(missing.IsInstalled);
        Assert.Contains("已安装缺失依赖 Sodium mc1.21.8-0.7.2-fabric（sodium-fabric-0.7.2+mc1.21.8.jar，1.5 MB）。", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
        Assert.Contains("必需依赖：Fabric API 0.136.1+1.21.8", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
        Assert.Equal("已安装缺失依赖：Sodium mc1.21.8-0.7.2-fabric（含 1 个必需依赖）。", context.ViewModel.StatusMessage);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已从 Modrinth 安装必需依赖：Fabric API 0.136.1+1.21.8（fabric-api-0.136.1+1.21.8.jar）。", StringComparison.Ordinal));
        Assert.True(context.ViewModel.StatusIsSuccess);
    }

    [Fact]
    public async Task InstallMissingDependencyCommand_WhenFails_ShowsErrorAndAllowsRetry()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDependenciesHandler = _ => Task.FromResult(
            ModDependencyCheckResult.Success(1, 1, [MissingDependency()]));
        await context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);
        var missing = Assert.Single(context.ViewModel.ModrinthMissingDependencies);
        context.ModCatalog.InstallMissingDependencyHandler = _ => Task.FromResult(
            ModInstallResult.Failure("下载 mod 失败（HTTP 500）。"));

        await missing.InstallCommand.ExecuteAsync(null);

        Assert.False(missing.IsInstalled);
        Assert.False(missing.IsInstalling);
        Assert.Equal("安装", missing.InstallButtonText);
        Assert.True(missing.InstallCommand.CanExecute(null));
        Assert.True(context.ViewModel.HasModrinthDependencyMessage);
        Assert.True(context.ViewModel.ModrinthDependencyMessageIsError);
        Assert.Equal("安装缺失依赖 Sodium 失败：下载 mod 失败（HTTP 500）。", context.ViewModel.ModrinthDependencyMessage);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains(context.ViewModel.Logs, line => line.IsError && line.Message.Contains("安装缺失依赖失败：Sodium", StringComparison.Ordinal));
        Assert.False(context.ViewModel.IsInstallingModrinthMod);

        context.ModCatalog.InstallMissingDependencyHandler = _ => Task.FromResult(
            ModInstallResult.Success("sodium-fabric-0.7.2+mc1.21.8.jar", "mc1.21.8-0.7.2-fabric", "release", 1620053));
        await missing.InstallCommand.ExecuteAsync(null);

        Assert.Equal(2, context.ModCatalog.InstallMissingDependencyCount);
        Assert.True(missing.IsInstalled);
        Assert.False(context.ViewModel.ModrinthDependencyMessageIsError);
    }

    [Fact]
    public async Task InstallMissingDependencyCommand_WhenRootFailsAfterDependencyInstalled_ReportsPartialAndRefreshes()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDependenciesHandler = _ => Task.FromResult(
            ModDependencyCheckResult.Success(1, 1, [MissingDependency()]));
        await context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);
        var missing = Assert.Single(context.ViewModel.ModrinthMissingDependencies);
        var listModsBefore = context.InstanceService.ListModsCount;
        context.ModCatalog.InstallMissingDependencyHandler = _ => Task.FromResult(
            ModInstallResult.Failure(
                "下载 mod 失败（HTTP 500）。",
                dependencies: [ModDependencyInstallResult.Success("P7dR8mSH", "Fabric API", "fabric-api-0.136.1+1.21.8.jar", "0.136.1+1.21.8", false)]));

        await missing.InstallCommand.ExecuteAsync(null);

        Assert.False(missing.IsInstalled);
        Assert.True(context.ViewModel.ModrinthDependencyMessageIsError);
        Assert.Contains("安装缺失依赖 Sodium 失败：下载 mod 失败（HTTP 500）。", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
        Assert.Contains("已安装的必需依赖：Fabric API 0.136.1+1.21.8。", context.ViewModel.ModrinthDependencyMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Equal(listModsBefore + 1, context.InstanceService.ListModsCount);
        Assert.Same(missing, Assert.Single(context.ViewModel.ModrinthMissingDependencies));
    }

    [Fact]
    public async Task InstallMissingDependencyCommand_WhenGameRunning_IsRefused()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.CheckDependenciesHandler = _ => Task.FromResult(
            ModDependencyCheckResult.Success(1, 1, [MissingDependency()]));
        await context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);
        var missing = Assert.Single(context.ViewModel.ModrinthMissingDependencies);
        context.ViewModel.IsGameRunning = true;

        await missing.InstallCommand.ExecuteAsync(null);

        Assert.Equal(0, context.ModCatalog.InstallMissingDependencyCount);
        Assert.False(missing.IsInstalled);
        Assert.False(missing.IsInstalling);
        Assert.Equal("安装", missing.InstallButtonText);
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("暂不能安装 mod", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToggleMod_AfterDependencyCheck_ClearsStaleDependencyEntries()
    {
        using var context = new HomeContext();
        context.Launcher.Versions =
        [
            TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
        ];
        context.Java.Runtimes.Add(TestData.Java(21));
        context.InstanceService.Mods =
        [
            new ModFileInfo { FileName = "iris-fabric-1.9.6+mc1.21.8.jar", DisplayName = "iris-fabric-1.9.6+mc1.21.8", IsEnabled = true, SizeBytes = 2742813 }
        ];
        context.InstanceService.ModCount = 1;
        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);
        context.ModCatalog.CheckDependenciesHandler = _ => Task.FromResult(
            ModDependencyCheckResult.Success(1, 1, [MissingDependency()]));
        await context.ViewModel.CheckModrinthDependenciesCommand.ExecuteAsync(null);
        Assert.Single(context.ViewModel.ModrinthMissingDependencies);
        Assert.True(context.ViewModel.HasModrinthMissingDependencies);
        Assert.True(context.ViewModel.HasModrinthDependencyMessage);
        context.InstanceService.SetModHandler = (_, _, fileName, enabled) =>
        {
            var newName = enabled ? fileName : fileName + ".disabled";
            context.InstanceService.Mods =
            [
                new ModFileInfo { FileName = newName, DisplayName = "iris", IsEnabled = enabled, SizeBytes = 2742813 }
            ];
            context.InstanceService.ModCount = enabled ? 1 : 0;
            return ModFileOperationResult.Success(newName);
        };

        await context.ViewModel.Mods[0].ToggleCommand.ExecuteAsync(null);

        Assert.Empty(context.ViewModel.ModrinthMissingDependencies);
        Assert.False(context.ViewModel.HasModrinthMissingDependencies);
        Assert.False(context.ViewModel.HasModrinthDependencyMessage);
        Assert.False(context.ViewModel.ModrinthDependencyMessageIsError);
    }

    private static ModProjectSummary ModrinthProject(
        string id = "AANobbMI",
        string title = "Sodium",
        long downloads = 272930085,
        string author = "jellysquid3") => new()
    {
        ProjectId = id,
        Slug = title.ToLowerInvariant(),
        Title = title,
        Description = "Modern rendering engine for Minecraft",
        Author = author,
        Downloads = downloads
    };

    private static ModVersionSummary ModVersion(
        string versionId = "pJRT8Zxt",
        string versionNumber = "mc1.21.8-0.7.2-fabric",
        string versionType = "release",
        string fileName = "sodium-fabric-0.7.2+mc1.21.8.jar",
        string sha1 = "ee58562bc918993d62ca457e46b2782fbdde3aaf",
        long size = 1620053,
        DateTimeOffset? publishedAt = null) => new()
    {
        VersionId = versionId,
        VersionNumber = versionNumber,
        VersionType = versionType,
        FileName = fileName,
        FileSha1 = sha1,
        FileSizeBytes = size,
        PublishedAt = publishedAt
    };

    private static async Task<HomeContext> OpenFabricModsPanelAsync(bool populateSearch = true)
    {
        var context = new HomeContext();
        context.Launcher.Versions =
        [
            TestData.Version("1.21.8-fabric-0.20.1", minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
        ];
        context.Java.Runtimes.Add(TestData.Java(21));
        if (populateSearch)
            context.ModCatalog.SearchResults = [ModrinthProject()];
        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);
        return context;
    }

    [Fact]
    public async Task ModrinthSection_ForVanillaVersion_ShowsUnsupportedHintAndDisablesSearch()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        await context.ViewModel.OnNavigatedToAsync();
        await context.ViewModel.ToggleModsPanelCommand.ExecuteAsync(null);

        Assert.True(context.ViewModel.IsModsPanelOpen);
        Assert.False(context.ViewModel.IsModrinthSupported);
        Assert.True(context.ViewModel.IsModrinthUnsupported);
        Assert.Contains("Fabric / Quilt / Forge / NeoForge", context.ViewModel.ModrinthLoaderHint, StringComparison.Ordinal);
        Assert.Equal(string.Empty, context.ViewModel.ModrinthFilterHint);
        Assert.False(context.ViewModel.SearchModrinthCommand.CanExecute(null));
    }

    [Fact]
    public async Task ModrinthSection_ForFabricVersion_ShowsFilterAndAllowsSearch()
    {
        using var context = await OpenFabricModsPanelAsync();

        Assert.True(context.ViewModel.IsModrinthSupported);
        Assert.False(context.ViewModel.IsModrinthUnsupported);
        Assert.Equal(string.Empty, context.ViewModel.ModrinthLoaderHint);
        Assert.Contains("Fabric", context.ViewModel.ModrinthFilterHint, StringComparison.Ordinal);
        Assert.Contains("Minecraft 1.21.8", context.ViewModel.ModrinthFilterHint, StringComparison.Ordinal);
        Assert.Contains("versions/1.21.8-fabric-0.20.1/mods", context.ViewModel.ModrinthFilterHint, StringComparison.Ordinal);
        Assert.Contains("会自动安装必需依赖（不安装可选/嵌入依赖）", context.ViewModel.ModrinthFilterHint, StringComparison.Ordinal);
        Assert.True(context.ViewModel.SearchModrinthCommand.CanExecute(null));
        Assert.Equal("搜索", context.ViewModel.ModrinthSearchButtonText);
    }

    [Fact]
    public async Task SearchModrinthCommand_PopulatesResultsAndUsesInstanceFilters()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.SearchResults =
        [
            ModrinthProject(),
            ModrinthProject(id: "gvQqBUqZ", title: "Lithium", downloads: 140000000, author: "jellysquid3")
        ];
        context.ViewModel.ModrinthSearchText = "  sodium  ";

        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.SearchCount);
        Assert.Equal("sodium", context.ModCatalog.LastSearchQuery);
        Assert.Equal("1.21.8", context.ModCatalog.LastSearchMinecraftVersion);
        Assert.Equal(GameLoaderKind.Fabric, context.ModCatalog.LastSearchLoader);
        Assert.Equal(8, context.ModCatalog.LastSearchLimit);
        Assert.Equal(2, context.ViewModel.ModrinthResults.Count);
        Assert.Equal("Sodium", context.ViewModel.ModrinthResults[0].Title);
        Assert.Equal("Modern rendering engine for Minecraft", context.ViewModel.ModrinthResults[0].Description);
        Assert.Contains("作者 jellysquid3", context.ViewModel.ModrinthResults[0].MetaLabel, StringComparison.Ordinal);
        Assert.Contains("272,930,085 次下载", context.ViewModel.ModrinthResults[0].MetaLabel, StringComparison.Ordinal);
        Assert.Equal("安装最新版", context.ViewModel.ModrinthResults[0].InstallButtonText);
        Assert.True(context.ViewModel.ModrinthResults[0].InstallCommand.CanExecute(null));
        Assert.True(context.ViewModel.HasModrinthResults);
        Assert.False(context.ViewModel.ShowModrinthEmptyHint);
        Assert.False(context.ViewModel.HasModrinthSearchError);
        Assert.False(context.ViewModel.IsSearchingModrinth);
        Assert.False(context.ViewModel.HasModrinthMessage);
        Assert.Equal("搜索", context.ViewModel.ModrinthSearchButtonText);
    }

    [Fact]
    public async Task SearchModrinthCommand_WithBlankQuery_ShowsMessageWithoutRequest()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "   ";

        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);

        Assert.Equal(0, context.ModCatalog.SearchCount);
        Assert.True(context.ViewModel.HasModrinthMessage);
        Assert.True(context.ViewModel.ModrinthMessageIsError);
        Assert.Contains("请输入要搜索的 mod", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Empty(context.ViewModel.ModrinthResults);
        Assert.False(context.ViewModel.HasModrinthResults);
    }

    [Fact]
    public async Task SearchModrinthCommand_WhenNoResults_ShowsEmptyHint()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ViewModel.ModrinthSearchText = "no-such-mod";

        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.SearchCount);
        Assert.True(context.ViewModel.HasSearchedModrinth);
        Assert.False(context.ViewModel.HasModrinthResults);
        Assert.True(context.ViewModel.ShowModrinthEmptyHint);
        Assert.False(context.ViewModel.HasModrinthSearchError);
        Assert.False(context.ViewModel.IsSearchingModrinth);
        Assert.Empty(context.ViewModel.ModrinthResults);
    }

    [Fact]
    public async Task SearchModrinthCommand_WhenServiceThrows_ShowsErrorAndHidesEmptyHint()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.SearchException = new InvalidOperationException("搜索 Modrinth 超时，请检查网络后重试。");
        context.ViewModel.ModrinthSearchText = "sodium";

        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.SearchCount);
        Assert.True(context.ViewModel.HasModrinthSearchError);
        Assert.Contains("搜索 Modrinth 超时", context.ViewModel.ModrinthSearchError, StringComparison.Ordinal);
        Assert.False(context.ViewModel.HasModrinthResults);
        Assert.False(context.ViewModel.ShowModrinthEmptyHint);
        Assert.False(context.ViewModel.IsSearchingModrinth);
        Assert.Empty(context.ViewModel.ModrinthResults);
    }

    [Fact]
    public async Task InstallModrinthProjectCommand_InstallsAndRefreshesMods()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        Assert.Single(context.ViewModel.ModrinthResults);
        const string fileName = "sodium-fabric-0.7.3+mc1.21.8.jar";
        context.ModCatalog.InstallHandler = _ =>
        {
            context.InstanceService.Mods =
            [
                new ModFileInfo { FileName = fileName, DisplayName = "sodium-fabric-0.7.3+mc1.21.8", IsEnabled = true, SizeBytes = 1621285 }
            ];
            context.InstanceService.ModCount = 1;
            return Task.FromResult(ModInstallResult.Success(fileName, "mc1.21.8-0.7.3-fabric", "release", 1621285));
        };
        var item = context.ViewModel.ModrinthResults[0];

        await item.InstallCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.InstallCount);
        var request = context.ModCatalog.LastInstallRequest;
        Assert.NotNull(request);
        Assert.Equal(context.Settings.Settings.GameDirectory, request!.GameDirectory);
        Assert.Equal("1.21.8-fabric-0.20.1", request.VersionId);
        Assert.Equal("1.21.8", request.MinecraftVersion);
        Assert.Equal(GameLoaderKind.Fabric, request.Loader);
        Assert.Equal("AANobbMI", request.ProjectId);
        Assert.Equal("Sodium", request.ProjectTitle);
        Assert.True(item.IsInstalled);
        Assert.False(item.IsInstalling);
        Assert.Equal("已安装", item.InstallButtonText);
        Assert.False(item.InstallCommand.CanExecute(null));
        Assert.False(context.ViewModel.IsInstallingModrinthMod);
        Assert.True(context.ViewModel.HasModrinthMessage);
        Assert.False(context.ViewModel.ModrinthMessageIsError);
        Assert.Contains("已安装 Sodium mc1.21.8-0.7.3-fabric", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains(fileName, context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("必需依赖：", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.HasMods);
        Assert.Equal("共 1 个 mod：1 个已启用，0 个已禁用。", context.ViewModel.ModsPanelSummary);
        Assert.Equal("mods：1 个", context.ViewModel.SelectedVersionModsLabel);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.Contains("已安装 mod：Sodium", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已从 Modrinth 安装 mod：Sodium", StringComparison.Ordinal));
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("1621285 字节", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InstallModrinthProjectCommand_WithRequiredDependencies_ReportsAndRefreshesAllMods()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.SearchResults = [ModrinthProject(id: "YL57xq9U", title: "Iris Shaders")];
        context.ViewModel.ModrinthSearchText = "iris";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        const string rootFile = "iris-fabric-1.9.6+mc1.21.8.jar";
        const string dependencyFile = "sodium-fabric-0.7.2+mc1.21.8.jar";
        const string existingFile = "fabric-api-0.136.1+1.21.8.jar";
        context.ModCatalog.InstallHandler = _ =>
        {
            context.InstanceService.Mods =
            [
                new ModFileInfo { FileName = rootFile, DisplayName = "iris-fabric-1.9.6+mc1.21.8", IsEnabled = true, SizeBytes = 4096 },
                new ModFileInfo { FileName = dependencyFile, DisplayName = "sodium-fabric-0.7.2+mc1.21.8", IsEnabled = true, SizeBytes = 1621285 },
                new ModFileInfo { FileName = existingFile, DisplayName = "fabric-api-0.136.1+1.21.8", IsEnabled = true, SizeBytes = 2048 }
            ];
            context.InstanceService.ModCount = 3;
            return Task.FromResult(ModInstallResult.Success(
                rootFile,
                "1.9.6+1.21.8-fabric",
                "release",
                4096,
                dependencies:
                [
                    ModDependencyInstallResult.Success("AANobbMI", "Sodium", dependencyFile, "mc1.21.8-0.7.2-fabric", alreadyInstalled: false),
                    ModDependencyInstallResult.Success("P7dR8mSH", "Fabric API", existingFile, "0.136.1+1.21.8", alreadyInstalled: true)
                ]));
        };
        var item = context.ViewModel.ModrinthResults[0];

        await item.InstallCommand.ExecuteAsync(null);

        Assert.True(item.IsInstalled);
        Assert.False(item.IsInstalling);
        Assert.Equal("已安装", item.InstallButtonText);
        Assert.False(context.ViewModel.ModrinthMessageIsError);
        Assert.Contains("已安装 Iris Shaders 1.9.6+1.21.8-fabric", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains("必需依赖：Sodium mc1.21.8-0.7.2-fabric、Fabric API（已存在）", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains("可选/嵌入依赖不会自动安装", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已从 Modrinth 安装必需依赖：Sodium mc1.21.8-0.7.2-fabric", StringComparison.Ordinal));
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("Modrinth 必需依赖 Fabric API 已存在，跳过下载", StringComparison.Ordinal));
        Assert.Contains("含 2 个必需依赖", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsSuccess);
        Assert.True(context.ViewModel.HasMods);
        Assert.Equal("共 3 个 mod：3 个已启用，0 个已禁用。", context.ViewModel.ModsPanelSummary);
        Assert.Equal("mods：3 个", context.ViewModel.SelectedVersionModsLabel);
    }

    [Fact]
    public async Task InstallModrinthProjectCommand_WhenRootFailsAfterDependencies_ReportsPartialAndRefreshesMods()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.SearchResults = [ModrinthProject(id: "YL57xq9U", title: "Iris Shaders")];
        context.ViewModel.ModrinthSearchText = "iris";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        const string dependencyFile = "sodium-fabric-0.7.2+mc1.21.8.jar";
        context.ModCatalog.InstallHandler = _ =>
        {
            context.InstanceService.Mods =
            [
                new ModFileInfo { FileName = dependencyFile, DisplayName = "sodium-fabric-0.7.2+mc1.21.8", IsEnabled = true, SizeBytes = 1621285 }
            ];
            context.InstanceService.ModCount = 1;
            return Task.FromResult(ModInstallResult.Failure(
                "下载的 mod 文件 SHA1 校验失败，已取消安装并删除临时文件。",
                [ModDependencyInstallResult.Success("AANobbMI", "Sodium", dependencyFile, "mc1.21.8-0.7.2-fabric", alreadyInstalled: false)]));
        };
        var item = context.ViewModel.ModrinthResults[0];

        await item.InstallCommand.ExecuteAsync(null);

        Assert.False(item.IsInstalled);
        Assert.True(item.InstallCommand.CanExecute(null));
        Assert.True(context.ViewModel.ModrinthMessageIsError);
        Assert.Contains("安装 Iris Shaders 失败", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains("SHA1 校验失败", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains("已安装的必需依赖：Sodium mc1.21.8-0.7.2-fabric", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.True(context.ViewModel.HasMods);
        Assert.Equal("mods：1 个", context.ViewModel.SelectedVersionModsLabel);
        Assert.Equal("共 1 个 mod：1 个已启用，0 个已禁用。", context.ViewModel.ModsPanelSummary);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("安装 Modrinth mod 失败：Iris Shaders", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InstallModrinthProjectCommand_WhenRequiredDependencyFails_ShowsErrorAndAllowsRetry()
    {
        using var context = await OpenFabricModsPanelAsync(populateSearch: false);
        context.ModCatalog.SearchResults = [ModrinthProject(id: "YL57xq9U", title: "Iris Shaders")];
        context.ViewModel.ModrinthSearchText = "iris";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        context.ModCatalog.InstallHandler = _ => Task.FromResult(ModInstallResult.Failure(
            "安装必需依赖 Sodium 失败：下载的 mod 文件 SHA1 校验失败，已取消安装并删除临时文件。",
            [ModDependencyInstallResult.Failure("AANobbMI", "Sodium", "sodium-fabric-0.7.2+mc1.21.8.jar", "mc1.21.8-0.7.2-fabric", "下载的 mod 文件 SHA1 校验失败，已取消安装并删除临时文件。")]));
        var item = context.ViewModel.ModrinthResults[0];

        await item.InstallCommand.ExecuteAsync(null);

        Assert.False(item.IsInstalled);
        Assert.True(item.InstallCommand.CanExecute(null));
        Assert.True(context.ViewModel.ModrinthMessageIsError);
        Assert.Contains("安装 Iris Shaders 失败", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains("安装必需依赖 Sodium 失败", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("已安装的必需依赖", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.False(context.ViewModel.HasMods);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.False(context.ViewModel.IsInstallingModrinthMod);
    }

    [Fact]
    public async Task InstallModrinthProjectCommand_WhenFails_ShowsErrorAndAllowsRetry()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        context.ModCatalog.InstallHandler = _ => Task.FromResult(
            ModInstallResult.Failure("下载的 mod 文件 SHA1 校验失败，已取消安装并删除临时文件。"));
        var item = context.ViewModel.ModrinthResults[0];

        await item.InstallCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ModCatalog.InstallCount);
        Assert.False(item.IsInstalled);
        Assert.False(item.IsInstalling);
        Assert.Equal("安装最新版", item.InstallButtonText);
        Assert.True(item.InstallCommand.CanExecute(null));
        Assert.True(context.ViewModel.HasModrinthMessage);
        Assert.True(context.ViewModel.ModrinthMessageIsError);
        Assert.Contains("安装 Sodium 失败", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains("SHA1 校验失败", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("安装 Modrinth mod 失败", StringComparison.Ordinal));
        Assert.True(context.ViewModel.StatusIsError);
        Assert.False(context.ViewModel.HasMods);
        Assert.False(context.ViewModel.IsInstallingModrinthMod);
    }

    [Fact]
    public async Task InstallModrinthProjectCommand_WhenAlreadyInstalled_ShowsSkippedMessage()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        const string fileName = "sodium-fabric-0.7.3+mc1.21.8.jar";
        context.ModCatalog.InstallHandler = _ => Task.FromResult(
            ModInstallResult.Success(fileName, "mc1.21.8-0.7.3-fabric", "release", 0, alreadyInstalled: true));
        var item = context.ViewModel.ModrinthResults[0];

        await item.InstallCommand.ExecuteAsync(null);

        Assert.True(item.IsInstalled);
        Assert.True(context.ViewModel.HasModrinthMessage);
        Assert.False(context.ViewModel.ModrinthMessageIsError);
        Assert.Contains("已存在相同文件", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains("未重复下载", context.ViewModel.ModrinthMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("跳过下载", StringComparison.Ordinal));
        Assert.True(context.ViewModel.StatusIsSuccess);
    }

    [Fact]
    public async Task InstallModrinthProjectCommand_WhenGameRunning_IsRefused()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        var item = context.ViewModel.ModrinthResults[0];
        context.ViewModel.IsGameRunning = true;

        await item.InstallCommand.ExecuteAsync(null);

        Assert.Equal(0, context.ModCatalog.InstallCount);
        Assert.False(item.IsInstalled);
        Assert.False(context.ViewModel.IsInstallingModrinthMod);
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("暂不能安装 mod", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SwitchingVersion_ClosesModsPanelAndClearsModrinthState()
    {
        using var context = await OpenFabricModsPanelAsync();
        context.ViewModel.ModrinthSearchText = "sodium";
        await context.ViewModel.SearchModrinthCommand.ExecuteAsync(null);
        Assert.Single(context.ViewModel.ModrinthResults);
        Assert.True(context.ViewModel.HasSearchedModrinth);
        context.ModCatalog.CheckUpdatesHandler = _ => Task.FromResult(
            ModUpdateCheckResult.Success(1, 1, [ModUpdate()]));
        await context.ViewModel.CheckModrinthUpdatesCommand.ExecuteAsync(null);
        var update = Assert.Single(context.ViewModel.ModrinthUpdates);
        Assert.True(update.UpdateCommand.CanExecute(null));
        Assert.True(context.ViewModel.HasModrinthUpdateMessage);
        var vanilla = TestData.Version("1.20.1");
        context.ViewModel.Versions.Add(new VersionOptionViewModel(vanilla));

        context.ViewModel.SelectedVersion = context.ViewModel.Versions.Single(version => version.Id == "1.20.1");

        Assert.False(context.ViewModel.IsModsPanelOpen);
        Assert.Empty(context.ViewModel.ModrinthResults);
        Assert.False(context.ViewModel.HasModrinthResults);
        Assert.False(context.ViewModel.HasSearchedModrinth);
        Assert.False(context.ViewModel.HasModrinthMessage);
        Assert.Equal(string.Empty, context.ViewModel.ModrinthSearchText);
        Assert.Equal(string.Empty, context.ViewModel.ModrinthSearchError);
        Assert.False(context.ViewModel.IsSearchingModrinth);
        Assert.False(context.ViewModel.IsModrinthSupported);
        Assert.False(context.ViewModel.SearchModrinthCommand.CanExecute(null));
        Assert.Empty(context.ViewModel.ModrinthUpdates);
        Assert.False(context.ViewModel.HasModrinthUpdates);
        Assert.False(context.ViewModel.HasModrinthUpdateMessage);
        Assert.Equal(string.Empty, context.ViewModel.ModrinthUpdateMessage);
        Assert.False(context.ViewModel.IsCheckingModrinthUpdates);
        Assert.False(context.ViewModel.CheckModrinthUpdatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_ExternalAccountNotLoggedIn_DisablesLaunchAndShowsHint()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "http://127.0.0.1:18766",
            ExternalEmail = "player@example.com"
        };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal("外置账号 · 未登录", context.ViewModel.PlayerNameLabel);
        Assert.True(context.ViewModel.HasAccountHint);
        Assert.Contains("尚未登录", context.ViewModel.AccountHint, StringComparison.Ordinal);
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("外置账号尚未登录", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnNavigatedToAsync_ExternalAccountLoggedIn_AllowsLaunchAndSendsAccountData()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "http://127.0.0.1:18766",
            ExternalEmail = "player@example.com"
        };
        context.ExternalAccount.CurrentSession = new ExternalAccountSessionInfo
        {
            AuthServer = "http://127.0.0.1:18766",
            Email = "player@example.com",
            PlayerName = "AuthProbe",
            Uuid = "11111111-2222-3333-4444-555555555555"
        };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.LaunchHandler = (_, _) => Task.FromResult(LaunchResult.Success(4242, TimeSpan.FromMilliseconds(5)));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal("外置账号 · AuthProbe", context.ViewModel.PlayerNameLabel);
        Assert.False(context.ViewModel.HasAccountHint);
        Assert.Equal(string.Empty, context.ViewModel.AccountHint);
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsSuccess);

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(1, context.Launcher.LaunchCount);
        var request = context.Launcher.LastRequest;
        Assert.NotNull(request);
        Assert.Equal(AccountMode.ExternalYggdrasil, request.AccountMode);
        Assert.Equal("http://127.0.0.1:18766", request.ExternalAuthServer);
        Assert.Equal("player@example.com", request.ExternalEmail);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("账号：外置登录（AuthProbe）", StringComparison.Ordinal));
        Assert.DoesNotContain(context.ViewModel.Logs, line => line.Message.Contains("player@example.com", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OnNavigatedToAsync_ExternalAccountWithMismatchedSession_BlocksLaunch()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "http://127.0.0.1:18766",
            ExternalEmail = "player@example.com"
        };
        context.ExternalAccount.CurrentSession = new ExternalAccountSessionInfo
        {
            AuthServer = "https://other.example.com/api/yggdrasil",
            Email = "player@example.com",
            PlayerName = "OtherPlayer",
            Uuid = "22222222-2222-3333-4444-555555555555"
        };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal("外置账号 · 未就绪", context.ViewModel.PlayerNameLabel);
        Assert.True(context.ViewModel.HasAccountHint);
        Assert.Contains("已变更", context.ViewModel.AccountHint, StringComparison.Ordinal);
        Assert.False(context.ViewModel.LaunchCommand.CanExecute(null));
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("外置账号信息已变更", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LaunchCommand_WhenExternalSessionDisappearsAfterLoad_RefusesToLaunch()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "http://127.0.0.1:18766",
            ExternalEmail = "player@example.com"
        };
        context.ExternalAccount.CurrentSession = new ExternalAccountSessionInfo
        {
            AuthServer = "http://127.0.0.1:18766",
            Email = "player@example.com",
            PlayerName = "AuthProbe",
            Uuid = "11111111-2222-3333-4444-555555555555"
        };
        context.Launcher.Versions = [TestData.Version("1.20.1")];
        context.Java.Runtimes.Add(TestData.Java(17));
        context.Launcher.LaunchHandler = (_, _) => Task.FromResult(LaunchResult.Success(4242, TimeSpan.Zero));
        await context.ViewModel.OnNavigatedToAsync();
        Assert.True(context.ViewModel.LaunchCommand.CanExecute(null));
        context.ExternalAccount.CurrentSession = null;

        await context.ViewModel.LaunchCommand.ExecuteAsync(null);

        Assert.Equal(0, context.Launcher.LaunchCount);
        Assert.True(context.ViewModel.StatusIsError);
        Assert.Contains("外置账号尚未登录", context.ViewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithAdoptiumSource_ShowsAdoptiumDownloadDetail()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with { JavaDownloadSource = JavaDownloadSource.Adoptium };
        context.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.NeedsJavaDownload);
        Assert.Contains("Adoptium Temurin Java 21", context.ViewModel.JavaDownloadDetail, StringComparison.Ordinal);
        Assert.Contains("约 50 MB", context.ViewModel.JavaDownloadDetail, StringComparison.Ordinal);
        Assert.DoesNotContain("Minecraft 官方 Java 21", context.ViewModel.JavaDownloadDetail, StringComparison.Ordinal);
        Assert.Equal("下载 Java 21", context.ViewModel.JavaDownloadButtonText);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));
    }

    [Fact]
    public async Task DownloadJavaCommand_WithAdoptiumSource_PassesSourceAndLogsAdoptium()
    {
        using var context = new HomeContext();
        context.Settings.Settings = context.Settings.Settings with { JavaDownloadSource = JavaDownloadSource.Adoptium };
        context.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];
        await context.ViewModel.OnNavigatedToAsync();
        var downloaded = Path.Combine(context.Temp.Path, "data", "java", "adoptium-21", "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
        Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
        await File.WriteAllTextAsync(downloaded, "stub");
        string? initialMessage = null;
        context.JavaInstall.Handler = (major, source, progress, ct) =>
        {
            initialMessage = context.ViewModel.JavaDownloadMessage;
            progress?.Report(new JavaInstallProgress(0.5, "正在下载 Adoptium Temurin Java 21 运行时…"));
            context.Java.Runtimes.Add(TestData.Java(21, downloaded));
            return Task.FromResult(JavaInstallResult.Success(downloaded, 21, "Eclipse Adoptium 21.0.13.1 (x64)", 1048576, 10));
        };

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        await Task.Delay(100);

        Assert.Contains("正在准备下载 Java 21（Adoptium Temurin）运行时", initialMessage, StringComparison.Ordinal);
        Assert.Equal([21], context.JavaInstall.RequestedMajors);
        Assert.Equal([JavaDownloadSource.Adoptium], context.JavaInstall.RequestedSources);
        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.NeedsJavaDownload);
        Assert.True(context.ViewModel.JavaDownloadMessageIsSuccess);
        Assert.Contains("已下载并安装 Java 21", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.Contains("已自动选用", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已下载 Adoptium Temurin Java 21 运行时", StringComparison.Ordinal));
        Assert.Equal("Java 21", context.ViewModel.JavaHeadline);
        Assert.Equal(0, context.Settings.SaveCount);
    }

    [Fact]
    public async Task CancelJavaDownloadCommand_WhileDownloading_CancelsAndRestoresState()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];
        await context.ViewModel.OnNavigatedToAsync();
        Assert.True(context.ViewModel.NeedsJavaDownload);
        Assert.False(context.ViewModel.CancelJavaDownloadCommand.CanExecute(null));
        context.JavaInstall.Handler = async (major, source, progress, ct) =>
        {
            progress?.Report(new JavaInstallProgress(0.05, "正在下载 Java 21 运行时…"));
            await Task.Delay(Timeout.Infinite, ct);
            return JavaInstallResult.Success("/tmp/never", 21, "never", 1, 1);
        };

        var task = context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => context.JavaInstall.RequestedMajors.Count == 1, "进入首页 Java 下载");
        Assert.True(context.ViewModel.CancelJavaDownloadCommand.CanExecute(null));
        Assert.True(context.ViewModel.IsDownloadingJava);

        Assert.True(context.ViewModel.IsJavaDownloadCancellable);
        context.ViewModel.CancelJavaDownloadCommand.Execute(null);
        Assert.False(context.ViewModel.IsJavaDownloadCancellable);
        await task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.ShowJavaDownloadProgress);
        Assert.Equal(0, context.ViewModel.JavaDownloadProgressPercent);
        Assert.True(context.ViewModel.HasJavaDownloadMessage);
        Assert.True(context.ViewModel.JavaDownloadMessageIsError);
        Assert.False(context.ViewModel.JavaDownloadMessageIsSuccess);
        Assert.Equal("Java 下载已取消。", context.ViewModel.JavaDownloadMessage);
        Assert.True(context.ViewModel.NeedsJavaDownload);
        Assert.True(context.ViewModel.StatusIsWarning);
        Assert.Contains("Java 下载已取消", context.ViewModel.StatusMessage, StringComparison.Ordinal);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));
        Assert.False(context.ViewModel.CancelJavaDownloadCommand.CanExecute(null));
        Assert.Equal(0, context.Settings.SaveCount);
        Assert.Equal([21], context.JavaInstall.RequestedMajors);
        Assert.Equal([JavaDownloadSource.Mojang], context.JavaInstall.RequestedSources);
        Assert.Contains(context.ViewModel.Logs, line => line.Message.Contains("已取消下载 Java 21 运行时", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CancelJavaDownloadCommand_ThenRetry_SucceedsWithoutWritingSettings()
    {
        using var context = new HomeContext();
        context.Launcher.Versions = [TestData.Version("1.21.8", minecraftVersion: "1.21.8", requiredJavaMajor: 21)];
        await context.ViewModel.OnNavigatedToAsync();
        Assert.True(context.ViewModel.NeedsJavaDownload);
        context.JavaInstall.Handler = async (major, source, progress, ct) =>
        {
            progress?.Report(new JavaInstallProgress(0.05, "正在下载 Java 21 运行时…"));
            await Task.Delay(Timeout.Infinite, ct);
            return JavaInstallResult.Success("/tmp/never", 21, "never", 1, 1);
        };
        var first = context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => context.JavaInstall.RequestedMajors.Count == 1, "进入首页 Java 下载");
        context.ViewModel.CancelJavaDownloadCommand.Execute(null);
        await first.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(context.ViewModel.NeedsJavaDownload);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));

        var downloaded = Path.Combine(context.Temp.Path, "data", "java", "java-runtime-delta", "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
        Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
        await File.WriteAllTextAsync(downloaded, "stub");
        context.JavaInstall.Handler = (major, source, progress, ct) =>
        {
            context.Java.Runtimes.Add(TestData.Java(21, downloaded));
            return Task.FromResult(JavaInstallResult.Success(downloaded, 21, "Microsoft 21.0.13.1 (x64)", 1048576, 10));
        };

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        await Task.Delay(100);

        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.NeedsJavaDownload);
        Assert.True(context.ViewModel.JavaDownloadMessageIsSuccess);
        Assert.Contains("已下载并安装 Java 21", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.Contains("已自动选用", context.ViewModel.JavaDownloadMessage, StringComparison.Ordinal);
        Assert.Equal("Java 21", context.ViewModel.JavaHeadline);
        Assert.Equal(2, context.JavaInstall.RequestedMajors.Count);
        Assert.Equal(0, context.Settings.SaveCount);
    }

    private sealed class HomeContext : IDisposable
    {
        private readonly ScopedSynchronizationContext _syncContext = new();

        public HomeContext()
        {
            Settings = new FakeSettingsService(LauncherSettings.CreateDefault(Path.Combine(Temp.Path, "game")));
            ViewModel = new HomePageViewModel(
                Launcher,
                InstallService,
                InstanceService,
                ModCatalog,
                Shell,
                Java,
                JavaInstall,
                Settings,
                ExternalAccount,
                VersionLaunchOptions,
                Navigation,
                NullLogger<HomePageViewModel>.Instance);
        }

        public TempDirectory Temp { get; } = new();

        public FakeGameLauncher Launcher { get; } = new();

        public FakeGameInstallService InstallService { get; } = new();

        public FakeGameInstanceService InstanceService { get; } = new();

        public FakeModCatalogService ModCatalog { get; } = new();

        public FakeExternalShell Shell { get; } = new();

        public FakeJavaRuntimeProvider Java { get; } = new();

        public FakeJavaInstallService JavaInstall { get; } = new();

        public FakeSettingsService Settings { get; }

        public FakeExternalAccountService ExternalAccount { get; } = new();

        public FakeVersionLaunchOptionsService VersionLaunchOptions { get; } = new();

        public NavigationService Navigation { get; } = new();

        public HomePageViewModel ViewModel { get; }

        public void Dispose()
        {
            _syncContext.Dispose();
            Temp.Dispose();
        }
    }
}
