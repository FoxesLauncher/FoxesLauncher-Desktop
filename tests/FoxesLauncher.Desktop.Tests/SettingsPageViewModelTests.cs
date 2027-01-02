using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;
using FoxesLauncher.Desktop.Services;
using FoxesLauncher.Desktop.ViewModels;
using FoxesLauncher.Platform;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Desktop.Tests;

public sealed class SettingsPageViewModelTests
{
    [Fact]
    public async Task OnNavigatedToAsync_LoadsSavedSettingsAndJavaSummary()
    {
        using var context = new SettingsContext();
        var settings = context.DefaultSettings with
        {
            PlayerName = "Alex_01",
            MinMemoryMb = 1024,
            MaxMemoryMb = 6144,
            VersionIsolationMode = VersionIsolationMode.Always,
            DownloadSource = DownloadSource.Bmclapi,
            WindowWidth = 1280,
            WindowHeight = 720,
            GcMode = GameGcMode.Zgc,
            AdditionalJvmArguments = "-Dfile.encoding=UTF-8",
            LaunchFullscreen = true,
            AutoRepairBeforeLaunch = true
        };
        context.Settings.Settings = settings;

        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal(settings.GameDirectory, context.ViewModel.GameDirectory);
        Assert.Equal("Alex_01", context.ViewModel.PlayerName);
        Assert.Equal(1024m, context.ViewModel.MinMemoryMb);
        Assert.Equal(6144m, context.ViewModel.MaxMemoryMb);
        Assert.Equal(VersionIsolationMode.Always, context.ViewModel.SelectedVersionIsolation.Mode);
        Assert.Equal(DownloadSource.Bmclapi, context.ViewModel.SelectedDownloadSource.Mode);
        Assert.Equal(1280m, context.ViewModel.WindowWidth);
        Assert.Equal(720m, context.ViewModel.WindowHeight);
        Assert.Equal(GameGcMode.Zgc, context.ViewModel.SelectedGcMode.Mode);
        Assert.Equal("-Dfile.encoding=UTF-8", context.ViewModel.AdditionalJvmArguments);
        Assert.True(context.ViewModel.LaunchFullscreen);
        Assert.True(context.ViewModel.AutoRepairBeforeLaunch);
        Assert.Equal(string.Empty, context.ViewModel.JavaExecutablePath);
        Assert.Contains("已检测到 2 个 Java 运行时", context.ViewModel.JavaDiscoveryDetail, StringComparison.Ordinal);
        Assert.Equal(context.Paths.SettingsFilePath, context.ViewModel.SettingsFilePath);
        Assert.False(context.ViewModel.HasSaveStatus);
        Assert.False(context.ViewModel.IsLoading);
    }

    [Fact]
    public async Task SaveCommand_ValidChanges_PersistsNormalizedSettings()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        var rawGameDirectory = context.DefaultSettings.GameDirectory;

        context.ViewModel.GameDirectory = "  " + rawGameDirectory + Path.DirectorySeparatorChar + "  ";
        context.ViewModel.PlayerName = "Alex_01";
        context.ViewModel.MinMemoryMb = 2048m;
        context.ViewModel.MaxMemoryMb = 8192m;
        context.ViewModel.SelectedVersionIsolation = context.ViewModel.VersionIsolationOptions.Single(option => option.Mode == VersionIsolationMode.Always);
        context.ViewModel.SelectedDownloadSource = context.ViewModel.DownloadSourceOptions.Single(option => option.Mode == DownloadSource.Bmclapi);
        context.ViewModel.WindowWidth = 960m;
        context.ViewModel.WindowHeight = 540m;
        context.ViewModel.SelectedGcMode = context.ViewModel.GcModeOptions.Single(option => option.Mode == GameGcMode.Zgc);
        context.ViewModel.AdditionalJvmArguments = "  -Dfile.encoding=UTF-8  -Xss4M  ";
        context.ViewModel.LaunchFullscreen = true;
        context.ViewModel.AutoRepairBeforeLaunch = true;

