using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using Microsoft.Extensions.Logging;
using ProjBobcat.Class.Model;
using ProjBobcat.Class.Model.Auth;
using ProjBobcat.DefaultComponent.Authenticator;

namespace FoxesLauncher.Backend;

/// <summary>
/// 外置登录（Yggdrasil / authlib-injector）：登录时用 ProjBobcat 的 YggdrasilAuthenticator 验证凭据并选择档案，
/// 同时下载/校验 authlib-injector；密码、访问令牌与登录状态只保存在当前进程内存中，不写入设置或日志。
/// 启动时由 <see cref="ProjBobcatGameLauncher"/> 读取内存会话并再次认证，同时把 authlib-injector 作为 Java Agent 注入。
/// </summary>
public sealed class ExternalAccountService : IExternalAccountService
{
    public const string OfficialAuthlibInjectorMetadataUrl = "https://authlib-injector.yushi.moe/artifact/latest.json";
    public const string MirrorAuthlibInjectorMetadataUrl = "https://bmclapi2.bangbang93.com/mirrors/authlib-injector/artifact/latest.json";
    public const string AuthlibInjectorDirectoryName = "authlib-injector";
    internal const string UserAgent = "FoxesLauncher/0.1.0 (+https://github.com/FoxesLauncher/FoxesLauncher-Desktop)";
    internal const int AuthTimeoutSeconds = 30;

    private const int MetadataTimeoutSeconds = 30;
    private const int DownloadTimeoutSeconds = 120;
    private const long MaxAuthlibInjectorBytes = 10L * 1024 * 1024;

    private static readonly Regex Sha256Regex = new("^[0-9a-fA-F]{64}$", RegexOptions.Compiled);
    private static readonly Regex VersionRegex = new("^[0-9A-Za-z][0-9A-Za-z._-]{0,39}$", RegexOptions.Compiled);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IAppPaths _appPaths;
    private readonly ILogger<ExternalAccountService> _logger;
    private readonly SemaphoreSlim _loginGate = new(1, 1);
    private readonly Lock _sessionGate = new();
    private Session? _session;

    public ExternalAccountService(
        IHttpClientFactory httpClientFactory,
        IAppPaths appPaths,
        ILogger<ExternalAccountService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _appPaths = appPaths;
        _logger = logger;
    }

    public ExternalAccountSessionInfo? CurrentSession
    {
        get
        {
            lock (_sessionGate)
                return _session?.Info;
        }
    }

    public void Logout()
    {
        lock (_sessionGate)
            _session = null;
    }

    public async Task<ExternalAccountLoginResult> LoginAsync(
        string authServer,
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _loginGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // 每次登录都是新的尝试：先清除旧会话，失败时不会留下与当前输入不符的登录状态。
            Logout();

            var errors = ExternalAccountRules.ValidateLogin(authServer, email, password);
            if (errors.Count > 0)
                return ExternalAccountLoginResult.Failure(string.Join(" ", errors));

            var normalizedServer = ExternalAccountRules.NormalizeAuthServer(authServer);
            var normalizedEmail = ExternalAccountRules.NormalizeEmail(email);

            var auth = await AuthenticateAsync(normalizedServer, normalizedEmail, password, cancellationToken).ConfigureAwait(false);
            if (!auth.Succeeded || auth.Info is null)
            {
                var authError = auth.ErrorMessage ?? "外置登录失败。";
                _logger.LogWarning("{Reason}", SensitiveDataRedactor.RedactAndTruncate(authError, 300));
                return ExternalAccountLoginResult.Failure(authError);
            }

            AuthlibInjectorArtifact artifact;
            try
            {
                artifact = await EnsureAuthlibInjectorAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or HttpRequestException or InvalidOperationException or JsonException)
            {
                var message = SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300);
                _logger.LogWarning("准备 authlib-injector 失败：{ExceptionType}: {Message}", exception.GetType().Name, message);
                return ExternalAccountLoginResult.Failure("准备 authlib-injector 失败：" + message);
            }

            lock (_sessionGate)
            {
                _session = new Session(auth.Info, password, artifact.FilePath, artifact.Version);
            }

