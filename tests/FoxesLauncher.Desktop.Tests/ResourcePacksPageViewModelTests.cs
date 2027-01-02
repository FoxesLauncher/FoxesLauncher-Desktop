using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;
using FoxesLauncher.Desktop.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Desktop.Tests;

public sealed class ResourcePacksPageViewModelTests
{
    private const string VersionId = "1.21.8-fabric-0.20.1";
    // 必须使用当前平台上的绝对路径：Linux 上 "D:\\game" 不是绝对路径，会让页面的游戏目录校验失败。
    private static readonly string Game = Path.Combine(Path.GetTempPath(), "foxes-resource-pack-tests-game");

    private static ResourcePackInfo Pack(string name, bool enabled = false, ResourcePackKind kind = ResourcePackKind.Zip, long size = 1024) => new()
    {
        Name = name,
        DisplayName = kind == ResourcePackKind.Zip ? Path.GetFileNameWithoutExtension(name) : name,
        Kind = kind,
        SizeBytes = size,
        IsEnabled = enabled
    };

    private static (ResourcePacksPageViewModel ViewModel, FakeGameLauncher Launcher, FakeResourcePackService Service, FakeExternalShell Shell) CreateContext(
        TempDirectory temp,
        FakeGameLauncher? launcher = null,
        FakeResourcePackService? service = null,
        FakeExternalShell? shell = null,
        string? gameDirectory = null)
    {
        var game = gameDirectory ?? Game;
        var settings = new FakeSettingsService(LauncherSettings.CreateDefault(game));
        var actualLauncher = launcher ?? new FakeGameLauncher();
        var actualService = service ?? new FakeResourcePackService();
        var actualShell = shell ?? new FakeExternalShell();
        var viewModel = new ResourcePacksPageViewModel(
            actualLauncher,
            settings,
            actualService,
            actualShell,
            NullLogger<ResourcePacksPageViewModel>.Instance);
        return (viewModel, actualLauncher, actualService, actualShell);
    }

    private static FakeGameLauncher LauncherWithFabric() => new()
    {
        Versions =
        [
            TestData.Version("broken", broken: true),
            TestData.Version(VersionId, minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
        ]
    };

    [Fact]
    public async Task OnNavigatedToAsync_LoadsVersionsAndResourcePacks()
    {
        using var temp = new TempDirectory();
        var service = new FakeResourcePackService
        {
            ListResult = ResourcePackListResult.Success(
            [
                Pack("FoxesPack.zip", enabled: true, size: 2_097_152),
                Pack("FolderPack", kind: ResourcePackKind.Folder, size: 512)
            ])
        };
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), service);

        await viewModel.OnNavigatedToAsync();

        Assert.Equal(2, viewModel.Versions.Count);
        Assert.True(viewModel.HasVersions);
        Assert.False(viewModel.ShowEmptyState);
        Assert.False(viewModel.HasError);
        Assert.Equal("1.21.8-fabric-0.20.1", viewModel.SelectedVersion?.Id);
        Assert.Equal((Game, VersionId), Assert.Single(service.ListRequests));
        Assert.Equal(2, viewModel.Packs.Count);
        Assert.True(viewModel.HasPacks);
        Assert.False(viewModel.ShowEmptyPacks);
        Assert.Equal("共 2 个资源包（1 个已启用）", viewModel.PackCountLabel);
        Assert.Contains("versions\\1.21.8-fabric-0.20.1", viewModel.InstanceHint, StringComparison.Ordinal);
        Assert.Equal("FoxesPack", viewModel.Packs[0].DisplayName);
        Assert.Equal("已启用 · ZIP · 2.0 MB · FoxesPack.zip", viewModel.Packs[0].DetailLabel);
        Assert.Equal("禁用", viewModel.Packs[0].ToggleButtonText);
        Assert.Equal("FolderPack", viewModel.Packs[1].DisplayName);
        Assert.Equal("未启用 · 文件夹 · 512 B · FolderPack", viewModel.Packs[1].DetailLabel);
        Assert.Equal("启用", viewModel.Packs[1].ToggleButtonText);
        Assert.True(viewModel.ImportResourcePackCommand.CanExecute(null));
        Assert.True(viewModel.OpenFolderCommand.CanExecute(null));
        Assert.True(viewModel.IsVersionSelectionEnabled);
        Assert.False(viewModel.HasMessage);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenNoPacks_ShowsEmptyHint()
    {
        using var temp = new TempDirectory();
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric());