        await context.ViewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(1, context.Settings.SaveCount);
        Assert.NotNull(context.Settings.LastSaved);
        Assert.Equal(rawGameDirectory, context.Settings.LastSaved!.GameDirectory);
        Assert.Equal("Alex_01", context.Settings.LastSaved.PlayerName);
        Assert.Equal(2048, context.Settings.LastSaved.MinMemoryMb);
        Assert.Equal(8192, context.Settings.LastSaved.MaxMemoryMb);
        Assert.Equal(VersionIsolationMode.Always, context.Settings.LastSaved.VersionIsolationMode);
        Assert.Equal(DownloadSource.Bmclapi, context.Settings.LastSaved.DownloadSource);
        Assert.Equal(JavaDownloadSource.Mojang, context.Settings.LastSaved.JavaDownloadSource);
        Assert.Equal(960, context.Settings.LastSaved.WindowWidth);
        Assert.Equal(540, context.Settings.LastSaved.WindowHeight);
        Assert.Equal(GameGcMode.Zgc, context.Settings.LastSaved.GcMode);
        Assert.Equal("-Dfile.encoding=UTF-8  -Xss4M", context.Settings.LastSaved.AdditionalJvmArguments);
        Assert.True(context.Settings.LastSaved.LaunchFullscreen);
        Assert.True(context.Settings.LastSaved.AutoRepairBeforeLaunch);
        Assert.True(context.ViewModel.LaunchFullscreen);
        Assert.True(context.ViewModel.AutoRepairBeforeLaunch);
        Assert.Equal("-Dfile.encoding=UTF-8  -Xss4M", context.ViewModel.AdditionalJvmArguments);
        Assert.Null(context.Settings.LastSaved.JavaExecutablePath);
        Assert.True(context.ViewModel.HasSaveStatus);
        Assert.True(context.ViewModel.SaveStatusIsSuccess);
        Assert.False(context.ViewModel.SaveStatusIsError);
        Assert.Contains("设置已保存", context.ViewModel.SaveStatusMessage, StringComparison.Ordinal);
        Assert.Equal(rawGameDirectory, context.ViewModel.GameDirectory);
    }

    [Fact]
    public async Task SaveCommand_InvalidPlayerNameAndMemory_ShowsErrorsAndDoesNotPersist()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();

        context.ViewModel.PlayerName = "bad name!";
        context.ViewModel.MinMemoryMb = 8192m;
        context.ViewModel.MaxMemoryMb = 4096m;

        await context.ViewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(0, context.Settings.SaveCount);
        Assert.True(context.ViewModel.HasSaveStatus);
        Assert.True(context.ViewModel.SaveStatusIsError);
        Assert.False(context.ViewModel.SaveStatusIsSuccess);
        Assert.Contains("离线玩家名", context.ViewModel.SaveStatusMessage, StringComparison.Ordinal);
        Assert.Contains("最小内存不能大于最大内存", context.ViewModel.SaveStatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveCommand_InvalidJavaPath_ShowsErrorAndDoesNotPersist()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.JavaExecutablePath = Path.Combine(context.Temp.Path, "missing", "bin", "java");

        await context.ViewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(0, context.Settings.SaveCount);
        Assert.True(context.ViewModel.SaveStatusIsError);
        Assert.Contains("Java 可执行文件不存在", context.ViewModel.SaveStatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReloadCommand_RestoresLastSavedValues()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        var original = context.ViewModel.GameDirectory;

        context.ViewModel.GameDirectory = Path.Combine(context.Temp.Path, "other");
        context.ViewModel.PlayerName = "Changed";
        context.ViewModel.MinMemoryMb = 2048m;

        await context.ViewModel.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(original, context.ViewModel.GameDirectory);
        Assert.Equal("Foxes", context.ViewModel.PlayerName);
        Assert.Equal(512m, context.ViewModel.MinMemoryMb);
        Assert.True(context.ViewModel.HasSaveStatus);
        Assert.True(context.ViewModel.SaveStatusIsSuccess);
        Assert.Contains("已还原", context.ViewModel.SaveStatusMessage, StringComparison.Ordinal);
        Assert.Equal(0, context.Settings.SaveCount);
    }

    [Fact]
    public async Task VersionIsolationOptions_DefaultToAutoAndExposeDescriptions()
    {
        using var context = new SettingsContext();

        Assert.Equal(3, context.ViewModel.VersionIsolationOptions.Count);
        Assert.Equal(VersionIsolationMode.Auto, context.ViewModel.SelectedVersionIsolation.Mode);
        Assert.All(context.ViewModel.VersionIsolationOptions, option =>
        {
            Assert.False(string.IsNullOrWhiteSpace(option.Label));
            Assert.False(string.IsNullOrWhiteSpace(option.Description));
        });

        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal(VersionIsolationMode.Auto, context.ViewModel.SelectedVersionIsolation.Mode);
        Assert.Equal(0, context.Settings.SaveCount);
    }

    [Fact]
    public async Task DownloadSourceOptions_DefaultToOfficialAndExposeDescriptions()
    {
        using var context = new SettingsContext();

        Assert.Equal(2, context.ViewModel.DownloadSourceOptions.Count);
        Assert.Equal(DownloadSource.Official, context.ViewModel.SelectedDownloadSource.Mode);
        Assert.All(context.ViewModel.DownloadSourceOptions, option =>
        {
            Assert.False(string.IsNullOrWhiteSpace(option.Label));
            Assert.False(string.IsNullOrWhiteSpace(option.Description));
            Assert.Equal(option.Label, option.ToString());
        });

        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal(DownloadSource.Official, context.ViewModel.SelectedDownloadSource.Mode);
        Assert.Equal(0, context.Settings.SaveCount);
    }

    [Fact]
    public async Task JavaDownloadOptions_DefaultToJava21AndExposeDescriptions()
    {
        using var context = new SettingsContext();

        Assert.Equal(4, context.ViewModel.JavaDownloadOptions.Count);
        Assert.Equal([21, 17, 8, 25], context.ViewModel.JavaDownloadOptions.Select(option => option.Major));
        Assert.Equal(21, context.ViewModel.SelectedJavaDownloadOption.Major);
        Assert.All(context.ViewModel.JavaDownloadOptions, option =>
        {
            Assert.False(string.IsNullOrWhiteSpace(option.Label));
            Assert.False(string.IsNullOrWhiteSpace(option.Description));
            Assert.Equal(option.Label, option.ToString());
        });
        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal(21, context.ViewModel.SelectedJavaDownloadOption.Major);
        Assert.Equal("下载并安装 Java", context.ViewModel.JavaDownloadButtonText);
        Assert.Equal(0, context.Settings.SaveCount);
    }

    [Fact]
    public async Task DownloadJavaCommand_WhenSucceeds_FillsPathRefreshesDiscoveryAndCanBeSaved()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        var downloaded = Path.Combine(
            context.Temp.Path,
            "data",
            "java",
            "java-runtime-delta",
            "bin",
            OperatingSystem.IsWindows() ? "java.exe" : "java");
        Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
        await File.WriteAllTextAsync(downloaded, "stub");
        context.JavaInstall.Handler = (major, source, progress, ct) =>
        {
            progress?.Report(new JavaInstallProgress(0.4, "正在下载 Java 21 运行时…"));
            return Task.FromResult(JavaInstallResult.Success(downloaded, 21, "Eclipse Adoptium 21.0.13.1 (x64)", 1024, 3));
        };
        context.Java.Runtimes.Insert(0, TestData.Java(21));

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);

        Assert.Equal([21], context.JavaInstall.RequestedMajors);
        Assert.Equal(downloaded, context.ViewModel.JavaExecutablePath);
        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.ShowJavaDownloadProgress);
        Assert.Equal(100, context.ViewModel.JavaDownloadProgressPercent);
        Assert.True(context.ViewModel.HasJavaDownloadStatus);
        Assert.True(context.ViewModel.JavaDownloadStatusIsSuccess);
        Assert.False(context.ViewModel.JavaDownloadStatusIsError);
        Assert.Contains("已下载并安装 Java 21", context.ViewModel.JavaDownloadStatusMessage, StringComparison.Ordinal);
        Assert.Contains("保存设置", context.ViewModel.JavaDownloadStatusMessage, StringComparison.Ordinal);
        Assert.Contains("已检测到 3 个 Java 运行时", context.ViewModel.JavaDiscoveryDetail, StringComparison.Ordinal);
        Assert.Equal("下载并安装 Java", context.ViewModel.JavaDownloadButtonText);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));

        // 下载只填入路径，仍需要用户点击保存才会持久化。
        Assert.Equal(0, context.Settings.SaveCount);
        await context.ViewModel.SaveCommand.ExecuteAsync(null);
        Assert.Equal(1, context.Settings.SaveCount);
        Assert.Equal(downloaded, context.Settings.LastSaved!.JavaExecutablePath);
    }

    [Fact]
    public async Task DownloadJavaCommand_WhenFails_ShowsErrorAndKeepsJavaPath()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        var originalPath = context.ViewModel.JavaExecutablePath;
        context.ViewModel.SelectedJavaDownloadOption = context.ViewModel.JavaDownloadOptions.Single(option => option.Major == 17);
        context.JavaInstall.Handler = (major, source, progress, ct) =>
        {
            progress?.Report(new JavaInstallProgress(0.2, "正在下载 Java 17 运行时…"));
            return Task.FromResult(JavaInstallResult.Failure("下载 Java 运行时失败：连接超时"));
        };

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        // 给 Progress<T> 投递的迟到回调留出运行机会：最终状态必须仍是失败/0%。
        await Task.Delay(100);

        Assert.Equal([17], context.JavaInstall.RequestedMajors);
        Assert.Equal(originalPath, context.ViewModel.JavaExecutablePath);
        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.ShowJavaDownloadProgress);
        Assert.Equal(0, context.ViewModel.JavaDownloadProgressPercent);
        Assert.True(context.ViewModel.HasJavaDownloadStatus);
        Assert.True(context.ViewModel.JavaDownloadStatusIsError);
        Assert.False(context.ViewModel.JavaDownloadStatusIsSuccess);
        Assert.Contains("下载 Java 失败", context.ViewModel.JavaDownloadStatusMessage, StringComparison.Ordinal);
        Assert.Contains("连接超时", context.ViewModel.JavaDownloadStatusMessage, StringComparison.Ordinal);
        Assert.Equal("下载并安装 Java", context.ViewModel.JavaDownloadButtonText);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));
        Assert.Equal(0, context.Settings.SaveCount);
    }

    [Fact]
    public async Task DownloadJavaCommand_WhenLateProgressArrivesAfterCompletion_DoesNotOverwriteTerminalState()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        IProgress<JavaInstallProgress>? captured = null;
        context.JavaInstall.Handler = (_, _, progress, ct) =>
        {
            captured = progress;
            progress?.Report(new JavaInstallProgress(0.2, "正在下载 Java 17 运行时…"));
            return Task.FromResult(JavaInstallResult.Failure("下载 Java 运行时失败：连接超时"));
        };

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        await Task.Delay(100);
        // 完成后再报告一次进度（模拟排队中的回调），也必须被忽略。
        captured?.Report(new JavaInstallProgress(0.8, "迟到的进度"));
        await Task.Delay(100);

        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.ShowJavaDownloadProgress);
        Assert.Equal(0, context.ViewModel.JavaDownloadProgressPercent);
        Assert.True(context.ViewModel.HasJavaDownloadStatus);
        Assert.True(context.ViewModel.JavaDownloadStatusIsError);
        Assert.Contains("下载 Java 失败", context.ViewModel.JavaDownloadStatusMessage, StringComparison.Ordinal);
        Assert.Contains("连接超时", context.ViewModel.JavaDownloadStatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void GcModeOptions_DefaultToG1AndExposeDescriptions()
    {
        using var context = new SettingsContext();

        Assert.Equal(5, context.ViewModel.GcModeOptions.Count);
        Assert.Equal(GameGcMode.G1, context.ViewModel.SelectedGcMode.Mode);
        Assert.All(context.ViewModel.GcModeOptions, option =>
        {
            Assert.False(string.IsNullOrWhiteSpace(option.Label));
            Assert.False(string.IsNullOrWhiteSpace(option.Description));
            Assert.Equal(option.Label, option.ToString());
        });
    }

    [Fact]
    public async Task SaveCommand_InvalidLaunchOptions_ShowsErrorsAndDoesNotPersist()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();

        context.ViewModel.WindowWidth = 960m;
        context.ViewModel.WindowHeight = 0m;
        context.ViewModel.AdditionalJvmArguments = "-Xmx2G";

        await context.ViewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(0, context.Settings.SaveCount);
        Assert.True(context.ViewModel.SaveStatusIsError);
        Assert.Contains("窗口宽度和高度需要同时设置", context.ViewModel.SaveStatusMessage, StringComparison.Ordinal);
        Assert.Contains("内存请在内存设置中调整", context.ViewModel.SaveStatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveCommand_InvalidLaunchOptions_DoesNotChangePreviouslySavedValues()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.WindowWidth = 1280m;
        context.ViewModel.WindowHeight = 720m;
        context.ViewModel.AdditionalJvmArguments = "-Dfile.encoding=UTF-8";
        await context.ViewModel.SaveCommand.ExecuteAsync(null);
        Assert.Equal(1, context.Settings.SaveCount);

        context.ViewModel.AdditionalJvmArguments = "-Xmx2G";
        await context.ViewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(1, context.Settings.SaveCount);
        Assert.True(context.ViewModel.SaveStatusIsError);
        Assert.Equal(1280, context.Settings.LastSaved!.WindowWidth);
        Assert.Equal("-Dfile.encoding=UTF-8", context.Settings.LastSaved.AdditionalJvmArguments);
    }

    [Fact]
    public async Task RefreshJavaCommand_RefreshesDiscoveryDetail()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        context.Java.Runtimes.Clear();
        context.Java.Runtimes.Add(TestData.Java(25));
        context.Java.Runtimes.Add(TestData.Java(21));
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.RefreshJavaCommand.ExecuteAsync(null);

        Assert.Contains("已检测到 3 个 Java 运行时", context.ViewModel.JavaDiscoveryDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnNavigatedToAsync_ExternalAccountSettings_LoadsModeFieldsAndNotLoggedInState()
    {
        using var context = new SettingsContext();
        context.Settings.Settings = context.DefaultSettings with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "https://example.com/api/yggdrasil",
            ExternalEmail = "player@example.com"
        };

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.IsExternalAccountSelected);
        Assert.False(context.ViewModel.IsOfflineAccountSelected);
        Assert.Equal("https://example.com/api/yggdrasil", context.ViewModel.ExternalAuthServer);
        Assert.Equal("player@example.com", context.ViewModel.ExternalEmail);
        Assert.Equal(string.Empty, context.ViewModel.ExternalPassword);
        Assert.False(context.ViewModel.IsExternalLoggedIn);
        Assert.False(context.ViewModel.HasExternalAccountStatus);
        Assert.False(context.ViewModel.LogoutExternalAccountCommand.CanExecute(null));
    }

    [Fact]
    public async Task LoginExternalAccountCommand_WhenSucceeds_StoresSessionAndPromptsToSave()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        context.ExternalAccount.LoginHandler = (server, email, _) =>
        {
            context.ExternalAccount.CurrentSession = new ExternalAccountSessionInfo
            {
                AuthServer = server,
                Email = email,
                PlayerName = "AuthProbe",
                Uuid = "11111111-2222-3333-4444-555555555555"
            };
            return ExternalAccountLoginResult.Success("AuthProbe", "11111111-2222-3333-4444-555555555555", "1.2.8");
        };
        context.ViewModel.SelectedAccountMode = context.ViewModel.AccountModeOptions.Single(option => option.Mode == AccountMode.ExternalYggdrasil);
        context.ViewModel.ExternalAuthServer = "  http://127.0.0.1:18766/  ";
        context.ViewModel.ExternalEmail = " player@example.com ";
        context.ViewModel.ExternalPassword = "secret-password";
        Assert.True(context.ViewModel.LoginExternalAccountCommand.CanExecute(null));

        await context.ViewModel.LoginExternalAccountCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ExternalAccount.LoginCount);
        Assert.Equal("http://127.0.0.1:18766", context.ExternalAccount.LastAuthServer);
        Assert.Equal("player@example.com", context.ExternalAccount.LastEmail);
        Assert.Equal("secret-password", context.ExternalAccount.LastPassword);
        Assert.Equal("http://127.0.0.1:18766", context.ViewModel.ExternalAuthServer);
        Assert.Equal("player@example.com", context.ViewModel.ExternalEmail);
        Assert.Equal(string.Empty, context.ViewModel.ExternalPassword);
        Assert.True(context.ViewModel.IsExternalLoggedIn);
        Assert.True(context.ViewModel.LogoutExternalAccountCommand.CanExecute(null));
        Assert.True(context.ViewModel.HasExternalAccountStatus);
        Assert.False(context.ViewModel.ExternalAccountStatusIsError);
        Assert.Contains("已登录：AuthProbe", context.ViewModel.ExternalAccountStatusMessage, StringComparison.Ordinal);
        Assert.Contains("保存设置", context.ViewModel.ExternalAccountStatusMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-password", context.ViewModel.ExternalAccountStatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoginExternalAccountCommand_AfterSave_ReportsReadyForHome()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        context.ExternalAccount.LoginHandler = (server, email, _) =>
        {
            context.ExternalAccount.CurrentSession = new ExternalAccountSessionInfo
            {
                AuthServer = server,
                Email = email,
                PlayerName = "AuthProbe",
                Uuid = "11111111-2222-3333-4444-555555555555"
            };
            return ExternalAccountLoginResult.Success("AuthProbe", "11111111-2222-3333-4444-555555555555", "1.2.8");
        };
        context.ViewModel.SelectedAccountMode = context.ViewModel.AccountModeOptions.Single(option => option.Mode == AccountMode.ExternalYggdrasil);
        context.ViewModel.ExternalAuthServer = "http://127.0.0.1:18766";
        context.ViewModel.ExternalEmail = "player@example.com";
        await context.ViewModel.SaveCommand.ExecuteAsync(null);
        context.ViewModel.ExternalPassword = "secret-password";

        await context.ViewModel.LoginExternalAccountCommand.ExecuteAsync(null);

        Assert.True(context.ViewModel.ExternalAccountStatusIsSuccess);
        Assert.Contains("返回首页即可启动", context.ViewModel.ExternalAccountStatusMessage, StringComparison.Ordinal);
        Assert.Equal(AccountMode.ExternalYggdrasil, context.Settings.LastSaved?.AccountMode);
        Assert.Equal("http://127.0.0.1:18766", context.Settings.LastSaved?.ExternalAuthServer);
        Assert.Equal("player@example.com", context.Settings.LastSaved?.ExternalEmail);
    }

    [Fact]
    public async Task LoginExternalAccountCommand_WhenFails_ShowsErrorAndClearsLoggedInState()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        context.ExternalAccount.LoginHandler = (_, _, _) =>
        {
            context.ExternalAccount.CurrentSession = null;
            return ExternalAccountLoginResult.Failure("外置登录失败：邮箱/用户名或密码错误。");
        };
        context.ViewModel.SelectedAccountMode = context.ViewModel.AccountModeOptions.Single(option => option.Mode == AccountMode.ExternalYggdrasil);
        context.ViewModel.ExternalAuthServer = "http://127.0.0.1:18766";
        context.ViewModel.ExternalEmail = "player@example.com";
        context.ViewModel.ExternalPassword = "wrong-password";

        await context.ViewModel.LoginExternalAccountCommand.ExecuteAsync(null);

        Assert.Equal(1, context.ExternalAccount.LoginCount);
        Assert.True(context.ViewModel.ExternalAccountStatusIsError);
        Assert.Contains("邮箱/用户名或密码错误", context.ViewModel.ExternalAccountStatusMessage, StringComparison.Ordinal);
        Assert.False(context.ViewModel.IsExternalLoggedIn);
        Assert.Equal("wrong-password", context.ViewModel.ExternalPassword);
        Assert.False(context.ViewModel.LogoutExternalAccountCommand.CanExecute(null));
    }

    [Fact]
    public async Task LoginExternalAccountCommand_WithNonLoopbackHttpServer_ShowsValidationErrorWithoutRequest()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.SelectedAccountMode = context.ViewModel.AccountModeOptions.Single(option => option.Mode == AccountMode.ExternalYggdrasil);
        context.ViewModel.ExternalAuthServer = "http://example.com/api/yggdrasil";
        context.ViewModel.ExternalEmail = "player@example.com";
        context.ViewModel.ExternalPassword = "secret";

        await context.ViewModel.LoginExternalAccountCommand.ExecuteAsync(null);

        Assert.Equal(0, context.ExternalAccount.LoginCount);
        Assert.True(context.ViewModel.ExternalAccountStatusIsError);
        Assert.Contains("HTTPS", context.ViewModel.ExternalAccountStatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoginExternalAccountCommand_WhenFieldsMissing_CannotExecute()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.LoginExternalAccountCommand.CanExecute(null));
        context.ViewModel.SelectedAccountMode = context.ViewModel.AccountModeOptions.Single(option => option.Mode == AccountMode.ExternalYggdrasil);
        context.ViewModel.ExternalAuthServer = "http://127.0.0.1:18766";
        context.ViewModel.ExternalEmail = "player@example.com";
        context.ViewModel.ExternalPassword = "secret";

        Assert.True(context.ViewModel.LoginExternalAccountCommand.CanExecute(null));
    }

    [Fact]
    public async Task LogoutExternalAccountCommand_ClearsSessionAndPassword()
    {
        using var settings = new SettingsContext();
        await settings.ViewModel.OnNavigatedToAsync();
        settings.ViewModel.SelectedAccountMode = settings.ViewModel.AccountModeOptions.Single(option => option.Mode == AccountMode.ExternalYggdrasil);
        settings.ViewModel.ExternalAuthServer = "http://127.0.0.1:18766";
        settings.ViewModel.ExternalEmail = "player@example.com";
        settings.ExternalAccount.CurrentSession = new ExternalAccountSessionInfo
        {
            AuthServer = "http://127.0.0.1:18766",
            Email = "player@example.com",
            PlayerName = "AuthProbe",
            Uuid = "11111111-2222-3333-4444-555555555555"
        };
        await settings.ViewModel.SaveCommand.ExecuteAsync(null);
        settings.ViewModel.ExternalPassword = "secret-password";
        Assert.True(settings.ViewModel.IsExternalLoggedIn);
        Assert.True(settings.ViewModel.LogoutExternalAccountCommand.CanExecute(null));

        settings.ViewModel.LogoutExternalAccountCommand.Execute(null);

        Assert.Equal(1, settings.ExternalAccount.LogoutCount);
        Assert.Null(settings.ExternalAccount.CurrentSession);
        Assert.False(settings.ViewModel.IsExternalLoggedIn);
        Assert.Equal(string.Empty, settings.ViewModel.ExternalPassword);
        Assert.Contains("已退出外置登录", settings.ViewModel.ExternalAccountStatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveCommand_ExternalAccount_PersistsModeServerAndEmailWithoutPassword()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.SelectedAccountMode = context.ViewModel.AccountModeOptions.Single(option => option.Mode == AccountMode.ExternalYggdrasil);
        context.ViewModel.ExternalAuthServer = "  http://127.0.0.1:18766/  ";
        context.ViewModel.ExternalEmail = " player@example.com ";
        context.ViewModel.ExternalPassword = "secret-password";

        await context.ViewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(1, context.Settings.SaveCount);
        Assert.Equal(AccountMode.ExternalYggdrasil, context.Settings.LastSaved?.AccountMode);
        Assert.Equal("http://127.0.0.1:18766", context.Settings.LastSaved?.ExternalAuthServer);
        Assert.Equal("player@example.com", context.Settings.LastSaved?.ExternalEmail);
        Assert.Equal(string.Empty, context.ViewModel.ExternalPassword);
        Assert.True(context.ViewModel.HasSaveStatus);
        Assert.True(context.ViewModel.SaveStatusIsSuccess);
    }

    [Fact]
    public async Task SaveCommand_ExternalAccountWithUnsafeServer_ShowsErrorAndDoesNotPersist()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        context.ViewModel.SelectedAccountMode = context.ViewModel.AccountModeOptions.Single(option => option.Mode == AccountMode.ExternalYggdrasil);
        context.ViewModel.ExternalAuthServer = "http://example.com/api/yggdrasil";
        context.ViewModel.ExternalEmail = "player@example.com";

        await context.ViewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(0, context.Settings.SaveCount);
        Assert.True(context.ViewModel.HasSaveStatus);
        Assert.True(context.ViewModel.SaveStatusIsError);
        Assert.Contains("HTTPS", context.ViewModel.SaveStatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithExistingSession_MarksLoggedIn()
    {
        using var context = new SettingsContext();
        var settings = context.DefaultSettings with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "http://127.0.0.1:18766",
            ExternalEmail = "player@example.com"
        };
        context.Settings.Settings = settings;
        context.ExternalAccount.CurrentSession = new ExternalAccountSessionInfo
        {
            AuthServer = "http://127.0.0.1:18766",
            Email = "player@example.com",
            PlayerName = "AuthProbe",
            Uuid = "11111111-2222-3333-4444-555555555555"
        };

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.IsExternalLoggedIn);
        Assert.True(context.ViewModel.HasExternalAccountStatus);
        Assert.Contains("已登录：AuthProbe", context.ViewModel.ExternalAccountStatusMessage, StringComparison.Ordinal);
    }


    [Fact]
    public async Task JavaDownloadSourceOptions_DefaultToMojangAndExposeDescriptions()
    {
        using var context = new SettingsContext();

        Assert.Equal(2, context.ViewModel.JavaDownloadSourceOptions.Count);
        Assert.Equal([JavaDownloadSource.Mojang, JavaDownloadSource.Adoptium], context.ViewModel.JavaDownloadSourceOptions.Select(option => option.Source));
        Assert.Equal(JavaDownloadSource.Mojang, context.ViewModel.SelectedJavaDownloadSourceOption.Source);
        Assert.All(context.ViewModel.JavaDownloadSourceOptions, option =>
        {
            Assert.False(string.IsNullOrWhiteSpace(option.Label));
            Assert.False(string.IsNullOrWhiteSpace(option.Description));
            Assert.Equal(option.Label, option.ToString());
        });
        Assert.Contains("launchermeta.mojang.com", context.ViewModel.JavaDownloadSourceHint, StringComparison.Ordinal);
        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal(JavaDownloadSource.Mojang, context.ViewModel.SelectedJavaDownloadSourceOption.Source);
        Assert.Equal(0, context.Settings.SaveCount);
    }

    [Fact]
    public async Task JavaDownloadSource_Adoptium_IsSelectedFromSettingsAndPersistedOnSave()
    {
        using var context = new SettingsContext();
        context.Settings.Settings = context.DefaultSettings with { JavaDownloadSource = JavaDownloadSource.Adoptium };
        await context.ViewModel.OnNavigatedToAsync();

        Assert.Equal(JavaDownloadSource.Adoptium, context.ViewModel.SelectedJavaDownloadSourceOption.Source);
        Assert.Contains("api.adoptium.net", context.ViewModel.JavaDownloadSourceHint, StringComparison.Ordinal);
        Assert.Contains("github.com", context.ViewModel.JavaDownloadSourceHint, StringComparison.Ordinal);
        Assert.Contains("SHA-256", context.ViewModel.SelectedJavaDownloadSourceOption.Description, StringComparison.Ordinal);

        context.ViewModel.SelectedJavaDownloadSourceOption = context.ViewModel.JavaDownloadSourceOptions.Single(option => option.Source == JavaDownloadSource.Mojang);
        await context.ViewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(1, context.Settings.SaveCount);
        Assert.Equal(JavaDownloadSource.Mojang, context.Settings.LastSaved!.JavaDownloadSource);
        Assert.Contains("launchermeta.mojang.com", context.ViewModel.JavaDownloadSourceHint, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DownloadJavaCommand_WithAdoptiumSource_PassesSourceAndShowsAdoptiumMessages()
    {
        using var context = new SettingsContext();
        context.Settings.Settings = context.DefaultSettings with { JavaDownloadSource = JavaDownloadSource.Adoptium };
        await context.ViewModel.OnNavigatedToAsync();
        var downloaded = Path.Combine(context.Temp.Path, "data", "java", "adoptium-21", "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
        Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
        await File.WriteAllTextAsync(downloaded, "stub");
        string? initialMessage = null;
        context.JavaInstall.Handler = (major, source, progress, ct) =>
        {
            initialMessage = context.ViewModel.JavaDownloadStatusMessage;
            progress?.Report(new JavaInstallProgress(0.5, "正在下载 Adoptium Temurin Java 21 运行时…"));
            return Task.FromResult(JavaInstallResult.Success(downloaded, 21, "Eclipse Adoptium 21.0.13.1 (x64)", 1024, 3));
        };
        context.Java.Runtimes.Insert(0, TestData.Java(21));

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);

        Assert.Contains("正在准备下载 Java 21（Adoptium Temurin）运行时", initialMessage, StringComparison.Ordinal);
        Assert.Equal([21], context.JavaInstall.RequestedMajors);
        Assert.Equal([JavaDownloadSource.Adoptium], context.JavaInstall.RequestedSources);
        Assert.Equal(downloaded, context.ViewModel.JavaExecutablePath);
        Assert.True(context.ViewModel.JavaDownloadStatusIsSuccess);
        Assert.Contains("已下载并安装 Java 21", context.ViewModel.JavaDownloadStatusMessage, StringComparison.Ordinal);
        Assert.Contains("Eclipse Adoptium 21.0.13.1 (x64)", context.ViewModel.JavaDownloadStatusMessage, StringComparison.Ordinal);
        Assert.Equal("下载并安装 Java", context.ViewModel.JavaDownloadButtonText);
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));
    }


    [Fact]
    public async Task DetectJava_ExposesSelectableRuntimesAndUseFillsJavaPath()
    {
        using var context = new SettingsContext();
        context.Java.Runtimes.Clear();
        var java25 = Path.Combine(context.Temp.Path, "jdk25", "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
        var java21 = Path.Combine(context.Temp.Path, "jdk21", "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
        Directory.CreateDirectory(Path.GetDirectoryName(java25)!);
        Directory.CreateDirectory(Path.GetDirectoryName(java21)!);
        await File.WriteAllTextAsync(java25, "stub");
        await File.WriteAllTextAsync(java21, "stub");
        context.Java.Runtimes.Add(TestData.Java(25, java25));
        context.Java.Runtimes.Add(TestData.Java(21, java21));

        await context.ViewModel.OnNavigatedToAsync();

        Assert.True(context.ViewModel.HasDetectedJavaRuntimes);
        Assert.Equal(2, context.ViewModel.DetectedJavaRuntimes.Count);
        Assert.Contains("已检测到 2 个 Java 运行时", context.ViewModel.JavaDiscoveryDetail, StringComparison.Ordinal);
        Assert.Contains("使用", context.ViewModel.JavaDiscoveryDetail, StringComparison.Ordinal);
        Assert.Equal([java25, java21], context.ViewModel.DetectedJavaRuntimes.Select(item => item.ExecutablePath));
        var item21 = context.ViewModel.DetectedJavaRuntimes.Single(item => item.MajorVersion == 21);
        Assert.Equal(java21, item21.ExecutablePath);
        Assert.False(string.IsNullOrWhiteSpace(item21.DisplayName));
        Assert.Contains(java21, item21.UseAutomationName, StringComparison.Ordinal);

        item21.UseCommand.Execute(null);

        Assert.Equal(java21, context.ViewModel.JavaExecutablePath);
        await context.ViewModel.SaveCommand.ExecuteAsync(null);
        Assert.Equal(1, context.Settings.SaveCount);
        Assert.Equal(java21, context.Settings.LastSaved!.JavaExecutablePath);
    }

    [Fact]
    public async Task DetectJava_WhenNoRuntimes_ClearsSelectableList()
    {
        using var context = new SettingsContext();
        context.Java.Runtimes.Clear();

        await context.ViewModel.OnNavigatedToAsync();

        Assert.False(context.ViewModel.HasDetectedJavaRuntimes);
        Assert.Empty(context.ViewModel.DetectedJavaRuntimes);
        Assert.Contains("未检测到 Java 运行时", context.ViewModel.JavaDiscoveryDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefreshJava_ReplacesSelectableRuntimeList()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal(2, context.ViewModel.DetectedJavaRuntimes.Count);
        context.Java.Runtimes.Clear();
        context.Java.Runtimes.Add(TestData.Java(25));
        context.Java.Runtimes.Add(TestData.Java(21));
        context.Java.Runtimes.Add(TestData.Java(17));

        await context.ViewModel.RefreshJavaCommand.ExecuteAsync(null);

        Assert.Equal(3, context.ViewModel.DetectedJavaRuntimes.Count);
        Assert.Equal([25, 21, 17], context.ViewModel.DetectedJavaRuntimes.Select(item => item.MajorVersion));
        Assert.True(context.ViewModel.HasDetectedJavaRuntimes);
        Assert.Contains("已检测到 3 个 Java 运行时", context.ViewModel.JavaDiscoveryDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancelJavaDownloadCommand_CancelsInFlightDownloadAndAllowsRetry()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        Assert.False(context.ViewModel.CancelJavaDownloadCommand.CanExecute(null));
        context.JavaInstall.Handler = async (major, source, progress, ct) =>
        {
            progress?.Report(new JavaInstallProgress(0.05, "正在下载 Java 21 运行时…"));
            await Task.Delay(Timeout.Infinite, ct);
            return JavaInstallResult.Success("/tmp/never", 21, "never", 1, 1);
        };

        var task = context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => context.JavaInstall.RequestedMajors.Count == 1, "进入 Java 下载");
        Assert.True(context.ViewModel.CancelJavaDownloadCommand.CanExecute(null));
        Assert.True(context.ViewModel.IsDownloadingJava);

        Assert.True(context.ViewModel.IsJavaDownloadCancellable);
        context.ViewModel.CancelJavaDownloadCommand.Execute(null);
        Assert.False(context.ViewModel.IsJavaDownloadCancellable);
        await task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.ShowJavaDownloadProgress);
        Assert.Equal(0, context.ViewModel.JavaDownloadProgressPercent);
        Assert.True(context.ViewModel.HasJavaDownloadStatus);
        Assert.True(context.ViewModel.JavaDownloadStatusIsError);
        Assert.False(context.ViewModel.JavaDownloadStatusIsSuccess);
        Assert.Contains("Java 下载已取消", context.ViewModel.JavaDownloadStatusMessage, StringComparison.Ordinal);
        Assert.False(context.ViewModel.CancelJavaDownloadCommand.CanExecute(null));
        Assert.True(context.ViewModel.DownloadJavaCommand.CanExecute(null));
        Assert.Equal(string.Empty, context.ViewModel.JavaExecutablePath);
        Assert.Equal(0, context.Settings.SaveCount);
        Assert.Equal([JavaDownloadSource.Mojang], context.JavaInstall.RequestedSources);

        // 取消后再次下载可正常完成。
        var downloaded = Path.Combine(context.Temp.Path, "data", "java", "java-runtime-delta", "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
        Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
        await File.WriteAllTextAsync(downloaded, "stub");
        context.JavaInstall.Handler = (major, source, progress, ct) => Task.FromResult(JavaInstallResult.Success(downloaded, 21, "Eclipse Adoptium 21.0.13.1 (x64)", 1024, 3));
        context.Java.Runtimes.Insert(0, TestData.Java(21));

        await context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);

        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.True(context.ViewModel.JavaDownloadStatusIsSuccess);
        Assert.Equal(downloaded, context.ViewModel.JavaExecutablePath);
        Assert.False(context.ViewModel.IsJavaDownloadCancellable);
        Assert.False(context.ViewModel.CancelJavaDownloadCommand.CanExecute(null));
    }

    [Fact]
    public async Task DownloadJavaCommand_AfterInstallReturns_HidesCancelBeforeRefreshFinishes()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        var downloaded = Path.Combine(context.Temp.Path, "data", "java", "adoptium-21", "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
        Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
        await File.WriteAllTextAsync(downloaded, "stub");
        context.JavaInstall.Handler = (_, _, _, _) => Task.FromResult(JavaInstallResult.Success(downloaded, 21, "Eclipse Adoptium 21.0.13.1 (x64)", 1024, 3));
        var detectStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseDetect = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Java.DiscoverHandler = async _ =>
        {
            detectStarted.TrySetResult();
            await releaseDetect.Task;
            return context.Java.Runtimes.ToList();
        };

        var task = context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        await detectStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // 安装已返回、正在收尾重新探测：下载仍标记为进行中，但取消入口已关闭且点击取消无效。
        Assert.True(context.ViewModel.IsDownloadingJava);
        Assert.False(context.ViewModel.IsJavaDownloadCancellable);
        Assert.False(context.ViewModel.CancelJavaDownloadCommand.CanExecute(null));
        context.ViewModel.CancelJavaDownloadCommand.Execute(null);
        releaseDetect.SetResult();
        await task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(context.ViewModel.IsDownloadingJava);
        Assert.True(context.ViewModel.JavaDownloadStatusIsSuccess);
        Assert.Equal(downloaded, context.ViewModel.JavaExecutablePath);
        Assert.False(context.ViewModel.CancelJavaDownloadCommand.CanExecute(null));
    }

    [Fact]
    public async Task ConcurrentDetections_OnlyLatestResultPopulatesDetectedList()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        var downloaded = Path.Combine(context.Temp.Path, "data", "java", "adoptium-21", "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
        Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
        await File.WriteAllTextAsync(downloaded, "stub");
        context.JavaInstall.Handler = (_, _, _, _) => Task.FromResult(JavaInstallResult.Success(downloaded, 21, "Eclipse Adoptium 21.0.13.1 (x64)", 1024, 3));
        var firstDetectStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstDetect = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondDetectStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecondDetect = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        context.Java.DiscoverHandler = async _ =>
        {
            var call = Interlocked.Increment(ref calls);
            if (call == 1)
            {
                firstDetectStarted.TrySetResult();
                await releaseFirstDetect.Task;
                return [TestData.Java(17), TestData.Java(8)];
            }
            secondDetectStarted.TrySetResult();
            await releaseSecondDetect.Task;
            return [TestData.Java(21)];
        };

        // 下载完成后的重新探测先启动；用户随后点「重新检测」启动新一轮。两轮重叠时只允许最新一轮写列表。
        var downloadTask = context.ViewModel.DownloadJavaCommand.ExecuteAsync(null);
        await firstDetectStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var refreshTask = context.ViewModel.RefreshJavaCommand.ExecuteAsync(null);
        await secondDetectStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        releaseSecondDetect.SetResult();
        await refreshTask.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Single(context.ViewModel.DetectedJavaRuntimes);
        Assert.Equal(21, context.ViewModel.DetectedJavaRuntimes[0].MajorVersion);

        releaseFirstDetect.SetResult();
        await downloadTask.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(context.ViewModel.JavaDownloadStatusIsSuccess);
        Assert.Single(context.ViewModel.DetectedJavaRuntimes);
        Assert.Equal(21, context.ViewModel.DetectedJavaRuntimes[0].MajorVersion);
        Assert.True(context.ViewModel.HasDetectedJavaRuntimes);
        Assert.Contains("已检测到 1 个 Java 运行时", context.ViewModel.JavaDiscoveryDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefreshJava_WhenNoRuntimesOrDiscoveryFails_ClearsExistingSelectionList()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        Assert.Equal(2, context.ViewModel.DetectedJavaRuntimes.Count);

        context.Java.Runtimes.Clear();
        await context.ViewModel.RefreshJavaCommand.ExecuteAsync(null);
        Assert.Empty(context.ViewModel.DetectedJavaRuntimes);
        Assert.False(context.ViewModel.HasDetectedJavaRuntimes);
        Assert.Contains("未检测到 Java 运行时", context.ViewModel.JavaDiscoveryDetail, StringComparison.Ordinal);

        context.Java.Runtimes.Add(TestData.Java(21));
        await context.ViewModel.RefreshJavaCommand.ExecuteAsync(null);
        Assert.Single(context.ViewModel.DetectedJavaRuntimes);

        context.Java.DiscoverHandler = _ => Task.FromException<IReadOnlyList<JavaRuntime>>(new InvalidOperationException("探测失败"));
        await context.ViewModel.RefreshJavaCommand.ExecuteAsync(null);
        Assert.Empty(context.ViewModel.DetectedJavaRuntimes);
        Assert.False(context.ViewModel.HasDetectedJavaRuntimes);
        Assert.Contains("检测 Java 时出错：探测失败", context.ViewModel.JavaDiscoveryDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DetectJava_UseFillsPathAndShowsUnsavedFeedback()
    {
        using var context = new SettingsContext();
        await context.ViewModel.OnNavigatedToAsync();
        var item = context.ViewModel.DetectedJavaRuntimes[0];

        item.UseCommand.Execute(null);

        Assert.Equal(item.ExecutablePath, context.ViewModel.JavaExecutablePath);
        Assert.True(context.ViewModel.HasSaveStatus);
        Assert.True(context.ViewModel.SaveStatusIsSuccess);
        Assert.Contains("已填入 Java 路径", context.ViewModel.SaveStatusMessage, StringComparison.Ordinal);
        Assert.Contains("保存设置", context.ViewModel.SaveStatusMessage, StringComparison.Ordinal);
        Assert.Equal(0, context.Settings.SaveCount);
    }

    private sealed class SettingsContext : IDisposable
    {
        private readonly ScopedSynchronizationContext _syncContext = new();

        public SettingsContext()
        {
            Paths = AppPaths.CreatePortable(Temp.Path);
            DefaultSettings = LauncherSettings.CreateDefault(Path.Combine(Temp.Path, "game"));
            Settings = new FakeSettingsService(DefaultSettings);
            Java.Runtimes.Add(TestData.Java(17));
            Java.Runtimes.Add(TestData.Java(21));
            ViewModel = new SettingsPageViewModel(
                Settings,
                ExternalAccount,
                Java,
                JavaInstall,
                Paths,
                NullLogger<SettingsPageViewModel>.Instance);
        }

        public TempDirectory Temp { get; } = new();

        public AppPaths Paths { get; }

        public LauncherSettings DefaultSettings { get; }

        public FakeSettingsService Settings { get; }

        public FakeExternalAccountService ExternalAccount { get; } = new();

        public FakeJavaRuntimeProvider Java { get; } = new();

        public FakeJavaInstallService JavaInstall { get; } = new();

        public SettingsPageViewModel ViewModel { get; }

        public void Dispose()
        {
            _syncContext.Dispose();
            Temp.Dispose();
        }
    }
}
