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

/// <summary>
/// 测试用同步上下文：把 Post/Send 直接在当前线程执行。xUnit v3 不会为测试安装 UI 同步上下文，
/// 若不安装，ViewModel 里的 Progress&lt;T&gt; 回调会在线程池上异步执行，可能和测试线程并发修改
/// ObservableCollection 或终态属性（表现为偶发 “Collection was modified” 或百分比被迟到回调覆盖）。
/// 安装后 Report 立即执行，测试可以确定性验证进度与日志。
/// </summary>
internal sealed class InlineSynchronizationContext : SynchronizationContext
{
    public override void Post(SendOrPostCallback d, object? state) => d(state);

    public override void Send(SendOrPostCallback d, object? state) => d(state);
}

internal sealed class ScopedSynchronizationContext : IDisposable
{
    private readonly SynchronizationContext? _previous;

    public ScopedSynchronizationContext()
    {
        _previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new InlineSynchronizationContext());
    }

    public void Dispose() => SynchronizationContext.SetSynchronizationContext(_previous);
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

internal sealed class FakeVersionLaunchOptionsService : IVersionLaunchOptionsService
{
    public Dictionary<string, VersionLaunchOptions> Overrides { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Exception? LoadException { get; set; }

    public Exception? SaveException { get; set; }

    public Exception? DeleteException { get; set; }

    public int LoadCount { get; private set; }

    public int SaveCount { get; private set; }

    public int DeleteCount { get; private set; }

    public string? LastSavedVersionId { get; private set; }

    public VersionLaunchOptions? LastSavedOptions { get; private set; }

    public List<string> DeletedVersionIds { get; } = [];

    public Task<IReadOnlyDictionary<string, VersionLaunchOptions>> LoadAsync(CancellationToken cancellationToken = default)
    {
        LoadCount++;
        if (LoadException is not null)
            throw LoadException;

        return Task.FromResult<IReadOnlyDictionary<string, VersionLaunchOptions>>(
            new Dictionary<string, VersionLaunchOptions>(Overrides, StringComparer.OrdinalIgnoreCase));
    }

    public Task SaveAsync(string versionId, VersionLaunchOptions options, CancellationToken cancellationToken = default)
    {
        var errors = VersionLaunchOptionsValidator.Validate(options);
        if (errors.Count > 0)
            throw new SettingsValidationException(errors);
        if (SaveException is not null)
            throw SaveException;

        SaveCount++;
        LastSavedVersionId = versionId;
        LastSavedOptions = options;
        Overrides[versionId] = options;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(string versionId, CancellationToken cancellationToken = default)
    {
        DeleteCount++;
        DeletedVersionIds.Add(versionId);
        if (DeleteException is not null)
            throw DeleteException;

        return Task.FromResult(Overrides.Remove(versionId));
    }
}

internal sealed class FakeModCatalogService : IModCatalogService
{
    public List<ModProjectSummary> SearchResults { get; set; } = [];

    public Exception? SearchException { get; set; }

    public int SearchCount { get; private set; }

    public string? LastSearchQuery { get; private set; }

    public string? LastSearchMinecraftVersion { get; private set; }

    public GameLoaderKind? LastSearchLoader { get; private set; }

    public int? LastSearchLimit { get; private set; }

    public Func<ModInstallRequest, Task<ModInstallResult>>? InstallHandler { get; set; }

    public int InstallCount { get; private set; }

    public ModInstallRequest? LastInstallRequest { get; private set; }

    public Task<IReadOnlyList<ModProjectSummary>> SearchModsAsync(
        string query,
        string minecraftVersion,
        GameLoaderKind loader,
        int limit = 8,
        CancellationToken cancellationToken = default)
    {
        SearchCount++;
        LastSearchQuery = query;
        LastSearchMinecraftVersion = minecraftVersion;
        LastSearchLoader = loader;
        LastSearchLimit = limit;
        if (SearchException is not null)
            throw SearchException;

        return Task.FromResult<IReadOnlyList<ModProjectSummary>>(SearchResults.Take(limit).ToList());
    }

    public Task<ModInstallResult> InstallLatestAsync(ModInstallRequest request, CancellationToken cancellationToken = default)
    {
        InstallCount++;
        LastInstallRequest = request;
        return InstallHandler is null
            ? Task.FromResult(ModInstallResult.Failure("测试未配置 InstallHandler。"))
            : InstallHandler(request);
    }

    public Func<ModUpdateCheckRequest, Task<ModUpdateCheckResult>>? CheckUpdatesHandler { get; set; }

    public int CheckUpdatesCount { get; private set; }

    public ModUpdateCheckRequest? LastCheckRequest { get; private set; }

    public Func<ModUpdateRequest, Task<ModUpdateResult>>? UpdateHandler { get; set; }

    public int UpdateCount { get; private set; }

    public ModUpdateRequest? LastUpdateRequest { get; private set; }

    public Task<ModUpdateCheckResult> CheckUpdatesAsync(ModUpdateCheckRequest request, CancellationToken cancellationToken = default)
    {
        CheckUpdatesCount++;
        LastCheckRequest = request;
        return CheckUpdatesHandler is null
            ? Task.FromResult(ModUpdateCheckResult.Failure("测试未配置 CheckUpdatesHandler。"))
            : CheckUpdatesHandler(request);
    }

    public Func<ModDuplicateCheckRequest, Task<ModDuplicateCheckResult>>? CheckDuplicatesHandler { get; set; }

    public int CheckDuplicatesCount { get; private set; }

    public ModDuplicateCheckRequest? LastDuplicateCheckRequest { get; private set; }

    public Task<ModDuplicateCheckResult> CheckDuplicatesAsync(ModDuplicateCheckRequest request, CancellationToken cancellationToken = default)
    {
        CheckDuplicatesCount++;
        LastDuplicateCheckRequest = request;
        return CheckDuplicatesHandler is null
            ? Task.FromResult(ModDuplicateCheckResult.Failure("测试未配置 CheckDuplicatesHandler。"))
            : CheckDuplicatesHandler(request);
    }

    public Func<ModDependencyCheckRequest, Task<ModDependencyCheckResult>>? CheckDependenciesHandler { get; set; }

    public int CheckDependenciesCount { get; private set; }

    public ModDependencyCheckRequest? LastDependencyCheckRequest { get; private set; }

    public Task<ModDependencyCheckResult> CheckDependenciesAsync(ModDependencyCheckRequest request, CancellationToken cancellationToken = default)
    {
        CheckDependenciesCount++;
        LastDependencyCheckRequest = request;
        return CheckDependenciesHandler is null
            ? Task.FromResult(ModDependencyCheckResult.Failure("测试未配置 CheckDependenciesHandler。"))
            : CheckDependenciesHandler(request);
    }

    public Func<ModMissingDependencyInstallRequest, Task<ModInstallResult>>? InstallMissingDependencyHandler { get; set; }

    public int InstallMissingDependencyCount { get; private set; }

    public ModMissingDependencyInstallRequest? LastMissingDependencyInstallRequest { get; private set; }

    public Task<ModInstallResult> InstallMissingDependencyAsync(ModMissingDependencyInstallRequest request, CancellationToken cancellationToken = default)
    {
        InstallMissingDependencyCount++;
        LastMissingDependencyInstallRequest = request;
        return InstallMissingDependencyHandler is null
            ? Task.FromResult(ModInstallResult.Failure("测试未配置 InstallMissingDependencyHandler。"))
            : InstallMissingDependencyHandler(request);
    }

    public Task<ModUpdateResult> UpdateInstalledAsync(ModUpdateRequest request, CancellationToken cancellationToken = default)
    {
        UpdateCount++;
        LastUpdateRequest = request;
        return UpdateHandler is null
            ? Task.FromResult(ModUpdateResult.Failure("测试未配置 UpdateHandler。"))
            : UpdateHandler(request);
    }

    public Func<string, string, GameLoaderKind, int, Task<IReadOnlyList<ModVersionSummary>>>? GetVersionsHandler { get; set; }

    public List<(string ProjectId, string MinecraftVersion, GameLoaderKind Loader, int Limit)> VersionListRequests { get; } = [];

    public Func<ModVersionInstallRequest, Task<ModInstallResult>>? SpecificInstallHandler { get; set; }

    public List<ModVersionInstallRequest> SpecificInstallRequests { get; } = [];

    public int VersionListCount { get; private set; }

    public int SpecificInstallCount { get; private set; }

    public Task<IReadOnlyList<ModVersionSummary>> GetVersionsAsync(
        string projectId,
        string minecraftVersion,
        GameLoaderKind loader,
        int limit = 10,
        CancellationToken cancellationToken = default)
    {
        VersionListCount++;
        VersionListRequests.Add((projectId, minecraftVersion, loader, limit));
        return GetVersionsHandler is null
            ? Task.FromResult<IReadOnlyList<ModVersionSummary>>([])
            : GetVersionsHandler(projectId, minecraftVersion, loader, limit);
    }

    public Task<ModInstallResult> InstallSpecificVersionAsync(
        ModVersionInstallRequest request,
        CancellationToken cancellationToken = default)
    {
        SpecificInstallCount++;
        SpecificInstallRequests.Add(request);
        return SpecificInstallHandler is null
            ? Task.FromResult(ModInstallResult.Failure("测试未配置 SpecificInstallHandler。"))
            : SpecificInstallHandler(request);
    }
}

internal sealed class FakeModpackImportService : IModpackImportService
{
    public List<ModpackImportRequest> Requests { get; } = [];

    public Func<ModpackImportRequest, IProgress<InstallProgress>?, Task<ModpackImportResult>>? Handler { get; set; }

    public Task<ModpackImportResult> ImportAsync(
        ModpackImportRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        return Handler is null
            ? Task.FromResult(ModpackImportResult.Failure("测试未配置 ImportHandler。"))
            : Handler(request, progress);
    }
}

internal sealed class FakeInstanceBackupService : IInstanceBackupService
{
    public Func<InstanceBackupRequest, Task<InstanceBackupResult>>? BackupHandler { get; set; }

    public List<InstanceBackupRequest> BackupRequests { get; } = [];

    public Func<InstanceRestoreRequest, Task<InstanceRestoreResult>>? RestoreHandler { get; set; }

    public List<InstanceRestoreRequest> RestoreRequests { get; } = [];

    public Func<string, Task<IReadOnlyList<InstanceBackupInfo>>>? ListBackupsHandler { get; set; }

    public List<string> ListBackupsRequests { get; } = [];

    public IReadOnlyList<InstanceBackupInfo> Backups { get; set; } = [];

    public Task<InstanceBackupResult> BackupAsync(InstanceBackupRequest request, CancellationToken cancellationToken = default)
    {
        BackupRequests.Add(request);
        return BackupHandler is null
            ? Task.FromResult(InstanceBackupResult.Failure("测试未配置 BackupHandler。"))
            : BackupHandler(request);
    }

    public Task<InstanceRestoreResult> RestoreAsync(InstanceRestoreRequest request, CancellationToken cancellationToken = default)
    {
        RestoreRequests.Add(request);
        return RestoreHandler is null
            ? Task.FromResult(InstanceRestoreResult.Failure("测试未配置 RestoreHandler。"))
            : RestoreHandler(request);
    }

    public Task<IReadOnlyList<InstanceBackupInfo>> ListBackupsAsync(string gameDirectory, CancellationToken cancellationToken = default)
    {
        ListBackupsRequests.Add(gameDirectory);
        return ListBackupsHandler is null ? Task.FromResult(Backups) : ListBackupsHandler(gameDirectory);
    }
}

internal sealed class FakeModpackExportService : IModpackExportService
{
    public Func<ModpackExportRequest, Task<ModpackExportResult>>? ExportHandler { get; set; }

    public List<ModpackExportRequest> ExportRequests { get; } = [];

    public Task<ModpackExportResult> ExportAsync(ModpackExportRequest request, CancellationToken cancellationToken = default)
    {
        ExportRequests.Add(request);
        return ExportHandler is null
            ? Task.FromResult(ModpackExportResult.Failure("测试未配置 ExportHandler。"))
            : ExportHandler(request);
    }
}

internal sealed class FakeExternalAccountService : IExternalAccountService
{
    public ExternalAccountSessionInfo? CurrentSession { get; set; }

    public Func<string, string, string, ExternalAccountLoginResult>? LoginHandler { get; set; }

    public int LoginCount { get; private set; }

    public string? LastAuthServer { get; private set; }

    public string? LastEmail { get; private set; }

    public string? LastPassword { get; private set; }

    public int LogoutCount { get; private set; }

    public Task<ExternalAccountLoginResult> LoginAsync(
        string authServer,
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        LoginCount++;
        LastAuthServer = authServer;
        LastEmail = email;
        LastPassword = password;
        CurrentSession = null;
        if (LoginHandler is null)
            return Task.FromResult(ExternalAccountLoginResult.Failure("测试未配置 LoginHandler。"));

        return Task.FromResult(LoginHandler(authServer, email, password));
    }

    public void Logout()
    {
        LogoutCount++;
        CurrentSession = null;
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

    public Func<LaunchPreflightRequest, Task<LaunchPreflightResult>>? PreflightHandler { get; set; }

    public int PreflightRequestCount { get; private set; }

    public LaunchPreflightRequest? LastPreflightRequest { get; private set; }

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

    public Task<LaunchPreflightResult> CheckPreflightAsync(
        LaunchPreflightRequest request,
        CancellationToken cancellationToken = default)
    {
        PreflightRequestCount++;
        LastPreflightRequest = request;
        return PreflightHandler is null
            ? Task.FromResult(LaunchPreflightResult.Clean)
            : PreflightHandler(request);
    }
}

internal sealed class FakeGameInstallService : IGameInstallService
{
    public List<RemoteVersion> AvailableVersions { get; set; } = [];

    public Exception? AvailableVersionsException { get; set; }

    public int AvailableVersionsRequestCount { get; private set; }

    public DownloadSource? LastAvailableSource { get; private set; }

    public Func<InstallVersionRequest, IProgress<InstallProgress>?, Task<InstallResult>>? InstallHandler { get; set; }

    public Func<CompleteResourcesRequest, IProgress<InstallProgress>?, Task<InstallResult>>? CompleteHandler { get; set; }

    public int InstallCount { get; private set; }

    public InstallVersionRequest? LastInstallRequest { get; private set; }

    public int CompleteCount { get; private set; }

    public CompleteResourcesRequest? LastCompleteRequest { get; private set; }

    public Task<IReadOnlyList<RemoteVersion>> GetAvailableVersionsAsync(DownloadSource source, CancellationToken cancellationToken = default)
    {
        AvailableVersionsRequestCount++;
        LastAvailableSource = source;

        if (AvailableVersionsException is not null)
            throw AvailableVersionsException;

        return Task.FromResult<IReadOnlyList<RemoteVersion>>(AvailableVersions);
    }

    public Task<InstallResult> InstallVersionAsync(
        InstallVersionRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        InstallCount++;
        LastInstallRequest = request;
        return InstallHandler is null
            ? Task.FromResult(InstallResult.Success(request.VersionId, 0, 0, 0))
            : InstallHandler(request, progress);
    }

    public Task<InstallResult> CompleteResourcesAsync(
        CompleteResourcesRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        CompleteCount++;
        LastCompleteRequest = request;
        return CompleteHandler is null
            ? Task.FromResult(InstallResult.Success(request.VersionId, 0, 0, 0))
            : CompleteHandler(request, progress);
    }
}

internal sealed class FakeJavaRuntimeProvider : IJavaRuntimeProvider
{
    public List<JavaRuntime> Runtimes { get; } = [];

    public JavaRuntime? ProbeResult { get; set; }

    public Func<CancellationToken, Task<IReadOnlyList<JavaRuntime>>>? DiscoverHandler { get; set; }

    public List<string> ProbeRequests { get; } = [];

    public Task<IReadOnlyList<JavaRuntime>> DiscoverAsync(CancellationToken cancellationToken = default) =>
        DiscoverHandler is null ? Task.FromResult<IReadOnlyList<JavaRuntime>>(Runtimes) : DiscoverHandler(cancellationToken);

    public Task<JavaRuntime?> ProbeAsync(string executablePath, CancellationToken cancellationToken = default)
    {
        ProbeRequests.Add(executablePath);
        return Task.FromResult(ProbeResult);
    }
}


internal sealed class FakeLoaderInstallService : ILoaderInstallService
{
    public List<LoaderVersionOption> LoaderVersions { get; set; } = [];

    public List<LoaderVersionOption> ForgeLoaderVersions { get; set; } = [];

    public List<LoaderVersionOption> QuiltLoaderVersions { get; set; } = [];

    public List<LoaderVersionOption> NeoForgeLoaderVersions { get; set; } = [];

    public Func<string, GameLoaderKind, IReadOnlyList<LoaderVersionOption>>? LoaderVersionsHandler { get; set; }

    public Exception? LoaderVersionsException { get; set; }

    public Exception? ForgeLoaderVersionsException { get; set; }

    public Exception? QuiltLoaderVersionsException { get; set; }

    public Exception? NeoForgeLoaderVersionsException { get; set; }

    public List<(string MinecraftVersion, GameLoaderKind Loader)> LoaderVersionRequests { get; } = [];

    public int LoaderVersionsRequestCount { get; private set; }

    public string? LastLoaderMinecraftVersion { get; private set; }

    public GameLoaderKind? LastLoaderKind { get; private set; }

    public Func<LoaderInstallRequest, IProgress<InstallProgress>?, Task<InstallResult>>? InstallHandler { get; set; }

    public int InstallCount { get; private set; }

    public LoaderInstallRequest? LastInstallRequest { get; private set; }

    public Task<IReadOnlyList<LoaderVersionOption>> GetLoaderVersionsAsync(
        string minecraftVersion,
        GameLoaderKind loader,
        CancellationToken cancellationToken = default)
    {
        LoaderVersionsRequestCount++;
        LastLoaderMinecraftVersion = minecraftVersion;
        LastLoaderKind = loader;
        LoaderVersionRequests.Add((minecraftVersion, loader));

        if (loader == GameLoaderKind.Forge)
        {
            if (ForgeLoaderVersionsException is not null)
                throw ForgeLoaderVersionsException;
        }
        else if (loader == GameLoaderKind.Quilt)
        {
            if (QuiltLoaderVersionsException is not null)
                throw QuiltLoaderVersionsException;
        }
        else if (loader == GameLoaderKind.NeoForge)
        {
            if (NeoForgeLoaderVersionsException is not null)
                throw NeoForgeLoaderVersionsException;
        }
        else if (LoaderVersionsException is not null)
        {
            throw LoaderVersionsException;
        }

        if (LoaderVersionsHandler is not null)
            return Task.FromResult(LoaderVersionsHandler(minecraftVersion, loader));

        return Task.FromResult<IReadOnlyList<LoaderVersionOption>>(
            loader switch
            {
                GameLoaderKind.Forge => ForgeLoaderVersions.Select(option => option with { Loader = GameLoaderKind.Forge, MinecraftVersion = minecraftVersion }).ToList(),
                GameLoaderKind.Quilt => QuiltLoaderVersions.Select(option => option with { Loader = GameLoaderKind.Quilt, MinecraftVersion = minecraftVersion }).ToList(),
                GameLoaderKind.NeoForge => NeoForgeLoaderVersions.Select(option => option with { Loader = GameLoaderKind.NeoForge, MinecraftVersion = minecraftVersion }).ToList(),
                _ => LoaderVersions
            });
    }

    public Task<InstallResult> InstallLoaderAsync(
        LoaderInstallRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        InstallCount++;
        LastInstallRequest = request;
        return InstallHandler is null
            ? Task.FromResult(InstallResult.Success(request.ResolveVersionId(), 0, 0, 0))
            : InstallHandler(request, progress);
    }
}


internal sealed class FakeJavaInstallService : IJavaInstallService
{
    public List<int> RequestedMajors { get; } = [];

    public List<JavaDownloadSource> RequestedSources { get; } = [];

    public Func<int, JavaDownloadSource, IProgress<JavaInstallProgress>?, CancellationToken, Task<JavaInstallResult>>? Handler { get; set; }

    public Task<JavaInstallResult> InstallAsync(
        int requiredMajorVersion,
        JavaDownloadSource source,
        IProgress<JavaInstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        RequestedMajors.Add(requiredMajorVersion);
        RequestedSources.Add(source);
        return Handler is null
            ? Task.FromResult(JavaInstallResult.Success(
                Path.Combine(Path.GetTempPath(), "foxes-downloaded-java", "bin", OperatingSystem.IsWindows() ? "java.exe" : "java"),
                requiredMajorVersion,
                "Eclipse Adoptium " + requiredMajorVersion,
                1024,
                3))
            : Handler(requiredMajorVersion, source, progress, cancellationToken);
    }
}

internal sealed class FakeGameInstanceService : IGameInstanceService
{
    public int ModCount { get; set; }

    public Func<string, string, int>? ModCountHandler { get; set; }

    public int ModCountRequestCount { get; private set; }

    public string? LastModCountGameDirectory { get; private set; }

    public string? LastModCountVersionId { get; private set; }

    public List<ModFileInfo> Mods { get; set; } = [];

    public Func<string, string, IReadOnlyList<ModFileInfo>>? ListModsHandler { get; set; }

    public int ListModsCount { get; private set; }

    public List<(string GameDirectory, string VersionId, string FileName, bool Enabled)> SetModRequests { get; } = [];

    public Func<string, string, string, bool, ModFileOperationResult>? SetModHandler { get; set; }

    public List<(string GameDirectory, string VersionId, string FileName)> DeleteModRequests { get; } = [];

    public Func<string, string, string, ModFileOperationResult>? DeleteModHandler { get; set; }

    public Func<string, string, Task<InstanceDeleteResult>>? DeleteHandler { get; set; }

    public int DeleteCount { get; private set; }

    public string? LastDeleteGameDirectory { get; private set; }

    public string? LastDeleteVersionId { get; private set; }

    public Task<int> CountModsAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default)
    {
        ModCountRequestCount++;
        LastModCountGameDirectory = gameDirectory;
        LastModCountVersionId = versionId;
        return Task.FromResult(ModCountHandler is null ? ModCount : ModCountHandler(gameDirectory, versionId));
    }

    public Task<IReadOnlyList<ModFileInfo>> ListModsAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default)
    {
        ListModsCount++;
        return Task.FromResult(
            ListModsHandler is null
                ? (IReadOnlyList<ModFileInfo>)Mods
                : ListModsHandler(gameDirectory, versionId));
    }

    public Task<ModFileOperationResult> SetModEnabledAsync(
        string gameDirectory,
        string versionId,
        string fileName,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        SetModRequests.Add((gameDirectory, versionId, fileName, enabled));
        if (SetModHandler is not null)
            return Task.FromResult(SetModHandler(gameDirectory, versionId, fileName, enabled));

        var target = enabled
            ? fileName.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase) ? fileName[..^".disabled".Length] : fileName
            : fileName.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase) ? fileName : fileName + ".disabled";
        return Task.FromResult(ModFileOperationResult.Success(target));
    }

    public Task<ModFileOperationResult> DeleteModAsync(
        string gameDirectory,
        string versionId,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        DeleteModRequests.Add((gameDirectory, versionId, fileName));
        return Task.FromResult(
            DeleteModHandler is null
                ? ModFileOperationResult.Success(fileName)
                : DeleteModHandler(gameDirectory, versionId, fileName));
    }

    public Task<InstanceDeleteResult> DeleteVersionAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default)
    {
        DeleteCount++;
        LastDeleteGameDirectory = gameDirectory;
        LastDeleteVersionId = versionId;
        return DeleteHandler is null
            ? Task.FromResult(InstanceDeleteResult.Success(Path.Combine(gameDirectory, "versions", versionId)))
            : DeleteHandler(gameDirectory, versionId);
    }

    public Func<string, string, Task<InstanceTrashResult>>? TrashHandler { get; set; }

    public int TrashCount { get; private set; }

    public string? LastTrashGameDirectory { get; private set; }

    public string? LastTrashVersionId { get; private set; }

    public Func<string, Task<IReadOnlyList<TrashEntryInfo>>>? ListTrashHandler { get; set; }

    public List<string> ListTrashRequests { get; } = [];

    public IReadOnlyList<TrashEntryInfo> TrashEntries { get; set; } = [];

    public Func<string, string, Task<InstanceRestoreResult>>? RestoreTrashHandler { get; set; }

    public List<(string GameDirectory, string EntryName)> RestoreTrashRequests { get; } = [];

    public Func<string, string, Task<InstanceDeleteResult>>? DeleteTrashHandler { get; set; }

    public List<(string GameDirectory, string EntryName)> DeleteTrashRequests { get; } = [];

    public Task<InstanceTrashResult> TrashVersionAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default)
    {
        TrashCount++;
        LastTrashGameDirectory = gameDirectory;
        LastTrashVersionId = versionId;
        if (TrashHandler is not null)
            return TrashHandler(gameDirectory, versionId);

        var entryName = $"{versionId}-20270102-120000";
        return Task.FromResult(InstanceTrashResult.Success(
            entryName,
            versionId,
            Path.Combine(gameDirectory, "trash", entryName),
            4,
            4096));
    }

    public Task<IReadOnlyList<TrashEntryInfo>> ListTrashAsync(string gameDirectory, CancellationToken cancellationToken = default)
    {
        ListTrashRequests.Add(gameDirectory);
        return ListTrashHandler is null ? Task.FromResult(TrashEntries) : ListTrashHandler(gameDirectory);
    }

    public Task<InstanceRestoreResult> RestoreTrashAsync(string gameDirectory, string entryName, CancellationToken cancellationToken = default)
    {
        RestoreTrashRequests.Add((gameDirectory, entryName));
        return RestoreTrashHandler is null
            ? Task.FromResult(InstanceRestoreResult.Success("1.20.1", 4, 4096))
            : RestoreTrashHandler(gameDirectory, entryName);
    }

    public Task<InstanceDeleteResult> DeleteTrashEntryAsync(string gameDirectory, string entryName, CancellationToken cancellationToken = default)
    {
        DeleteTrashRequests.Add((gameDirectory, entryName));
        return DeleteTrashHandler is null
            ? Task.FromResult(InstanceDeleteResult.Success(Path.Combine(gameDirectory, "trash", entryName)))
            : DeleteTrashHandler(gameDirectory, entryName);
    }

    public Func<string, string, string, Task<InstanceRenameResult>>? RenameHandler { get; set; }

    public List<(string GameDirectory, string VersionId, string NewVersionId)> RenameRequests { get; } = [];

    public Task<InstanceRenameResult> RenameVersionAsync(string gameDirectory, string versionId, string newVersionId, CancellationToken cancellationToken = default)
    {
        RenameRequests.Add((gameDirectory, versionId, newVersionId));
        return RenameHandler is null
            ? Task.FromResult(InstanceRenameResult.Failure("测试未配置 RenameHandler。"))
            : RenameHandler(gameDirectory, versionId, newVersionId);
    }
}

