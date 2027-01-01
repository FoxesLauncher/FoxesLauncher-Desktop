using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using FoxesLauncher.Core.Services;
using Microsoft.Extensions.Logging;
using ProjBobcat.Class.Model;
using ProjBobcat.DefaultComponent.Authenticator;
using ProjBobcat.DefaultComponent.Launch;
using ProjBobcat.DefaultComponent.Launch.GameCore;
using ProjBobcat.DefaultComponent.Logging;
using ProjBobcat.Event;
using ProjBobcat.Interface;
using CoreLaunchResult = FoxesLauncher.Core.Models.LaunchResult;
using ProjBobcatLaunchResult = ProjBobcat.Class.Model.LaunchResult;

namespace FoxesLauncher.Backend;

/// <summary>
/// 基于 ProjBobcat 2.1.2 的启动后端。
/// 负责版本枚举、Java 选择、离线/外置 Yggdrasil 认证与 authlib-injector 注入、启动配置映射，以及把 ProjBobcat 的事件转换为 Core 层的日志进度。
/// </summary>
public sealed class ProjBobcatGameLauncher : IGameLauncher, IDisposable
{
    private const string LauncherName = "Foxes";

    // ProjBobcat 使用 clientToken 生成启动器档案；同一启动器保持稳定即可。
    internal static readonly Guid ClientToken = new("f0e5a0d1-7c3b-4a5e-9d2f-1b6c8e4a2d70");

    private readonly IJavaRuntimeProvider _javaRuntimeProvider;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ExternalAccountService _externalAccountService;
    private readonly ILogger<ProjBobcatGameLauncher> _logger;
    private readonly ConcurrentDictionary<Guid, LaunchSession> _sessions = new();
    private bool _disposed;

    public ProjBobcatGameLauncher(
        IJavaRuntimeProvider javaRuntimeProvider,
        IHttpClientFactory httpClientFactory,
        ExternalAccountService externalAccountService,
        ILogger<ProjBobcatGameLauncher> logger)
    {
        _javaRuntimeProvider = javaRuntimeProvider;
        _httpClientFactory = httpClientFactory;
        _externalAccountService = externalAccountService;
        _logger = logger;
    }

    public async Task<IReadOnlyList<GameVersion>> GetInstalledVersionsAsync(
        string gameDirectory,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(gameDirectory))
            return [];

