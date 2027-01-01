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
            NullLogger<VersionsPageViewModel>.Instance);

        viewModel.OpenSettingsCommand.Execute(null);

        Assert.Equal(PageKeys.Settings, requested);
    }
}
