using System.Diagnostics;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;

namespace FoxesLauncher.Desktop.Tests;

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "foxes-launcher-desktop-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

internal sealed class FakeSettingsService : ISettingsService
{
    public FakeSettingsService(LauncherSettings settings)
    {
        Settings = settings;
    }

    public LauncherSettings Settings { get; set; }

    public LauncherSettings? LastSaved { get; private set; }

    public int SaveCount { get; private set; }

    public LauncherSettings? Current => Settings;

    public Task<LauncherSettings> LoadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Settings);

    public Task SaveAsync(LauncherSettings settings, CancellationToken cancellationToken = default)
    {
        var errors = LauncherSettingsValidator.Validate(settings);
        if (errors.Count > 0)
            throw new SettingsValidationException(errors);

        Settings = settings;
        LastSaved = settings;
        SaveCount++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeGameLauncher : IGameLauncher
{
    public List<GameVersion> Versions { get; set; } = [];

    public Exception? VersionListException { get; set; }

    public int VersionRequestCount { get; private set; }

    public string? LastVersionDirectory { get; private set; }

    public Func<LaunchRequest, IProgress<LaunchLogEntry>?, Task<LaunchResult>>? LaunchHandler { get; set; }

    public int LaunchCount { get; private set; }

    public LaunchRequest? LastRequest { get; private set; }

    public IProgress<LaunchLogEntry>? LastProgress { get; private set; }

    public Task<IReadOnlyList<GameVersion>> GetInstalledVersionsAsync(
        string gameDirectory,
        CancellationToken cancellationToken = default)
    {
        VersionRequestCount++;
        LastVersionDirectory = gameDirectory;

        if (VersionListException is not null)
            throw VersionListException;

        return Task.FromResult<IReadOnlyList<GameVersion>>(Versions);
    }

    public Task<LaunchResult> LaunchAsync(
        LaunchRequest request,
        IProgress<LaunchLogEntry>? progress = null,
        CancellationToken cancellationToken = default)
    {
        LaunchCount++;
        LastRequest = request;
        LastProgress = progress;

        return LaunchHandler is null
            ? Task.FromResult(LaunchResult.Failure("测试未配置 LaunchHandler。"))
            : LaunchHandler(request, progress);
    }
}

internal sealed class FakeJavaRuntimeProvider : IJavaRuntimeProvider
{
    public List<JavaRuntime> Runtimes { get; } = [];

    public JavaRuntime? ProbeResult { get; set; }

    public List<string> ProbeRequests { get; } = [];

    public Task<IReadOnlyList<JavaRuntime>> DiscoverAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<JavaRuntime>>(Runtimes);

    public Task<JavaRuntime?> ProbeAsync(string executablePath, CancellationToken cancellationToken = default)
    {
        ProbeRequests.Add(executablePath);
        return Task.FromResult(ProbeResult);
    }
}

internal static class TestData
{
    public static GameVersion Version(
        string id,
        string? name = null,
        string minecraftVersion = "1.20.1",
        GameLoaderKind loader = GameLoaderKind.Vanilla,
        int? requiredJavaMajor = 17,
        bool broken = false,
        string? brokenReason = null) => new()
    {
        Id = id,
        Name = name ?? id,
        MinecraftVersion = minecraftVersion,
        Loader = loader,
        RequiredJavaMajor = requiredJavaMajor,
        IsBroken = broken,
        BrokenReason = broken ? brokenReason ?? "缺少版本 JSON" : null
    };

    public static JavaRuntime Java(int major, string? path = null, string architecture = "x64") => new()
    {
        ExecutablePath = path ?? $"/opt/jdk{jdkLabel(major)}/bin/java",
        Version = $"{major}.0.1",
        MajorVersion = major,
        Architecture = architecture,
        Vendor = "Test Runtime"
    };

    private static string jdkLabel(int major) => major <= 8 ? "8" : $"{major}";
}

internal static class AsyncTest
{
    public static async Task WaitUntilAsync(Func<bool> condition, string description, int timeoutMs = 3000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            if (stopwatch.ElapsedMilliseconds > timeoutMs)
                throw new TimeoutException($"等待条件超时：{description}");

            await Task.Delay(20);
        }
    }
}
