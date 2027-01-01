using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Services;

namespace FoxesLauncher.Core.Tests.Services;

public sealed class JavaRuntimeSelectorTests
{
    [Fact]
    public void Select_NoRuntimes_ReturnsNull()
    {
        Assert.Null(JavaRuntimeSelector.Select([]));
        Assert.Null(JavaRuntimeSelector.Select([], requiredMajor: 17));
    }

    [Fact]
    public void Select_WithoutRequirement_PrefersHighest64BitMajor()
    {
        JavaRuntime[] runtimes =
        [
            Runtime("jdk25-x64", 25, "x64"),
            Runtime("jdk21-x64", 21, "x64"),
            Runtime("jdk17-x86", 17, "x86")
        ];

        var selected = JavaRuntimeSelector.Select(runtimes);

        Assert.Equal(PathOf("jdk25-x64"), selected?.ExecutablePath);
    }

    [Fact]
    public void Select_WithoutRequirement_Prefers64BitOverHigher32Bit()
    {
        JavaRuntime[] runtimes =
        [
            Runtime("jdk25-x86", 25, "x86"),
            Runtime("jdk21-x64", 21, "x64")
        ];

        var selected = JavaRuntimeSelector.Select(runtimes);

        Assert.Equal(PathOf("jdk21-x64"), selected?.ExecutablePath);
    }

    [Fact]
    public void Select_WithRequirement_PrefersExactMajorAnd64Bit()
    {
        JavaRuntime[] runtimes =
        [
            Runtime("jdk17-x86", 17, "x86"),
            Runtime("jdk17-x64", 17, "x64"),
            Runtime("jdk21-x64", 21, "x64")
        ];

        var selected = JavaRuntimeSelector.Select(runtimes, requiredMajor: 17);

        Assert.Equal(PathOf("jdk17-x64"), selected?.ExecutablePath);
    }

    [Fact]
    public void Select_WithRequirement_PrefersNewer64BitOverExact32Bit()
    {
        JavaRuntime[] runtimes =
        [
            Runtime("jdk17-x86", 17, "x86"),
            Runtime("jdk21-x64", 21, "x64")
        ];

        var selected = JavaRuntimeSelector.Select(runtimes, requiredMajor: 17);

        Assert.Equal(PathOf("jdk21-x64"), selected?.ExecutablePath);
    }

    [Fact]
    public void Select_WithRequirement_Exact32BitIsUsedWhenNo64BitSatisfies()
    {
        JavaRuntime[] runtimes =
        [
            Runtime("jdk17-x86", 17, "x86"),
            Runtime("jdk16-x64", 16, "x64")
        ];

        var selected = JavaRuntimeSelector.Select(runtimes, requiredMajor: 17);

        Assert.Equal(PathOf("jdk17-x86"), selected?.ExecutablePath);
    }

    [Fact]
    public void Select_WithRequirement_WhenNoExactMajor_ChoosesSmallestNewerMajor()
    {
        JavaRuntime[] runtimes =
        [
            Runtime("jdk25-x64", 25, "x64"),
            Runtime("jdk21-x64", 21, "x64")
        ];

        var selected = JavaRuntimeSelector.Select(runtimes, requiredMajor: 17);

        Assert.Equal(PathOf("jdk21-x64"), selected?.ExecutablePath);
    }

    [Fact]
    public void Select_WithRequirement_WhenOnlyOlderMajorsExist_ChoosesHighestFallback()
    {
        JavaRuntime[] runtimes =
        [
            Runtime("jdk8-x64", 8, "x64"),
            Runtime("jdk11-x64", 11, "x64")
        ];

        var selected = JavaRuntimeSelector.Select(runtimes, requiredMajor: 17);

        Assert.Equal(PathOf("jdk11-x64"), selected?.ExecutablePath);
    }

    [Fact]
    public void Select_IgnoresInvalidEntries()
    {
        JavaRuntime[] runtimes =
        [
            Runtime("broken", 0, "x64"),
            new() { ExecutablePath = "   ", Version = "17", MajorVersion = 17, Architecture = "x64" },
            Runtime("jdk17-x64", 17, "x64")
        ];

        var selected = JavaRuntimeSelector.Select(runtimes, requiredMajor: 17);

        Assert.Equal(PathOf("jdk17-x64"), selected?.ExecutablePath);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    public void Select_NonPositiveRequirement_TreatsAsAutomatic(int? requiredMajor)
    {
        JavaRuntime[] runtimes =
        [
            Runtime("jdk17-x64", 17, "x64"),
            Runtime("jdk21-x64", 21, "x64")
        ];

        var selected = JavaRuntimeSelector.Select(runtimes, requiredMajor);

        Assert.Equal(PathOf("jdk21-x64"), selected?.ExecutablePath);
    }

    private static string PathOf(string name) => $"/opt/{name}/bin/java";

    private static JavaRuntime Runtime(string name, int major, string architecture) => new()
    {
        ExecutablePath = PathOf(name),
        Version = $"{major}.0.1",
        MajorVersion = major,
        Architecture = architecture,
        Vendor = "Test"
    };
}