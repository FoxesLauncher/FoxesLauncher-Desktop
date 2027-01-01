using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Services;

namespace FoxesLauncher.Core.Tests.Services;

public sealed class VersionIsolationPolicyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "foxes-launcher-core-tests", Guid.NewGuid().ToString("N"));

    public VersionIsolationPolicyTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void HasInstanceData_EmptyVersionDirectory_IsFalse()
    {
        var versionDir = Path.Combine(_root, "versions", "1.20.1");
        Directory.CreateDirectory(versionDir);
        File.WriteAllText(Path.Combine(versionDir, "1.20.1.json"), "{}");
        File.WriteAllText(Path.Combine(versionDir, "1.20.1.jar"), "stub");

        Assert.False(VersionIsolationPolicy.HasInstanceData(versionDir));
    }

    [Theory]
    [InlineData("mods")]
    [InlineData("config")]
    [InlineData("saves")]
    [InlineData("resourcepacks")]
    [InlineData("shaderpacks")]
    [InlineData(".fabric")]
    [InlineData(".mixin.out")]
    public void HasInstanceData_MarkerDirectory_IsTrue(string marker)
    {
        var versionDir = Path.Combine(_root, "versions", marker);
        Directory.CreateDirectory(Path.Combine(versionDir, marker));

        Assert.True(VersionIsolationPolicy.HasInstanceData(versionDir));
    }

    [Theory]
    [InlineData("options.txt")]
    [InlineData("servers.dat")]
    public void HasInstanceData_MarkerFile_IsTrue(string marker)
    {
        var versionDir = Path.Combine(_root, "versions", marker);
        Directory.CreateDirectory(versionDir);
        File.WriteAllText(Path.Combine(versionDir, marker), "stub");

        Assert.True(VersionIsolationPolicy.HasInstanceData(versionDir));
    }

    [Fact]
    public void HasInstanceData_MissingDirectory_IsFalse()
    {
        Assert.False(VersionIsolationPolicy.HasInstanceData(Path.Combine(_root, "missing")));
    }

    [Fact]
    public void ShouldIsolate_Auto_UsesInstanceDataDetection()
    {
        var plain = Path.Combine(_root, "versions", "plain");
        var instance = Path.Combine(_root, "versions", "instance");
        Directory.CreateDirectory(plain);
        Directory.CreateDirectory(Path.Combine(instance, "mods"));

        Assert.False(VersionIsolationPolicy.ShouldIsolate(VersionIsolationMode.Auto, plain));
        Assert.True(VersionIsolationPolicy.ShouldIsolate(VersionIsolationMode.Auto, instance));
    }

    [Fact]
    public void ShouldIsolate_Always_And_Never_OverrideDetection()
    {
        var plain = Path.Combine(_root, "versions", "plain");
        var instance = Path.Combine(_root, "versions", "instance");
        Directory.CreateDirectory(plain);
        Directory.CreateDirectory(Path.Combine(instance, "mods"));

        Assert.True(VersionIsolationPolicy.ShouldIsolate(VersionIsolationMode.Always, plain));
        Assert.True(VersionIsolationPolicy.ShouldIsolate(VersionIsolationMode.Always, instance));
        Assert.False(VersionIsolationPolicy.ShouldIsolate(VersionIsolationMode.Never, instance));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