        string root;
        try
        {
            root = NormalizeDirectory(gameDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            _logger.LogWarning(exception, "游戏目录路径无效：{GameDirectory}", gameDirectory);
            return [];
        }

        var versionsRoot = Path.Combine(root, "versions");
        if (!Directory.Exists(versionsRoot))
        {
            _logger.LogInformation("游戏目录中尚无 versions 子目录：{VersionsRoot}", versionsRoot);
            return [];
        }

        try
        {
            return await Task.Run(
                () =>
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var locator = CreateVersionLocator(root);
                    var versions = locator.GetAllGames()
                        .Select(info => ProjBobcatGameVersionMapper.Map(info))
                        .OrderBy(version => version.IsBroken)
                        .ThenByDescending(version => version.MinecraftVersion, VersionStringComparer.Instance)
                        .ThenBy(version => version.Name, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    _logger.LogInformation("在 {GameDirectory} 中发现 {VersionCount} 个版本", root, versions.Count);
                    return (IReadOnlyList<GameVersion>)versions;
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "扫描游戏版本失败：{GameDirectory}", root);
            return [];
        }
    }

    public async Task<LaunchPreflightResult> CheckPreflightAsync(
        LaunchPreflightRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (!InstallRequestValidator.IsSafeVersionId(request.VersionId))
            return LaunchPreflightResult.Failure("版本 ID 包含无效字符。");

        if (string.IsNullOrWhiteSpace(request.GameDirectory) || !Path.IsPathFullyQualified(request.GameDirectory))
            return LaunchPreflightResult.Failure("游戏目录必须是绝对路径。");

        string root;
        try
        {
            root = NormalizeDirectory(request.GameDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return LaunchPreflightResult.Failure("游戏目录路径无效：" + exception.Message);
        }

        var versionDirectory = Path.Combine(root, "versions", request.VersionId);
        if (!Directory.Exists(versionDirectory))
        {
            return LaunchPreflightResult.Failure(
                $"未找到版本“{request.VersionId}”。请确认游戏目录正确，并在「游戏版本」页刷新。");
        }

        try
        {
            return await Task.Run(
                () =>
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var locator = CreateVersionLocator(root);
                    var version = locator.GetGame(request.VersionId);

                    if (version is BrokenVersionInfo broken)
                    {
                        return LaunchPreflightResult.Failure(
                            $"版本“{request.VersionId}”无法启动：{ProjBobcatGameVersionMapper.FormatBrokenReason(broken.BrokenReason)}。");
                    }

                    if (version is not VersionInfo versionInfo)
                        return LaunchPreflightResult.Failure("ProjBobcat 返回了未知的版本信息类型。");

                    var useVersionIsolation = VersionIsolationPolicy.ShouldIsolate(
                        request.VersionIsolationMode,
                        versionDirectory);

                    // 预检只关心文件是否存在与隔离提示，不需要真实 Java 路径；平台与架构决定运行库/本地库的筛选规则。
                    var report = LaunchPreflight.Inspect(
                        root,
                        versionInfo,
                        locator,
                        CreatePlatformJavaRuntimeInfo(),
                        useVersionIsolation);

                    return new LaunchPreflightResult
                    {
                        Errors = report.Errors,
                        Warnings = report.Warnings,
                        CanRepair = report.CanRepair
                    };
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "启动前检查失败：{VersionId}", request.VersionId);
            return LaunchPreflightResult.Failure(
                "启动前检查失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300));
        }
    }

    public async Task<CoreLaunchResult> LaunchAsync(
        LaunchRequest request,
        IProgress<LaunchLogEntry>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        var stopwatch = Stopwatch.StartNew();

        var validationErrors = LaunchRequestValidator.Validate(request);
        if (validationErrors.Count > 0)
            return Fail(string.Join(" ", validationErrors), stopwatch, progress);

        ExternalAccountLaunchContext? externalAccount = null;
        IReadOnlyList<string> injectedJvmArguments = [];
        if (request.AccountMode == AccountMode.ExternalYggdrasil)
        {
            // 在解析版本/预检之前先确认内存会话与 Agent 就绪，避免缺账号时仍进行下载与扫描。
            if (!_externalAccountService.TryGetLaunchContext(request.ExternalAuthServer, request.ExternalEmail, out var context))
            {
                return Fail(
                    "外置账号尚未登录或账号信息已变更；请前往「设置」→「账号」重新登录后再启动。",
                    stopwatch,
                    progress);
            }

            if (!File.Exists(context.AuthlibInjectorPath))
            {
                return Fail(
                    "authlib-injector 文件不存在；请前往「设置」→「账号」重新登录以重新准备。",
                    stopwatch,
                    progress);
            }

            try
            {
                injectedJvmArguments = ExternalAuthLaunchArguments.Build(
                    context.AuthlibInjectorPath,
                    context.Info.AuthServer);
            }
            catch (ArgumentException exception)
            {
                return Fail("无法构造外置登录启动参数：" + exception.Message, stopwatch, progress, exception);
            }

            externalAccount = context;
            Report(
                progress,
                LaunchLogKind.Launcher,
                $"外置登录：{context.Info.PlayerName}（{context.Info.AuthServer}），authlib-injector {context.AuthlibInjectorVersion}。");
        }

        string root;
        try
        {
            root = NormalizeDirectory(request.GameDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Fail("游戏目录路径无效：" + exception.Message, stopwatch, progress, exception);
        }

        var versionId = request.VersionId;
        var versionDirectory = Path.Combine(root, "versions", versionId);
        if (!Directory.Exists(versionDirectory))
        {
            return Fail(
                $"未找到版本“{versionId}”。请确认游戏目录正确，并在「游戏版本」页刷新。",
                stopwatch,
                progress);
        }

        try
        {
            // 构造 locator 会读写 launcher_profiles.json，GetGame 会解析版本 JSON 并写档案；
            // 这些同步 I/O 放到线程池，避免阻塞 Avalonia UI 线程。
            var prepared = await Task.Run(
                () =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var preparedLocator = CreateVersionLocator(root);
                    var preparedVersion = preparedLocator.GetGame(versionId);
                    return new PreparedVersion(preparedLocator, preparedVersion);
                },
                cancellationToken).ConfigureAwait(false);

            var locator = prepared.Locator;
            var version = prepared.Version;

            if (version is BrokenVersionInfo broken)
            {
                return Fail(
                    $"版本“{versionId}”无法启动：{ProjBobcatGameVersionMapper.FormatBrokenReason(broken.BrokenReason)}。",
                    stopwatch,
                    progress);
            }

            if (version is not VersionInfo versionInfo)
                return Fail("ProjBobcat 返回了未知的版本信息类型。", stopwatch, progress);

            var requiredJavaMajor = versionInfo.JavaVersion?.MajorVersion;
            var javaResult = await ResolveJavaAsync(request, requiredJavaMajor, cancellationToken).ConfigureAwait(false);
            if (javaResult.Error is not null || javaResult.Runtime is null)
                return Fail(javaResult.Error ?? "未找到可用的 Java 运行时。", stopwatch, progress);

            var java = javaResult.Runtime;
            cancellationToken.ThrowIfCancellationRequested();

            // Auto：版本目录里带 mods/config/saves 等实例数据时隔离；Always/Never 按用户选择。
            // 与界面使用同一个 Core 策略，避免显示与实际启动目录不一致。
            var useVersionIsolation = VersionIsolationPolicy.ShouldIsolate(
                request.VersionIsolationMode,
                versionDirectory);
            var javaInfo = CreateJavaRuntimeInfo(java);

            // 启动前检查放在 Java 解析之后、创建启动会话之前：缺 Java 仍先报 Java 错误；
            // 缺少客户端 jar / 运行库 / 本地库时给出明确的中文错误，而不是把残缺版本交给 JVM。
            var preflight = await Task.Run(
                () => LaunchPreflight.Inspect(
                    root,
                    versionInfo,
                    locator,
                    javaInfo,
                    useVersionIsolation),
                cancellationToken).ConfigureAwait(false);

            if (!preflight.CanLaunch)
            {
                var errorSummary = string.Join(" ", preflight.Errors.Take(4));
                if (preflight.Errors.Count > 4)
                    errorSummary += $"（另有 {preflight.Errors.Count - 4} 项）";

                return Fail("启动前检查未通过：" + errorSummary, stopwatch, progress);
            }

            var core = new DefaultGameCore
            {
                RootPath = root,
                ClientToken = ClientToken,
                VersionLocator = locator,
                GameLogResolver = new DefaultGameLogResolver()
            };

            var session = new LaunchSession(this, core, progress);
            _sessions[session.Id] = session;

            foreach (var warning in preflight.Warnings)
                Report(progress, LaunchLogKind.Launcher, "启动前检查：" + warning);

            Report(progress, LaunchLogKind.Launcher, $"正在启动 {versionInfo.Name}（{versionId}）…");
            Report(progress, LaunchLogKind.Launcher, $"使用 Java {java.MajorVersion}：{java.ExecutablePath}");
            Report(
                progress,
                LaunchLogKind.Launcher,
                $"启动选项：内存 {request.MinMemoryMb}–{request.MaxMemoryMb} MB，GC {GameLaunchOptionMapper.DescribeGc(request.GcMode)}，窗口 {(request.LaunchFullscreen ? "全屏" : request.WindowWidth > 0 && request.WindowHeight > 0 ? $"{request.WindowWidth}×{request.WindowHeight}" : "游戏默认")}，额外 JVM 参数 {LauncherRules.ParseAdditionalJvmArguments(request.AdditionalJvmArguments).Count} 项。");

            var gamePath = useVersionIsolation ? versionDirectory : root;

            var gameOptions = GameLaunchOptionMapper.Map(request);

            var accountParser = locator.LauncherAccountParser
                ?? throw new InvalidOperationException("ProjBobcat 账号解析器未初始化。");
            IAuthenticator authenticator = externalAccount is null
                ? new OfflineAuthenticator
                {
                    Username = request.PlayerName,
                    LauncherAccountParser = accountParser
                }
                : new YggdrasilAuthenticator
                {
                    Email = externalAccount.Info.Email,
                    Password = externalAccount.Password,
                    AuthServer = externalAccount.Info.AuthServer,
                    HttpClientFactory = new ExternalAuthHttpClientFactory(
                        _httpClientFactory,
                        TimeSpan.FromSeconds(ExternalAccountService.AuthTimeoutSeconds)),
                    LauncherAccountParser = accountParser
                };

            var launchSettings = new LaunchSettings
            {
                GameName = string.IsNullOrWhiteSpace(versionInfo.Name) ? versionId : versionInfo.Name,
                GamePath = gamePath,
                GameResourcePath = root,
                Version = versionId,
                UseShellExecute = false,
                NativeReplacementPolicy = NativeReplacementPolicy.Disabled,
                VersionLocator = locator,
                Authenticator = authenticator,
                VersionInsulation = useVersionIsolation,
                LauncherName = LauncherName,
                EnableXmlLoggingOutput = false,
                WindowTitle = null,
                FallBackGameArguments = null,
                SelectedProfile = null,
                GameArguments = new GameArguments
                {
                    Java = javaInfo,
                    MinMemory = gameOptions.MinMemoryMb,
                    MaxMemory = gameOptions.MaxMemoryMb,
                    GcType = gameOptions.GcType,
                    Resolution = gameOptions.Resolution,
                    AdditionalJvmArguments = [.. gameOptions.AdditionalJvmArguments, .. injectedJvmArguments],
                    // ProjBobcat 2.1.2 的 ParseAdditionalArguments 在 ServerSettings 与回退 ServerSettings 均为 null 时提前返回，
                    // AdvanceArguments 不会被输出（--fullscreen 无法追加）。这里传一个默认（空地址/端口 0）对象：
                    // IsDefault() 为 true，不会产生任何服务器参数，只是让解析继续走到 AdvanceArguments。
                    ServerSettings = new ServerSettings(),
                    JoinWorldName = null,
                    AdvanceArguments = gameOptions.AdvanceArguments
                },
                GameEnvironmentVariables = [],
                UseV4NetworkingStack = false,
                PreferUtf8Encoding = true,
                AutoApplyFixForOldMultiPlayerGame = false,
                OldGameTrustStorePath = null
            };

            ProjBobcatLaunchResult launchResult;
            try
            {
                launchResult = await Task.Run(() => core.LaunchTaskAsync(launchSettings)).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                ReleaseSession(session.Id);
                return Fail("启动核心抛出异常：" + exception.Message, stopwatch, progress, exception);
            }

            if (launchResult.ErrorType != LaunchErrorType.None || launchResult.GameProcess is null)
            {
                var error = launchResult.Error;
                var errorMessage = LaunchLogSanitizer.FormatError(
                    launchResult.ErrorType,
                    error?.Error,
                    error?.ErrorMessage,
                    error?.Cause,
                    error?.Exception,
                    externalAccount is not null);
                ReleaseSession(session.Id);
                return Fail(errorMessage, stopwatch, progress);
            }

            var elapsed = launchResult.RunTime > TimeSpan.Zero ? launchResult.RunTime : stopwatch.Elapsed;
            _logger.LogInformation(
                "游戏已启动：{VersionId}，PID {ProcessId}，耗时 {ElapsedMs:F0} ms",
                versionId,
                launchResult.GameProcess.Id,
                elapsed.TotalMilliseconds);

            return CoreLaunchResult.Success(launchResult.GameProcess.Id, elapsed);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException)
        {
            return Fail("无法准备启动环境：" + exception.Message, stopwatch, progress, exception);
        }
    }

    private async Task<JavaResolution> ResolveJavaAsync(
        LaunchRequest request,
        int? requiredJavaMajor,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.JavaExecutablePath))
        {
            var configuredPath = request.JavaExecutablePath.Trim();
            var probed = await _javaRuntimeProvider.ProbeAsync(configuredPath, cancellationToken).ConfigureAwait(false);

            if (probed is null)
            {
                return new JavaResolution(
                    null,
                    $"无法识别设置中指定的 Java 可执行文件：{configuredPath}。请检查路径，或留空以自动检测。");
            }

            if (requiredJavaMajor is > 0 && probed.MajorVersion < requiredJavaMajor.Value)
            {
                _logger.LogWarning(
                    "指定的 Java {JavaMajor} 低于版本建议的 Java {RequiredJava}，仍按用户设置继续启动",
                    probed.MajorVersion,
                    requiredJavaMajor.Value);
            }

            return new JavaResolution(probed, null);
        }

        var runtimes = await _javaRuntimeProvider.DiscoverAsync(cancellationToken).ConfigureAwait(false);
        var selected = JavaRuntimeSelector.Select(runtimes, requiredJavaMajor);

        if (selected is null)
        {
            return new JavaResolution(
                null,
                "未检测到可用的 Java 运行时。请安装 Java，或在设置中指定 java 可执行文件路径。");
        }

        if (requiredJavaMajor is > 0 && selected.MajorVersion < requiredJavaMajor.Value)
        {
            return new JavaResolution(
                null,
                $"该版本需要 Java {requiredJavaMajor.Value} 或更高版本，但本机只检测到 Java {selected.MajorVersion}（{selected.ExecutablePath}）。请安装合适的 Java，或在设置中手动指定。");
        }

        return new JavaResolution(selected, null);
    }

    private void ReleaseSession(Guid sessionId)
    {
        if (_sessions.TryRemove(sessionId, out var session))
            session.Dispose();
    }

    private void HandleSessionExited(Guid sessionId)
    {
        // 该回调由 ProjBobcat 的退出事件线程触发。延后到线程池再释放核心，
        // 避免在事件分发过程中释放 EventHandlerList。
        if (_sessions.TryRemove(sessionId, out var session))
            _ = Task.Run(session.Dispose);
    }

    internal static DefaultVersionLocator CreateVersionLocator(string root) =>
        new(root, ClientToken)
        {
            // 2.1.2 的默认账号解析器带 required 成员，无法直接构造；离线启动使用内存实现即可。
            // 档案解析器（launcher_profiles.json）由 DefaultVersionLocator 构造器自动创建。
            LauncherAccountParser = new InMemoryLauncherAccountParser(ClientToken)
        };

    private static JavaRuntimeInfo CreateJavaRuntimeInfo(JavaRuntime java)
    {
        var platform = OperatingSystem.IsWindows()
            ? OSPlatform.Windows
            : OperatingSystem.IsMacOS()
                ? OSPlatform.OSX
                : OSPlatform.Linux;

        var architecture = java.Architecture.ToLowerInvariant() switch
        {
            "x64" => Architecture.X64,
            "x86" => Architecture.X86,
            "arm64" => Architecture.Arm64,
            "arm" => Architecture.Arm,
            _ => RuntimeInformation.ProcessArchitecture
        };

        return new JavaRuntimeInfo(
            java.ExecutablePath,
            platform,
            architecture,
            UseSystemGlfwOnLinux: false,
            UseSystemOpenAlOnLinux: false);
    }

    /// <summary>仅用于运行库规则筛选（不执行 Java）的平台/架构信息。</summary>
    internal static JavaRuntimeInfo CreatePlatformJavaRuntimeInfo()
    {
        var platform = OperatingSystem.IsWindows()
            ? OSPlatform.Windows
            : OperatingSystem.IsMacOS()
                ? OSPlatform.OSX
                : OSPlatform.Linux;

        return new JavaRuntimeInfo(
            string.Empty,
            platform,
            RuntimeInformation.ProcessArchitecture,
            UseSystemGlfwOnLinux: false,
            UseSystemOpenAlOnLinux: false);
    }

    internal static string NormalizeDirectory(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim())));

    private static void Report(IProgress<LaunchLogEntry>? progress, LaunchLogKind kind, string message)
    {
        try
        {
            progress?.Report(new LaunchLogEntry(DateTimeOffset.Now, kind, message));
        }
        catch (Exception)
        {
            // 进度回调属于 UI 层；它抛出的异常不应中断启动流程。
        }
    }

    private CoreLaunchResult Fail(
        string message,
        Stopwatch stopwatch,
        IProgress<LaunchLogEntry>? progress,
        Exception? exception = null)
    {
        // 统一在出口脱敏与限长：即使调用方把第三方异常文本拼进消息，也不会把凭据带到 UI 或日志。
        var safeMessage = SensitiveDataRedactor.RedactAndTruncate(message, 1000);

        if (exception is null)
        {
            _logger.LogWarning("启动失败：{ErrorMessage}", safeMessage);
        }
        else
        {
            // 不把原始异常对象交给日志管线：异常消息可能包含带凭据的 URL/响应体。
            _logger.LogError(
                "启动失败：{ErrorMessage}；异常：{ExceptionType}: {ExceptionMessage}",
                safeMessage,
                exception.GetType().Name,
                LaunchLogSanitizer.FormatExceptionMessage(exception));
        }

        Report(progress, LaunchLogKind.Launcher, "启动失败：" + safeMessage);
        return CoreLaunchResult.Failure(safeMessage, stopwatch.Elapsed);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        foreach (var pair in _sessions)
        {
            if (_sessions.TryRemove(pair.Key, out var session))
                session.Dispose();
        }
    }

    private sealed record JavaResolution(JavaRuntime? Runtime, string? Error);

    private sealed record PreparedVersion(DefaultVersionLocator Locator, IVersionInfo Version);

    /// <summary>
    /// 一次启动会话：持有核心实例与事件订阅，直到游戏退出或启动失败后释放。
    /// </summary>
    private sealed class LaunchSession : IDisposable
    {
        private readonly ProjBobcatGameLauncher _owner;
        private readonly DefaultGameCore _core;
        private readonly IProgress<LaunchLogEntry>? _progress;
        private bool _disposed;

        public LaunchSession(
            ProjBobcatGameLauncher owner,
            DefaultGameCore core,
            IProgress<LaunchLogEntry>? progress)
        {
            _owner = owner;
            _core = core;
            _progress = progress;

            _core.LaunchLogEventDelegate += OnLaunchLog;
            _core.GameLogEventDelegate += OnGameLog;
            _core.GameExitEventDelegate += OnGameExit;
        }

        public Guid Id { get; } = Guid.NewGuid();

        private void OnLaunchLog(object? sender, LaunchLogEventArgs e)
        {
            var message = LaunchLogSanitizer.FormatProgress(e.Item, e.ItemRunTime);
            if (message is null)
                return;

            _owner._logger.LogInformation("启动进度：{Message}", message);
            Report(new LaunchLogEntry(DateTimeOffset.Now, LaunchLogKind.Launcher, message));
        }

        private void OnGameLog(object? sender, GameLogEventArgs e)
        {
            var raw = e.RawContent ?? e.Content;
            if (string.IsNullOrEmpty(raw))
                return;

            var safe = LaunchLogSanitizer.FormatGameLogLine(raw);
            _owner._logger.LogDebug("Minecraft：{Line}", safe);
            Report(new LaunchLogEntry(DateTimeOffset.Now, LaunchLogKind.Game, safe));
        }

        private void OnGameExit(object? sender, GameExitEventArgs e)
        {
            var message = LaunchLogSanitizer.FormatExitMessage(e.Exception, e.ExitCode);

            _owner._logger.LogInformation(
                "游戏进程退出：{VersionId}，退出码 {ExitCode}",
                e.SourceGameId,
                e.ExitCode);

            Report(new LaunchLogEntry(DateTimeOffset.Now, LaunchLogKind.GameExited, message, e.ExitCode));
            _owner.HandleSessionExited(Id);
        }

        private void Report(LaunchLogEntry entry)
        {
            try
            {
                _progress?.Report(entry);
            }
            catch (Exception exception)
            {
                _owner._logger.LogWarning(exception, "启动日志进度回调抛出异常");
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

            _core.LaunchLogEventDelegate -= OnLaunchLog;
            _core.GameLogEventDelegate -= OnGameLog;
            _core.GameExitEventDelegate -= OnGameExit;
            _core.Dispose();
        }
    }
}
