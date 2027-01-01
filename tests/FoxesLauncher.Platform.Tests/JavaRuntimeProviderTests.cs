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
    public void EnumerateManagedCandidates_FindsInstalledRuntimesAndSkipsStaging()
    {
        var root = Path.Combine(Path.GetTempPath(), "foxes-launcher-tests", Guid.NewGuid().ToString("N"));
        var javaRoot = Path.Combine(root, "java");
        var executableName = OperatingSystem.IsWindows() ? "java.exe" : "java";
        var installed = Path.Combine(javaRoot, "java-runtime-delta", "bin", executableName);
        var macLayout = Path.Combine(javaRoot, "mac-jre", "Contents", "Home", "bin", executableName);
        var staging = Path.Combine(javaRoot, ".staging-abc", "bin", executableName);
        Directory.CreateDirectory(Path.GetDirectoryName(installed)!);
        Directory.CreateDirectory(Path.GetDirectoryName(macLayout)!);
        Directory.CreateDirectory(Path.GetDirectoryName(staging)!);
        File.WriteAllText(installed, "stub");
        File.WriteAllText(macLayout, "stub");
        File.WriteAllText(staging, "stub");
        try
        {
            var candidates = JavaRuntimeProvider.EnumerateManagedCandidates(root, executableName).ToList();

            Assert.Contains(installed, candidates);
            Assert.Contains(macLayout, candidates);
            Assert.DoesNotContain(staging, candidates);
            Assert.Empty(JavaRuntimeProvider.EnumerateManagedCandidates(Path.Combine(root, "missing"), executableName));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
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
