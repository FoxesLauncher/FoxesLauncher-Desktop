using FoxesLauncher.Core.Services;

namespace FoxesLauncher.Core.Tests.Services;

public sealed class VersionStringComparerTests
{
    [Theory]
    [InlineData("1.20.1", "1.9.0", 1)]
    [InlineData("1.9.0", "1.20.1", -1)]
    [InlineData("1.20.10", "1.20.1", 1)]
    [InlineData("1.20.1", "1.20.1", 0)]
    [InlineData("1.20", "1.20.1", -1)]
    [InlineData("1.20.01", "1.20.1", 0)]
    [InlineData("1.21.1-neoforge-21.1.0", "1.21.1-forge-52.0.0", 1)]
    [InlineData("23w31a", "23w31b", -1)]
    [InlineData("1.20.1", "1.20.1-forge-47.2.0", -1)]
    [InlineData("1.0.0", "1.0.0-alpha", -1)]
    public void Compare_OrdersVersionStringsNaturally(string left, string right, int expectedSign)
    {
        var result = VersionStringComparer.Instance.Compare(left, right);

        Assert.Equal(expectedSign, Math.Sign(result));
    }

    [Fact]
    public void Sort_PlacesNewerMinecraftVersionsFirst()
    {
        var versions = new[] { "1.9.0", "1.20.1", "1.19.4", "1.20.10", "1.20.2" };

        var sorted = versions.OrderByDescending(version => version, VersionStringComparer.Instance).ToArray();

        Assert.Equal(["1.20.10", "1.20.2", "1.20.1", "1.19.4", "1.9.0"], sorted);
    }

    [Fact]
    public void Compare_NullHandling()
    {
        Assert.Equal(0, VersionStringComparer.Instance.Compare(null, null));
        Assert.True(VersionStringComparer.Instance.Compare(null, "1.0") < 0);
        Assert.True(VersionStringComparer.Instance.Compare("1.0", null) > 0);
    }
}