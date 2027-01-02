using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Backend.Tests;

public sealed class JavaRuntimeInstallServiceTests
{
    [Fact]
    public async Task InstallAsync_WithUnknownSource_FailsWithoutRequests()
    {
        using var context = new RouterContext();

        var result = await context.Service.InstallAsync(21, (JavaDownloadSource)99);

        Assert.False(result.Succeeded);
        Assert.Contains("不支持的 Java 下载来源", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(context.Handler.Requests);
    }

    [Fact]
    public async Task InstallAsync_WithMojangSource_DelegatesToMojangService()
    {
        using var context = new RouterContext();

        var result = await context.Service.InstallAsync(21, JavaDownloadSource.Mojang);

        Assert.False(result.Succeeded);
        Assert.Contains(MojangJavaRuntimeInstallService.RuntimeIndexUrl, context.Handler.Requests);
        Assert.DoesNotContain(context.Handler.Requests, url => url.StartsWith(AdoptiumJavaRuntimeInstallService.ApiBaseUrl, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task InstallAsync_WithAdoptiumSource_DelegatesToAdoptiumService()
    {
        using var context = new RouterContext();

        var result = await context.Service.InstallAsync(21, JavaDownloadSource.Adoptium);

        Assert.False(result.Succeeded);
        Assert.Contains(context.Handler.Requests, url => url.StartsWith(AdoptiumJavaRuntimeInstallService.ApiBaseUrl, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(context.Handler.Requests, url => url.StartsWith(MojangJavaRuntimeInstallService.RuntimeIndexUrl, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class RouterContext : IDisposable
    {
        public RouterContext()
        {
            Temp = new TempDirectory();
            Paths = new TestPaths(Temp.Path);
            Handler = new StubHttpMessageHandler();
            var factory = new StubHttpClientFactory(Handler);
            var java = new FakeJavaRuntimeProvider();
            var mojang = new MojangJavaRuntimeInstallService(
                factory,
                java,
                Paths,
                NullLogger<MojangJavaRuntimeInstallService>.Instance);
            var adoptium = new AdoptiumJavaRuntimeInstallService(
                factory,
                java,
                Paths,
                NullLogger<AdoptiumJavaRuntimeInstallService>.Instance);
            Service = new JavaRuntimeInstallService(mojang, adoptium);
        }

        public TempDirectory Temp { get; }

        public TestPaths Paths { get; }

        public StubHttpMessageHandler Handler { get; }

        public JavaRuntimeInstallService Service { get; }

        public void Dispose() => Temp.Dispose();
    }

    private sealed class TestPaths : IAppPaths
    {
        public TestPaths(string root)
        {
            Root = root;
        }

        public string Root { get; }

        public string ConfigDirectory => Path.Combine(Root, "config");

        public string DataDirectory => Path.Combine(Root, "data");

        public string CacheDirectory => Path.Combine(Root, "cache");

        public string LogsDirectory => Path.Combine(Root, "logs");

        public string DefaultGameDirectory => Path.Combine(Root, ".minecraft");

        public string SettingsFilePath => Path.Combine(ConfigDirectory, "settings.json");
    }
}
