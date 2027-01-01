using FoxesLauncher.Core.Models;
using FoxesLauncher.Platform;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoxesLauncher.Platform.Tests;

public sealed class JavaRuntimeProviderTests
{
    [Fact]
    public async Task ProbeAsync_WhenExecutableDoesNotExist_ReturnsNull()
    {
        var paths = AppPaths.CreatePortable(Path.Combine(Path.GetTempPath(), "foxes-launcher-tests", Guid.NewGuid().ToString("N")));
        var provider = new JavaRuntimeProvider(paths, NullLogger<JavaRuntimeProvider>.Instance);

        var missing = Path.Combine(Path.GetTempPath(), "foxes-launcher-tests", Guid.NewGuid().ToString("N"), "java");
        var result = await provider.ProbeAsync(missing);

        Assert.Null(result);
    }

    [Fact]
    public async Task ProbeAsync_WhenPathIsEmpty_ReturnsNull()
    {
        var paths = AppPaths.CreatePortable(Path.Combine(Path.GetTempPath(), "foxes-launcher-tests", Guid.NewGuid().ToString("N")));
        var provider = new JavaRuntimeProvider(paths, NullLogger<JavaRuntimeProvider>.Instance);

        Assert.Null(await provider.ProbeAsync("   "));
    }

    [Fact]
    public async Task DiscoverAsync_ReturnsReadOnlyListEvenWhenNoJavaIsInstalled()
    {
        // 在隔离目录下运行不保证能找到 Java；这里只验证发现流程不抛异常且结果可枚举。
        var paths = AppPaths.CreatePortable(Path.Combine(Path.GetTempPath(), "foxes-launcher-tests", Guid.NewGuid().ToString("N")));
        var provider = new JavaRuntimeProvider(paths, NullLogger<JavaRuntimeProvider>.Instance);

        var runtimes = await provider.DiscoverAsync();

        Assert.NotNull(runtimes);
        Assert.All(runtimes, runtime =>
        {
            Assert.True(Path.IsPathFullyQualified(runtime.ExecutablePath));
            Assert.True(runtime.MajorVersion > 0);
            Assert.False(string.IsNullOrWhiteSpace(runtime.Architecture));
        });
    }
}