            _logger.LogInformation(
                "外置登录成功：{PlayerName}（{AuthServer}），authlib-injector {Version}",
                auth.Info.PlayerName,
                normalizedServer,
                artifact.Version);
            return ExternalAccountLoginResult.Success(auth.Info.PlayerName, auth.Info.Uuid, artifact.Version);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Logout();
            throw;
        }
        catch (Exception exception)
        {
            Logout();
            var message = SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300);
            _logger.LogWarning("外置登录出现未处理的错误：{ExceptionType}: {Message}", exception.GetType().Name, message);
            return ExternalAccountLoginResult.Failure("外置登录失败：" + message);
        }
        finally
        {
            _loginGate.Release();
        }
    }

    /// <summary>供启动后端读取当前会话的凭据、Agent 路径与账号信息；不匹配时返回 false。</summary>
    internal bool TryGetLaunchContext(string? authServer, string? email, out ExternalAccountLaunchContext context)
    {
        var expectedServer = ExternalAccountRules.NormalizeAuthServer(authServer);
        var expectedEmail = ExternalAccountRules.NormalizeEmail(email);
        lock (_sessionGate)
        {
            if (_session is null ||
                !_session.Info.AuthServer.Equals(expectedServer, StringComparison.OrdinalIgnoreCase) ||
                !_session.Info.Email.Equals(expectedEmail, StringComparison.OrdinalIgnoreCase))
            {
                context = null!;
                return false;
            }

            context = new ExternalAccountLaunchContext(
                _session.Info,
                _session.Password,
                _session.AuthlibInjectorPath,
                _session.AuthlibInjectorVersion);
            return true;
        }
    }

    private async Task<AuthOutcome> AuthenticateAsync(
        string authServer,
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        // 使用与启动时相同的 ProjBobcat 认证器，保证登录校验与启动认证对响应结构的理解一致。
        var parser = new InMemoryLauncherAccountParser(ProjBobcatGameLauncher.ClientToken);
        var authenticator = new YggdrasilAuthenticator
        {
            Email = email,
            Password = password,
            AuthServer = authServer,
            HttpClientFactory = new ExternalAuthHttpClientFactory(_httpClientFactory, TimeSpan.FromSeconds(AuthTimeoutSeconds)),
            LauncherAccountParser = parser
        };

        AuthResultBase result;
        try
        {
            result = await authenticator.AuthTaskAsync(userField: true).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return AuthOutcome.Failure("外置登录超时，请检查网络或认证服务器后重试。");
        }
        catch (HttpRequestException exception)
        {
            return AuthOutcome.Failure(
                "无法连接外置认证服务器：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }
        catch (JsonException)
        {
            return AuthOutcome.Failure("认证服务器返回了无法解析的数据。");
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return AuthOutcome.Failure(
                "外置登录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        if (result.AuthStatus != AuthStatus.Succeeded)
            return AuthOutcome.Failure(MapAuthFailure(result));

        var profile = result.SelectedProfile;
        if (profile is null || profile.Id == Guid.Empty || string.IsNullOrWhiteSpace(profile.Name))
            return AuthOutcome.Failure("认证服务器没有返回选中的游戏档案，无法用于启动。");
        if (string.IsNullOrWhiteSpace(result.AccessToken))
            return AuthOutcome.Failure("认证服务器没有返回访问令牌，无法用于启动。");

        return AuthOutcome.Success(new ExternalAccountSessionInfo
        {
            AuthServer = authServer,
            Email = email,
            PlayerName = profile.Name,
            Uuid = profile.Id.ToString()
        });
    }

    private static string MapAuthFailure(AuthResultBase result)
    {
        var error = result.Error;
        var raw = string.Join(
            "；",
            new[] { error?.Error, error?.ErrorMessage, error?.Cause }
                .Where(part => !string.IsNullOrWhiteSpace(part))
                .Select(part => part!.Trim()));

        if (raw.Contains("Unauthorized", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("Forbidden", StringComparison.OrdinalIgnoreCase))
        {
            return "外置登录失败：邮箱/用户名或密码错误，或该账号无权登录。";
        }

        if (raw.Contains("没有发现档案", StringComparison.Ordinal))
            return "外置登录失败：该账号没有可用的游戏档案。";

        if (raw.Length == 0)
            return "外置登录失败：认证服务器返回了失败结果。";

        return "外置登录失败：" + SensitiveDataRedactor.RedactAndTruncate(raw, 300);
    }

    private async Task<AuthlibInjectorArtifact> EnsureAuthlibInjectorAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_appPaths.DataDirectory) || !Path.IsPathFullyQualified(_appPaths.DataDirectory))
            throw new InvalidOperationException("启动器数据目录无效，无法保存 authlib-injector。");

        var cacheDirectory = Path.Combine(_appPaths.DataDirectory, AuthlibInjectorDirectoryName);
        try
        {
            Directory.CreateDirectory(cacheDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("无法创建 authlib-injector 缓存目录：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        var failures = new List<string>();
        foreach (var metadataUrl in new[] { OfficialAuthlibInjectorMetadataUrl, MirrorAuthlibInjectorMetadataUrl })
        {
            try
            {
                var metadata = await FetchMetadataAsync(metadataUrl, cancellationToken).ConfigureAwait(false);
                return await EnsureArtifactAsync(metadata, cacheDirectory, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or HttpRequestException or InvalidOperationException or JsonException)
            {
                var message = SensitiveDataRedactor.RedactAndTruncate(exception.Message, 240);
                failures.Add(message);
                _logger.LogWarning(
                    "从 {Source} 准备 authlib-injector 失败：{ExceptionType}: {Message}",
                    metadataUrl.Contains("bmclapi", StringComparison.OrdinalIgnoreCase) ? "BMCLAPI" : "官方",
                    exception.GetType().Name,
                    message);
            }
        }

        var details = string.Join("；", failures.Distinct(StringComparer.Ordinal));
        throw new InvalidOperationException(
            details.Length == 0 ? "无法获取 authlib-injector。" : "无法获取或校验 authlib-injector：" + details);
    }

    private async Task<AuthlibMetadata> FetchMetadataAsync(string metadataUrl, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
        string json;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(MetadataTimeoutSeconds));
            using var request = new HttpRequestMessage(HttpMethod.Get, metadataUrl);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"获取 authlib-injector 版本信息失败（HTTP {(int)response.StatusCode}）。");
            }

            json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("获取 authlib-injector 版本信息超时，请检查网络后重试。");
        }
        catch (HttpRequestException exception)
        {
            throw new InvalidOperationException(
                "获取 authlib-injector 版本信息失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidOperationException("authlib-injector 版本信息格式无效。");

            var version = GetString(root, "version");
            var downloadUrl = GetString(root, "download_url");
            var sha256 = GetString(root, "checksums", "sha256");
            if (version is null || !VersionRegex.IsMatch(version))
                throw new InvalidOperationException("authlib-injector 版本号无效。");
            if (downloadUrl is null ||
                downloadUrl.Length > 1024 ||
                !Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException("authlib-injector 下载地址无效（必须是 HTTPS）。");
            }

            if (sha256 is null || !Sha256Regex.IsMatch(sha256))
                throw new InvalidOperationException("authlib-injector 的 SHA256 校验值无效。");

            return new AuthlibMetadata(version, downloadUrl, sha256.ToLowerInvariant());
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("authlib-injector 版本信息无法解析。");
        }
    }

    private async Task<AuthlibInjectorArtifact> EnsureArtifactAsync(
        AuthlibMetadata metadata,
        string cacheDirectory,
        CancellationToken cancellationToken)
    {
        var fileName = $"authlib-injector-{metadata.Version}.jar";
        var targetPath = SafePath.ResolveUnder(cacheDirectory, fileName);
        if (targetPath is null ||
            !string.Equals(
                Path.GetDirectoryName(targetPath),
                Path.TrimEndingDirectorySeparator(cacheDirectory),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            throw new InvalidOperationException("authlib-injector 缓存路径无效。");
        }

        if (File.Exists(targetPath))
        {
            try
            {
                var cachedHash = await ComputeSha256Async(targetPath, cancellationToken).ConfigureAwait(false);
                if (cachedHash.Equals(metadata.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogInformation("使用已缓存的 authlib-injector {Version}：{Path}", metadata.Version, targetPath);
                    return new AuthlibInjectorArtifact(targetPath, metadata.Version);
                }

                _logger.LogWarning("缓存的 authlib-injector 校验不一致，将重新下载：{Path}", targetPath);
                File.Delete(targetPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException("检查已缓存的 authlib-injector 失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
            }
        }

        var tempPath = Path.Combine(cacheDirectory, $".{fileName}.{Guid.NewGuid():N}.part");
        try
        {
            var client = _httpClientFactory.CreateClient(GameInstallService.HttpClientName);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(DownloadTimeoutSeconds));
            using var request = new HttpRequestMessage(HttpMethod.Get, metadata.DownloadUrl);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"下载 authlib-injector 失败（HTTP {(int)response.StatusCode}）。");
            }

            if (response.Content.Headers.ContentLength is > MaxAuthlibInjectorBytes)
                throw new InvalidOperationException("authlib-injector 文件大小超出预期上限。");

            await using (var source = await response.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false))
            await using (var destination = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long total = 0;
                while (true)
                {
                    var read = await source.ReadAsync(buffer, timeoutCts.Token).ConfigureAwait(false);
                    if (read == 0)
                        break;
                    total += read;
                    if (total > MaxAuthlibInjectorBytes)
                        throw new InvalidOperationException("authlib-injector 文件大小超出预期上限。");
                    await destination.WriteAsync(buffer.AsMemory(0, read), timeoutCts.Token).ConfigureAwait(false);
                }
            }

            var actualHash = await ComputeSha256Async(tempPath, cancellationToken).ConfigureAwait(false);
            if (!actualHash.Equals(metadata.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("authlib-injector SHA256 校验失败，已取消安装。");

            File.Move(tempPath, targetPath, overwrite: true);
            _logger.LogInformation(
                "已下载并校验 authlib-injector {Version}（{Bytes} 字节）：{Path}",
                metadata.Version,
                new System.IO.FileInfo(targetPath).Length,
                targetPath);
            return new AuthlibInjectorArtifact(targetPath, metadata.Version);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("下载 authlib-injector 超时，请检查网络后重试。");
        }
        catch (HttpRequestException exception)
        {
            throw new InvalidOperationException(
                "下载 authlib-injector 失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("写入 authlib-injector 失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200));
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // 临时文件清理失败不影响结果。
            }
        }
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string? GetString(JsonElement element, params string[] names)
    {
        var current = element;
        foreach (var name in names)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
                return null;
        }

        return current.ValueKind == JsonValueKind.String ? current.GetString() : null;
    }

    private sealed record Session(
        ExternalAccountSessionInfo Info,
        string Password,
        string AuthlibInjectorPath,
        string AuthlibInjectorVersion);

    private sealed record AuthOutcome(
        bool Succeeded,
        ExternalAccountSessionInfo? Info,
        string? ErrorMessage)
    {
        public static AuthOutcome Success(ExternalAccountSessionInfo info) => new(true, info, null);
        public static AuthOutcome Failure(string errorMessage) => new(false, null, errorMessage);
    }

    private sealed record AuthlibInjectorArtifact(string FilePath, string Version);

    private sealed record AuthlibMetadata(string Version, string DownloadUrl, string Sha256);
}

/// <summary>启动后端从内存会话读取的外置启动上下文；包含密码，只允许在 Backend 内部使用。</summary>
internal sealed record ExternalAccountLaunchContext(
    ExternalAccountSessionInfo Info,
    string Password,
    string AuthlibInjectorPath,
    string AuthlibInjectorVersion);

/// <summary>为 ProjBobcat 认证器创建带超时与 User-Agent 的 HttpClient；不改变 IHttpClientFactory 的命名客户端配置。</summary>
internal sealed class ExternalAuthHttpClientFactory(IHttpClientFactory inner, TimeSpan timeout) : IHttpClientFactory
{
    public HttpClient CreateClient(string name)
    {
        var client = inner.CreateClient(name);
        client.Timeout = timeout;
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", ExternalAccountService.UserAgent);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
        return client;
    }
}
