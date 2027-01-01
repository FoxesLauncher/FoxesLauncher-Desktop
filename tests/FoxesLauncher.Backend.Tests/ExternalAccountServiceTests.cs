using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class ExternalAccountServiceTests
{
    private const string AuthServer = "http://127.0.0.1:18766";
    private const string AuthUrl = AuthServer + "/authserver/authenticate";
    private const string Email = "player@example.com";
    private const string Password = "foxes-test-pass";
    private const string PlayerName = "AuthProbe";
    private const string Uuid = "11111111-2222-3333-4444-555555555555";
    private const string AgentVersion = "1.2.8";
    private const string DownloadUrl = "https://cdn.example.test/authlib-injector-1.2.8.jar";
    private const string MirrorDownloadUrl = "https://mirror.example.test/authlib-injector-1.2.8.jar";
    private static readonly byte[] AgentBytes = Encoding.UTF8.GetBytes("fake-authlib-injector-jar");

    [Fact]
    public async Task LoginAsync_Success_AuthenticatesDownloadsAgentAndStoresSession()
    {
        using var context = new Context();
        context.Handler.AddText(AuthUrl, SuccessJson());
        context.Handler.AddText(ExternalAccountService.OfficialAuthlibInjectorMetadataUrl, MetadataJson(DownloadUrl, Sha256(AgentBytes)));
        context.Handler.Add(DownloadUrl, AgentBytes);

        var result = await context.Service.LoginAsync(AuthServer, Email, Password);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal(PlayerName, result.PlayerName);
        Assert.Equal(Uuid, result.Uuid);
        Assert.Equal(AgentVersion, result.AuthlibInjectorVersion);
        var session = context.Service.CurrentSession;
        Assert.NotNull(session);
        Assert.Equal(AuthServer, session.AuthServer);
        Assert.Equal(Email, session.Email);
        Assert.Equal(PlayerName, session.PlayerName);
        Assert.Equal(Uuid, session.Uuid);
        Assert.Contains(AuthUrl, context.Handler.Requests);
        Assert.Contains(ExternalAccountService.OfficialAuthlibInjectorMetadataUrl, context.Handler.Requests);
        Assert.Contains(DownloadUrl, context.Handler.Requests);
        Assert.DoesNotContain(ExternalAccountService.MirrorAuthlibInjectorMetadataUrl, context.Handler.Requests);
        var jarPath = AgentPath(context);
        Assert.True(File.Exists(jarPath));
        Assert.Equal(AgentBytes, await File.ReadAllBytesAsync(jarPath));

        Assert.True(context.Service.TryGetLaunchContext(AuthServer + "/", Email.ToUpperInvariant(), out var launch));
        Assert.Equal(Password, launch.Password);
        Assert.Equal(jarPath, launch.AuthlibInjectorPath);
        Assert.Equal(AgentVersion, launch.AuthlibInjectorVersion);
        Assert.Equal(PlayerName, launch.Info.PlayerName);
    }

    [Fact]
    public async Task LoginAsync_WithInvalidServer_FailsWithoutRequests()
    {
        using var context = new Context();

        var result = await context.Service.LoginAsync("http://example.com/api/yggdrasil", Email, Password);

        Assert.False(result.Succeeded);
        Assert.Contains("HTTPS", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(context.Handler.Requests);
        Assert.Null(context.Service.CurrentSession);
    }

    [Fact]
    public async Task LoginAsync_WithInvalidEmail_FailsWithoutRequests()
    {
        using var context = new Context();

        var result = await context.Service.LoginAsync(AuthServer, "bad name", Password);

        Assert.False(result.Succeeded);
        Assert.Contains("邮箱/用户名", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(context.Handler.Requests);
    }

    [Fact]
    public async Task LoginAsync_WhenCredentialsRejected_ReturnsFriendlyErrorAndClearsPreviousSession()
    {
        using var context = new Context();
        RegisterSuccessfulAgent(context);
        context.Handler.AddText(AuthUrl, SuccessJson());
        var first = await context.Service.LoginAsync(AuthServer, Email, Password);
        Assert.True(first.Succeeded, first.ErrorMessage);
        Assert.NotNull(context.Service.CurrentSession);

        context.Handler.AddText(
            AuthUrl,
            "{\"error\":\"ForbiddenOperationException\",\"errorMessage\":\"Invalid credentials. Invalid username or password.\"}",
            HttpStatusCode.Forbidden);
        var second = await context.Service.LoginAsync(AuthServer, Email, "wrong-password");

        Assert.False(second.Succeeded);
        Assert.Contains("邮箱/用户名或密码错误", second.ErrorMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("wrong-password", second.ErrorMessage, StringComparison.Ordinal);
        Assert.Null(context.Service.CurrentSession);
    }

    [Fact]
    public async Task LoginAsync_WhenNoSelectedProfile_Fails()
    {
        using var context = new Context();
        context.Handler.AddText(AuthUrl, AuthJsonWithoutSelectedProfile());

        var result = await context.Service.LoginAsync(AuthServer, Email, Password);

        Assert.False(result.Succeeded);
        Assert.Contains("选中的游戏档案", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Null(context.Service.CurrentSession);
        Assert.DoesNotContain(ExternalAccountService.OfficialAuthlibInjectorMetadataUrl, context.Handler.Requests);
    }

    [Fact]
    public async Task LoginAsync_UsesMirrorWhenOfficialMetadataFails()
    {
        using var context = new Context();
        context.Handler.AddText(AuthUrl, SuccessJson());
        context.Handler.AddText(ExternalAccountService.OfficialAuthlibInjectorMetadataUrl, "not found", HttpStatusCode.NotFound);
        context.Handler.AddText(ExternalAccountService.MirrorAuthlibInjectorMetadataUrl, MetadataJson(MirrorDownloadUrl, Sha256(AgentBytes)));
        context.Handler.Add(MirrorDownloadUrl, AgentBytes);

        var result = await context.Service.LoginAsync(AuthServer, Email, Password);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Contains(ExternalAccountService.OfficialAuthlibInjectorMetadataUrl, context.Handler.Requests);
        Assert.Contains(ExternalAccountService.MirrorAuthlibInjectorMetadataUrl, context.Handler.Requests);
        Assert.Contains(MirrorDownloadUrl, context.Handler.Requests);
        Assert.True(File.Exists(AgentPath(context)));
    }

    [Fact]
    public async Task LoginAsync_WhenAllMetadataSourcesFail_FailsAndLeavesNoSession()
    {
        using var context = new Context();
        context.Handler.AddText(AuthUrl, SuccessJson());
        context.Handler.AddText(ExternalAccountService.OfficialAuthlibInjectorMetadataUrl, "not found", HttpStatusCode.NotFound);
        context.Handler.AddText(ExternalAccountService.MirrorAuthlibInjectorMetadataUrl, "not found", HttpStatusCode.NotFound);

        var result = await context.Service.LoginAsync(AuthServer, Email, Password);

        Assert.False(result.Succeeded);
        Assert.Contains("准备 authlib-injector 失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Null(context.Service.CurrentSession);
        Assert.False(File.Exists(AgentPath(context)));
    }

    [Fact]
    public async Task LoginAsync_WhenDownloadHashMismatch_FailsAndLeavesNoJarOrTempFile()
    {
        using var context = new Context();
        context.Handler.AddText(AuthUrl, SuccessJson());
        context.Handler.AddText(ExternalAccountService.OfficialAuthlibInjectorMetadataUrl, MetadataJson(DownloadUrl, Sha256(AgentBytes)));
        context.Handler.Add(DownloadUrl, Encoding.UTF8.GetBytes("different-content"));

        var result = await context.Service.LoginAsync(AuthServer, Email, Password);

        Assert.False(result.Succeeded);
        Assert.Contains("SHA256 校验失败", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Null(context.Service.CurrentSession);
        Assert.False(File.Exists(AgentPath(context)));
        var directory = Path.GetDirectoryName(AgentPath(context))!;
        Assert.Empty(Directory.Exists(directory) ? Directory.EnumerateFiles(directory, "*.part") : []);
    }

    [Fact]
    public async Task LoginAsync_WhenCacheIsValid_ReusesAgentWithoutDownloading()
    {
        using var context = new Context();
        WriteCachedAgent(context, AgentBytes);
        context.Handler.AddText(AuthUrl, SuccessJson());
        context.Handler.AddText(ExternalAccountService.OfficialAuthlibInjectorMetadataUrl, MetadataJson(DownloadUrl, Sha256(AgentBytes)));

        var result = await context.Service.LoginAsync(AuthServer, Email, Password);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.DoesNotContain(DownloadUrl, context.Handler.Requests);
        Assert.Equal(AgentBytes, await File.ReadAllBytesAsync(AgentPath(context)));
    }

    [Fact]
    public async Task LoginAsync_WhenCachedAgentIsCorrupt_ReplacesItAfterDownload()
    {
        using var context = new Context();
        WriteCachedAgent(context, Encoding.UTF8.GetBytes("corrupt"));
        context.Handler.AddText(AuthUrl, SuccessJson());
        context.Handler.AddText(ExternalAccountService.OfficialAuthlibInjectorMetadataUrl, MetadataJson(DownloadUrl, Sha256(AgentBytes)));
        context.Handler.Add(DownloadUrl, AgentBytes);

        var result = await context.Service.LoginAsync(AuthServer, Email, Password);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Contains(DownloadUrl, context.Handler.Requests);
        Assert.Equal(AgentBytes, await File.ReadAllBytesAsync(AgentPath(context)));
    }

    [Theory]
    [InlineData("http://cdn.example.test/authlib-injector-1.2.8.jar", "HTTPS")]
    [InlineData("https://cdn.example.test/authlib-injector-1.2.8.jar", "SHA256")]
    public async Task LoginAsync_WithInvalidMetadata_Fails(string downloadUrl, string expectedErrorPart)
    {
        using var context = new Context();
        context.Handler.AddText(AuthUrl, SuccessJson());
        var metadata = expectedErrorPart == "SHA256"
            ? MetadataJson(downloadUrl, "not-a-sha256")
            : MetadataJson(downloadUrl, Sha256(AgentBytes));
        context.Handler.AddText(ExternalAccountService.OfficialAuthlibInjectorMetadataUrl, metadata);

        var result = await context.Service.LoginAsync(AuthServer, Email, Password);

        Assert.False(result.Succeeded);
        Assert.Contains(expectedErrorPart, result.ErrorMessage, StringComparison.Ordinal);
        Assert.Null(context.Service.CurrentSession);
    }

    [Fact]
    public async Task LoginAsync_WithMalformedMetadata_Fails()
    {
        using var context = new Context();
        context.Handler.AddText(AuthUrl, SuccessJson());
        context.Handler.AddText(ExternalAccountService.OfficialAuthlibInjectorMetadataUrl, "not json");

        var result = await context.Service.LoginAsync(AuthServer, Email, Password);

        Assert.False(result.Succeeded);
        Assert.Contains("无法解析", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryGetLaunchContext_MatchesNormalizedServerAndEmail_AndLogoutClears()
    {
        using var context = new Context();
        RegisterSuccessfulAgent(context);
        context.Handler.AddText(AuthUrl, SuccessJson());
        var login = await context.Service.LoginAsync(AuthServer + "/", Email, Password);
        Assert.True(login.Succeeded, login.ErrorMessage);

        Assert.True(context.Service.TryGetLaunchContext(AuthServer, Email, out _));
        Assert.True(context.Service.TryGetLaunchContext(AuthServer + "//", "  " + Email.ToUpperInvariant() + "  ", out _));
        Assert.False(context.Service.TryGetLaunchContext("https://other.example.com/api/yggdrasil", Email, out _));
        Assert.False(context.Service.TryGetLaunchContext(AuthServer, "other@example.com", out _));

        context.Service.Logout();

        Assert.Null(context.Service.CurrentSession);
        Assert.False(context.Service.TryGetLaunchContext(AuthServer, Email, out _));
    }

    [Fact]
    public async Task LoginAsync_WhenUnavailable_DoesNotPersistCredentialsInFiles()
    {
        using var context = new Context();
        RegisterSuccessfulAgent(context);
        context.Handler.AddText(AuthUrl, SuccessJson());
        var result = await context.Service.LoginAsync(AuthServer, Email, Password);
        Assert.True(result.Succeeded, result.ErrorMessage);

        var files = Directory.GetFiles(context.Temp.Path, "*", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var content = await File.ReadAllTextAsync(file);
            Assert.DoesNotContain(Password, content, StringComparison.Ordinal);
            Assert.DoesNotContain("test-access-token", content, StringComparison.Ordinal);
            Assert.DoesNotContain(Email, content, StringComparison.Ordinal);
        }
    }

    private static void RegisterSuccessfulAgent(Context context)
    {
        context.Handler.AddText(ExternalAccountService.OfficialAuthlibInjectorMetadataUrl, MetadataJson(DownloadUrl, Sha256(AgentBytes)));
        context.Handler.Add(DownloadUrl, AgentBytes);
    }

    private static string AgentPath(Context context) =>
        Path.Combine(context.Temp.Path, "data", ExternalAccountService.AuthlibInjectorDirectoryName, $"authlib-injector-{AgentVersion}.jar");

    private static void WriteCachedAgent(Context context, byte[] bytes)
    {
        var path = AgentPath(context);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    private static string SuccessJson() => JsonSerializer.Serialize(new
    {
        accessToken = "test-access-token",
        clientToken = "test-client-token",
        availableProfiles = new[] { new { id = Uuid, name = PlayerName } },
        selectedProfile = new { id = Uuid, name = PlayerName },
        user = new { id = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", properties = Array.Empty<object>() }
    });

    private static string AuthJsonWithoutSelectedProfile() => JsonSerializer.Serialize(new
    {
        accessToken = "test-access-token",
        clientToken = "test-client-token",
        availableProfiles = new[] { new { id = Uuid, name = PlayerName } },
        selectedProfile = (object?)null,
        user = new { id = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", properties = Array.Empty<object>() }
    });

    private static string MetadataJson(string downloadUrl, string sha256) => JsonSerializer.Serialize(new
    {
        build_number = 56,
        version = AgentVersion,
        release_time = "2026-07-11T17:14:13Z",
        download_url = downloadUrl,
        checksums = new { sha256 }
    });

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private sealed class Context : IDisposable
    {
        public Context()
        {
            Factory = new StubHttpClientFactory(Handler);
            Service = new ExternalAccountService(
                Factory,
                new TestAppPaths(Temp.Path),
                NullLogger<ExternalAccountService>.Instance);
        }

        public TempDirectory Temp { get; } = new();

        public StubHttpMessageHandler Handler { get; } = new();

        public StubHttpClientFactory Factory { get; }

        public ExternalAccountService Service { get; }

        public void Dispose() => Temp.Dispose();
    }
}
