using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;
using FoxesLauncher.Desktop.Services;
using FoxesLauncher.Desktop.ViewModels;
using FoxesLauncher.Platform;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Desktop.Tests;

public sealed class MainWindowViewModelTests
{
    [Fact]
    public async Task InitializeAndNavigation_ActivatesPages()
    {
        using var temp = new TempDirectory();
        var settings = new FakeSettingsService(LauncherSettings.CreateDefault(Path.Combine(temp.Path, "game")));
        var launcher = new FakeGameLauncher { Versions = [TestData.Version("1.20.1")] };
        var install = new FakeGameInstallService
        {
            AvailableVersions =
            [
                new RemoteVersion
                {
                    Id = "1.21.8",
                    Type = "release",
                    ReleaseTime = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
                    IsLatestRelease = true
                }
            ]
        };
        var java = new FakeJavaRuntimeProvider();
        java.Runtimes.Add(TestData.Java(17));
        var navigation = new NavigationService();
        var paths = AppPaths.CreatePortable(temp.Path);
        var externalAccount = new FakeExternalAccountService();

        var home = new HomePageViewModel(
            launcher,
            install,
            new FakeGameInstanceService(),
            new FakeModCatalogService(),
            new FakeExternalShell(),
            java,
            new FakeJavaInstallService(),
            settings,
            externalAccount,
            new FakeVersionLaunchOptionsService(),
            navigation,
            NullLogger<HomePageViewModel>.Instance);
        var versions = new VersionsPageViewModel(launcher, settings, navigation, new FakeInstanceBackupService(), new FakeModpackExportService(), new FakeGameInstanceService(), new FakeVersionLaunchOptionsService(), NullLogger<VersionsPageViewModel>.Instance);
        var loaderInstall = new FakeLoaderInstallService();
        var installPage = new InstallPageViewModel(install, loaderInstall, new FakeModpackImportService(), launcher, settings, navigation, NullLogger<InstallPageViewModel>.Instance);
        var settingsPage = new SettingsPageViewModel(settings, externalAccount, java, new FakeJavaInstallService(), paths, NullLogger<SettingsPageViewModel>.Instance);
        var resourcePacks = new ResourcePacksPageViewModel(launcher, settings, new FakeResourcePackService(), new FakeExternalShell(), NullLogger<ResourcePacksPageViewModel>.Instance);
        using var main = new MainWindowViewModel(
            home,
            versions,
            installPage,
            resourcePacks,
            settingsPage,
            navigation,
            NullLogger<MainWindowViewModel>.Instance);

        Assert.Equal(["首页", "游戏版本", "安装版本", "资源包", "设置"], main.NavigationItems.Select(item => item.Label));
        Assert.Same(home, main.CurrentPage);
        Assert.Same(home, main.SelectedNavigationItem?.Page);

        await main.InitializeAsync();

        Assert.Equal(1, launcher.VersionRequestCount);
        Assert.Equal("1.20.1", home.SelectedVersion?.Id);
        Assert.Equal("1.20.1", home.Versions.Single().Id);

        navigation.NavigateTo(PageKeys.Settings);

        Assert.Same(settingsPage, main.CurrentPage);
        Assert.Same(settingsPage, main.SelectedNavigationItem?.Page);
        await AsyncTest.WaitUntilAsync(() => settingsPage.GameDirectory == settings.Settings.GameDirectory, "设置页加载");

        main.SelectedNavigationItem = main.NavigationItems.Single(item => item.Page.PageKey == PageKeys.Versions);
        Assert.Same(versions, main.CurrentPage);
        await AsyncTest.WaitUntilAsync(() => versions.HasVersions, "版本页加载");
        Assert.Equal("1.20.1", versions.Versions.Single().Id);

        main.SelectedNavigationItem = main.NavigationItems.Single(item => item.Page.PageKey == PageKeys.Install);
        Assert.Same(installPage, main.CurrentPage);
        await AsyncTest.WaitUntilAsync(() => installPage.HasVersions, "安装页加载");
        Assert.Equal("1.21.8", installPage.SelectedVersion?.Id);
        Assert.Equal(DownloadSource.Official, install.LastAvailableSource);

        main.SelectedNavigationItem = main.NavigationItems.Single(item => item.Page.PageKey == PageKeys.ResourcePacks);
        Assert.Same(resourcePacks, main.CurrentPage);
        await AsyncTest.WaitUntilAsync(() => resourcePacks.HasVersions, "资源包页加载");
        Assert.Equal("1.20.1", resourcePacks.SelectedVersion?.Id);
    }
}