        await viewModel.OnNavigatedToAsync();

        Assert.False(viewModel.HasPacks);
        Assert.True(viewModel.ShowEmptyPacks);
        Assert.Equal("暂无资源包", viewModel.PackCountLabel);
        Assert.False(viewModel.HasMessage);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenGameDirectoryInvalid_ShowsError()
    {
        using var temp = new TempDirectory();
        var launcher = LauncherWithFabric();
        var (viewModel, _, service, _) = CreateContext(temp, launcher, gameDirectory: "relative/game");

        await viewModel.OnNavigatedToAsync();

        Assert.True(viewModel.HasError);
        Assert.Contains("尚未设置为有效的绝对路径", viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(viewModel.Versions);
        Assert.False(viewModel.HasVersions);
        Assert.Equal(0, launcher.VersionRequestCount);
        Assert.Empty(service.ListRequests);
        Assert.False(viewModel.ImportResourcePackCommand.CanExecute(null));
        Assert.False(viewModel.OpenFolderCommand.CanExecute(null));
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenLauncherThrows_ShowsError()
    {
        using var temp = new TempDirectory();
        var launcher = new FakeGameLauncher { VersionListException = new IOException("磁盘读取失败") };
        var (viewModel, _, _, _) = CreateContext(temp, launcher);

        await viewModel.OnNavigatedToAsync();

        Assert.True(viewModel.HasError);
        Assert.Contains("读取游戏版本失败", viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("磁盘读取失败", viewModel.ErrorMessage, StringComparison.Ordinal);
        Assert.False(viewModel.HasVersions);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenListFailsOrThrows_ShowsError()
    {
        using var temp = new TempDirectory();
        var failing = new FakeResourcePackService
        {
            ListHandler = (_, _) => Task.FromResult(ResourcePackListResult.Failure("读取 resourcepacks 目录失败：拒绝访问。"))
        };
        var (failingVm, _, _, _) = CreateContext(temp, LauncherWithFabric(), failing);

        await failingVm.OnNavigatedToAsync();

        Assert.True(failingVm.HasMessage);
        Assert.True(failingVm.MessageIsError);
        Assert.Equal("读取 resourcepacks 目录失败：拒绝访问。", failingVm.Message);
        Assert.Equal("读取失败", failingVm.PackCountLabel);
        Assert.False(failingVm.HasPacks);
        Assert.False(failingVm.ShowEmptyPacks);

        var throwing = new FakeResourcePackService
        {
            ListHandler = (_, _) => throw new IOException("目录不可读")
        };
        var (throwingVm, _, _, _) = CreateContext(temp, LauncherWithFabric(), throwing);
        await throwingVm.OnNavigatedToAsync();
        Assert.True(throwingVm.HasMessage);
        Assert.True(throwingVm.MessageIsError);
        Assert.Contains("读取资源包列表失败", throwingVm.Message, StringComparison.Ordinal);
        Assert.Contains("目录不可读", throwingVm.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithOptionsWarning_ShowsWarningAndPacks()
    {
        using var temp = new TempDirectory();
        var service = new FakeResourcePackService
        {
            ListResult = ResourcePackListResult.Success(
                [Pack("FoxesPack.zip")],
                "options.txt 中的 resourcePacks 配置无法解析，已按未启用显示资源包。")
        };
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), service);

        await viewModel.OnNavigatedToAsync();

        Assert.Single(viewModel.Packs);
        Assert.True(viewModel.HasPacks);
        Assert.True(viewModel.HasMessage);
        Assert.True(viewModel.MessageIsError);
        Assert.Equal("options.txt 中的 resourcePacks 配置无法解析，已按未启用显示资源包。", viewModel.Message);
    }

    [Fact]
    public async Task SelectedVersionChange_ReloadsPacksAndClearsMessage()
    {
        using var temp = new TempDirectory();
        var service = new FakeResourcePackService
        {
            ListHandler = (_, versionId) => Task.FromResult(versionId == VersionId
                ? ResourcePackListResult.Success([Pack("FoxesPack.zip")])
                : ResourcePackListResult.Success([Pack("OtherPack.zip")]))
        };
        var launcher = new FakeGameLauncher
        {
            Versions =
            [
                TestData.Version("1.20.1"),
                TestData.Version(VersionId, minecraftVersion: "1.21.8", loader: GameLoaderKind.Fabric, requiredJavaMajor: 21)
            ]
        };
        var (viewModel, _, _, _) = CreateContext(temp, launcher, service);
        await viewModel.OnNavigatedToAsync();
        Assert.Equal("1.20.1", viewModel.SelectedVersion?.Id);
        Assert.Equal("OtherPack.zip", Assert.Single(viewModel.Packs).Name);
        service.SetEnabledHandler = (_, _, _, _) => Task.FromResult(ResourcePackOperationResult.Failure("写入 options.txt 失败：拒绝访问。"));
        await viewModel.Packs.Single().ToggleCommand.ExecuteAsync(null);
        Assert.True(viewModel.HasMessage);
        Assert.True(viewModel.MessageIsError);

        viewModel.SelectedVersion = viewModel.Versions.Single(version => version.Id == VersionId);
        await AsyncTest.WaitUntilAsync(() => viewModel.Packs.Count == 1 && viewModel.Packs[0].Name == "FoxesPack.zip", "切换版本后重新读取资源包");

        Assert.Equal(2, service.ListRequests.Count);
        Assert.Equal((Game, VersionId), service.ListRequests[1]);
        Assert.False(viewModel.HasMessage);
        Assert.Equal("共 1 个资源包（0 个已启用）", viewModel.PackCountLabel);
    }

    [Fact]
    public async Task ToggleCommand_EnablesAndDisablesPackAndReloads()
    {
        using var temp = new TempDirectory();
        var enabled = false;
        var service = new FakeResourcePackService
        {
            ListHandler = (_, _) => Task.FromResult(ResourcePackListResult.Success([Pack("FoxesPack.zip", enabled: enabled, size: 2_097_152)])),
            SetEnabledHandler = (_, _, name, value) =>
            {
                enabled = value;
                return Task.FromResult(ResourcePackOperationResult.Success(name, isEnabled: value));
            }
        };
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), service);
        await viewModel.OnNavigatedToAsync();
        Assert.False(viewModel.Packs.Single().IsEnabled);

        await viewModel.Packs.Single().ToggleCommand.ExecuteAsync(null);

        var request = Assert.Single(service.SetEnabledRequests);
        Assert.Equal((Game, VersionId, "FoxesPack.zip", true), request);
        Assert.True(viewModel.HasMessage);
        Assert.False(viewModel.MessageIsError);
        Assert.Equal("已启用资源包 FoxesPack.zip。", viewModel.Message);
        Assert.True(viewModel.Packs.Single().IsEnabled);
        Assert.Equal("禁用", viewModel.Packs.Single().ToggleButtonText);
        Assert.Equal("共 1 个资源包（1 个已启用）", viewModel.PackCountLabel);
        Assert.False(viewModel.IsBusy);

        await viewModel.Packs.Single().ToggleCommand.ExecuteAsync(null);

        Assert.Equal(2, service.SetEnabledRequests.Count);
        Assert.False(service.SetEnabledRequests[1].Enabled);
        Assert.Equal("已禁用资源包 FoxesPack.zip。", viewModel.Message);
        Assert.False(viewModel.Packs.Single().IsEnabled);
        Assert.Equal("共 1 个资源包（0 个已启用）", viewModel.PackCountLabel);
    }

    [Fact]
    public async Task ToggleCommand_WhenServiceFails_ShowsErrorAndKeepsList()
    {
        using var temp = new TempDirectory();
        var service = new FakeResourcePackService
        {
            ListResult = ResourcePackListResult.Success([Pack("FoxesPack.zip")]),
            SetEnabledHandler = (_, _, _, _) => Task.FromResult(ResourcePackOperationResult.Failure("写入 options.txt 失败：拒绝访问。"))
        };
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), service);
        await viewModel.OnNavigatedToAsync();

        await viewModel.Packs.Single().ToggleCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasMessage);
        Assert.True(viewModel.MessageIsError);
        Assert.Equal("写入 options.txt 失败：拒绝访问。", viewModel.Message);
        Assert.Single(viewModel.Packs);
        Assert.False(viewModel.Packs.Single().IsEnabled);
        Assert.False(viewModel.IsBusy);
        Assert.False(viewModel.Packs.Single().IsBusy);
        Assert.True(viewModel.Packs.Single().ToggleCommand.CanExecute(null));
    }

    [Fact]
    public async Task ToggleCommand_WhenServiceThrows_ShowsError()
    {
        using var temp = new TempDirectory();
        var service = new FakeResourcePackService
        {
            ListResult = ResourcePackListResult.Success([Pack("FoxesPack.zip")]),
            SetEnabledHandler = (_, _, _, _) => throw new IOException("options.txt 被占用")
        };
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), service);
        await viewModel.OnNavigatedToAsync();

        await viewModel.Packs.Single().ToggleCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasMessage);
        Assert.True(viewModel.MessageIsError);
        Assert.Contains("修改资源包启用状态失败", viewModel.Message, StringComparison.Ordinal);
        Assert.Contains("options.txt 被占用", viewModel.Message, StringComparison.Ordinal);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public async Task ToggleCommand_WhileBusy_DisablesOtherCommandsAndSelection()
    {
        using var temp = new TempDirectory();
        var service = new FakeResourcePackService
        {
            ListResult = ResourcePackListResult.Success([Pack("FoxesPack.zip")])
        };
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), service);
        await viewModel.OnNavigatedToAsync();
        var item = viewModel.Packs.Single();
        var gate = new TaskCompletionSource<ResourcePackOperationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.SetEnabledHandler = (_, _, _, _) => gate.Task;

        var task = item.ToggleCommand.ExecuteAsync(null);
        await AsyncTest.WaitUntilAsync(() => viewModel.IsBusy, "进入资源包操作状态");

        Assert.True(item.IsBusy);
        Assert.False(item.ToggleCommand.CanExecute(null));
        Assert.False(item.RequestDeleteCommand.CanExecute(null));
        Assert.False(viewModel.ImportResourcePackCommand.CanExecute(null));
        Assert.False(viewModel.OpenFolderCommand.CanExecute(null));
        Assert.False(viewModel.IsVersionSelectionEnabled);

        gate.SetResult(ResourcePackOperationResult.Success("FoxesPack.zip", isEnabled: true));
        await task;

        Assert.False(viewModel.IsBusy);
        Assert.False(item.IsBusy);
        Assert.True(viewModel.ImportResourcePackCommand.CanExecute(null));
        Assert.True(viewModel.OpenFolderCommand.CanExecute(null));
        Assert.True(viewModel.IsVersionSelectionEnabled);
    }

    [Fact]
    public async Task DeleteCommands_RequestConfirmCancelAndDeleteWithReload()
    {
        using var temp = new TempDirectory();
        var remaining = new List<ResourcePackInfo> { Pack("A.zip"), Pack("B.zip") };
        var service = new FakeResourcePackService
        {
            ListHandler = (_, _) => Task.FromResult(ResourcePackListResult.Success(remaining.ToList())),
            DeleteHandler = (_, _, name) =>
            {
                remaining.RemoveAll(pack => pack.Name == name);
                return Task.FromResult(ResourcePackOperationResult.Success(name));
            }
        };
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), service);
        await viewModel.OnNavigatedToAsync();
        var first = viewModel.Packs[0];
        var second = viewModel.Packs[1];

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

        var request = Assert.Single(service.DeleteRequests);
        Assert.Equal((Game, VersionId, "A.zip"), request);
        Assert.True(viewModel.HasMessage);
        Assert.False(viewModel.MessageIsError);
        Assert.Equal("已删除资源包 A.zip。", viewModel.Message);
        Assert.Equal("B.zip", Assert.Single(viewModel.Packs).Name);
        Assert.Equal("共 1 个资源包（0 个已启用）", viewModel.PackCountLabel);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public async Task DeleteCommand_WhenServiceFails_ShowsErrorAndKeepsPack()
    {
        using var temp = new TempDirectory();
        var service = new FakeResourcePackService
        {
            ListResult = ResourcePackListResult.Success([Pack("FoxesPack.zip")]),
            DeleteHandler = (_, _, _) => Task.FromResult(
                ResourcePackOperationResult.Failure("删除资源包失败（可能正被游戏占用或没有权限）：文件被占用。"))
        };
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), service);
        await viewModel.OnNavigatedToAsync();
        var item = viewModel.Packs.Single();
        await item.RequestDeleteCommand.ExecuteAsync(null);

        await item.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasMessage);
        Assert.True(viewModel.MessageIsError);
        Assert.Contains("删除资源包失败", viewModel.Message, StringComparison.Ordinal);
        Assert.Contains("文件被占用", viewModel.Message, StringComparison.Ordinal);
        Assert.Single(viewModel.Packs);
        Assert.False(viewModel.IsBusy);
        Assert.False(item.IsBusy);
    }

    [Fact]
    public async Task ImportCommand_TrimsPathClearsInputAndReloads()
    {
        using var temp = new TempDirectory();
        var imported = false;
        var service = new FakeResourcePackService
        {
            ListHandler = (_, _) => Task.FromResult(ResourcePackListResult.Success(
                imported ? [Pack("FoxesPack.zip", size: 2_097_152)] : [])),
            ImportHandler = (_, _, source) =>
            {
                imported = true;
                return Task.FromResult(ResourcePackOperationResult.Success(Path.GetFileName(source), sizeBytes: 2_097_152));
            }
        };
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), service);
        await viewModel.OnNavigatedToAsync();
        var source = Path.Combine(temp.Path, "Packs", "FoxesPack.zip");
        viewModel.ImportPackPath = "  " + source + "  ";

        await viewModel.ImportResourcePackCommand.ExecuteAsync(null);

        var request = Assert.Single(service.ImportRequests);
        Assert.Equal((Game, VersionId, source), request);
        Assert.Equal(string.Empty, viewModel.ImportPackPath);
        Assert.True(viewModel.HasMessage);
        Assert.False(viewModel.MessageIsError);
        Assert.Equal("已导入资源包 FoxesPack.zip（2.0 MB）。可点击「启用」使其随游戏加载。", viewModel.Message);
        Assert.Equal("FoxesPack.zip", Assert.Single(viewModel.Packs).Name);
        Assert.False(viewModel.IsImporting);
        Assert.Equal("导入资源包", viewModel.ImportPackButtonText);
    }

    [Fact]
    public async Task ImportCommand_WhenServiceFails_ShowsErrorAndKeepsInput()
    {
        using var temp = new TempDirectory();
        var service = new FakeResourcePackService
        {
            ImportHandler = (_, _, _) => Task.FromResult(ResourcePackOperationResult.Failure(
                "resourcepacks 中已存在同名资源包：FoxesPack.zip。请先删除或重命名原文件。"))
        };
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), service);
        await viewModel.OnNavigatedToAsync();
        viewModel.ImportPackPath = "D:\\Packs\\FoxesPack.zip";

        await viewModel.ImportResourcePackCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasMessage);
        Assert.True(viewModel.MessageIsError);
        Assert.Contains("已存在同名资源包", viewModel.Message, StringComparison.Ordinal);
        Assert.Equal("D:\\Packs\\FoxesPack.zip", viewModel.ImportPackPath);
        Assert.Single(service.ListRequests);
        Assert.False(viewModel.IsImporting);
        Assert.True(viewModel.ImportResourcePackCommand.CanExecute(null));
    }

    [Fact]
    public async Task ImportCommand_WhenServiceThrows_ShowsError()
    {
        using var temp = new TempDirectory();
        var service = new FakeResourcePackService
        {
            ImportHandler = (_, _, _) => throw new IOException("磁盘已满")
        };
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), service);
        await viewModel.OnNavigatedToAsync();
        viewModel.ImportPackPath = "D:\\Packs\\FoxesPack.zip";

        await viewModel.ImportResourcePackCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasMessage);
        Assert.True(viewModel.MessageIsError);
        Assert.Contains("导入资源包失败", viewModel.Message, StringComparison.Ordinal);
        Assert.Contains("磁盘已满", viewModel.Message, StringComparison.Ordinal);
        Assert.False(viewModel.IsImporting);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenNoLaunchableVersion_DisablesOperations()
    {
        using var temp = new TempDirectory();
        var (viewModel, _, _, _) = CreateContext(temp, new FakeGameLauncher());
        await viewModel.OnNavigatedToAsync();
        Assert.True(viewModel.ShowEmptyState);
        Assert.False(viewModel.HasVersions);
        Assert.Null(viewModel.SelectedVersion);
        Assert.False(viewModel.ImportResourcePackCommand.CanExecute(null));
        Assert.False(viewModel.OpenFolderCommand.CanExecute(null));

        var launcher = new FakeGameLauncher { Versions = [TestData.Version("broken", broken: true)] };
        var (brokenVm, _, _, _) = CreateContext(temp, launcher);
        await brokenVm.OnNavigatedToAsync();
        Assert.Equal("broken", brokenVm.SelectedVersion?.Id);
        Assert.True(brokenVm.ShowBrokenVersion);
        Assert.Equal("版本已损坏", brokenVm.PackCountLabel);
        Assert.False(brokenVm.ShowEmptyPacks);
        Assert.False(brokenVm.ImportResourcePackCommand.CanExecute(null));
        Assert.False(brokenVm.OpenFolderCommand.CanExecute(null));
    }

    [Fact]
    public async Task OpenFolderCommand_CreatesDirectoryAndOpensShell()
    {
        using var temp = new TempDirectory();
        var game = Path.Combine(temp.Path, "game");
        var shell = new FakeExternalShell();
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), shell: shell, gameDirectory: game);
        await viewModel.OnNavigatedToAsync();
        var expected = Path.Combine(game, "versions", VersionId, "resourcepacks");

        viewModel.OpenFolderCommand.Execute(null);

        Assert.Equal([expected], shell.OpenedDirectories);
        Assert.True(Directory.Exists(expected));

        shell.Exception = new IOException("无法打开资源管理器");
        viewModel.OpenFolderCommand.Execute(null);
        Assert.True(viewModel.HasMessage);
        Assert.True(viewModel.MessageIsError);
        Assert.Contains("打开资源包目录失败", viewModel.Message, StringComparison.Ordinal);
        Assert.Contains("无法打开资源管理器", viewModel.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefreshCommand_ReloadsPacksAndClearsMessage()
    {
        using var temp = new TempDirectory();
        var packs = new List<ResourcePackInfo> { Pack("A.zip") };
        var service = new FakeResourcePackService
        {
            ListHandler = (_, _) => Task.FromResult(ResourcePackListResult.Success(packs.ToList())),
            SetEnabledHandler = (_, _, _, _) => Task.FromResult(ResourcePackOperationResult.Failure("写入 options.txt 失败：拒绝访问。"))
        };
        var (viewModel, _, _, _) = CreateContext(temp, LauncherWithFabric(), service);
        await viewModel.OnNavigatedToAsync();
        await viewModel.Packs.Single().ToggleCommand.ExecuteAsync(null);
        Assert.True(viewModel.HasMessage);
        packs.Add(Pack("B.zip"));

        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(2, service.ListRequests.Count);
        Assert.Equal(2, viewModel.Packs.Count);
        Assert.False(viewModel.HasMessage);
        Assert.Equal("共 2 个资源包（0 个已启用）", viewModel.PackCountLabel);
    }
}