internal sealed class FakeResourcePackService : IResourcePackService
{
    public Func<string, string, Task<ResourcePackListResult>>? ListHandler { get; set; }

    public ResourcePackListResult ListResult { get; set; } = ResourcePackListResult.Success([]);

    public List<(string GameDirectory, string VersionId)> ListRequests { get; } = [];

    public Func<string, string, string, bool, Task<ResourcePackOperationResult>>? SetEnabledHandler { get; set; }

    public List<(string GameDirectory, string VersionId, string PackName, bool Enabled)> SetEnabledRequests { get; } = [];

    public Func<string, string, string, Task<ResourcePackOperationResult>>? ImportHandler { get; set; }

    public List<(string GameDirectory, string VersionId, string SourcePath)> ImportRequests { get; } = [];

    public Func<string, string, string, Task<ResourcePackOperationResult>>? DeleteHandler { get; set; }

    public List<(string GameDirectory, string VersionId, string PackName)> DeleteRequests { get; } = [];

    public Task<ResourcePackListResult> ListAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default)
    {
        ListRequests.Add((gameDirectory, versionId));
        return ListHandler is null ? Task.FromResult(ListResult) : ListHandler(gameDirectory, versionId);
    }

    public Task<ResourcePackOperationResult> SetEnabledAsync(
        string gameDirectory,
        string versionId,
        string packName,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        SetEnabledRequests.Add((gameDirectory, versionId, packName, enabled));
        return SetEnabledHandler is null
            ? Task.FromResult(ResourcePackOperationResult.Success(packName, isEnabled: enabled))
            : SetEnabledHandler(gameDirectory, versionId, packName, enabled);
    }

    public Task<ResourcePackOperationResult> ImportAsync(
        string gameDirectory,
        string versionId,
        string sourceZipPath,
        CancellationToken cancellationToken = default)
    {
        ImportRequests.Add((gameDirectory, versionId, sourceZipPath));
        return ImportHandler is null
            ? Task.FromResult(ResourcePackOperationResult.Success(Path.GetFileName(sourceZipPath), sizeBytes: 1024))
            : ImportHandler(gameDirectory, versionId, sourceZipPath);
    }

    public Task<ResourcePackOperationResult> DeleteAsync(
        string gameDirectory,
        string versionId,
        string packName,
        CancellationToken cancellationToken = default)
    {
        DeleteRequests.Add((gameDirectory, versionId, packName));
        return DeleteHandler is null
            ? Task.FromResult(ResourcePackOperationResult.Success(packName))
            : DeleteHandler(gameDirectory, versionId, packName);
    }
}

internal sealed class FakeExternalShell : IExternalShell
{
    public List<string> OpenedDirectories { get; } = [];

    public Exception? Exception { get; set; }

    public void OpenDirectory(string path)
    {
        OpenedDirectories.Add(path);
        if (Exception is not null)
            throw Exception;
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
