using System.Runtime.InteropServices;
using FoxesLauncher.Platform;

namespace FoxesLauncher.Platform.Tests;

public sealed class JavaVersionOutputParserTests
{
    private const string ModernOutput = """
        Property settings:
            file.encoding = UTF-8
            java.home = D:\path\java\JDK25
            java.library.path = D:\path\java\JDK25\bin
                C:\Windows\system32
            java.runtime.version = 25.0.5+8-LTS
            java.vendor = Azul Systems, Inc.
            java.version = 25.0.5
            java.version.date = 2026-10-20
            os.arch = amd64
            os.name = Windows 11
            path.separator = ;
        openjdk version "25.0.5" 2026-10-20 LTS
        OpenJDK Runtime Environment Zulu25.38+107-CA (build 25.0.5+8-LTS)
        OpenJDK 64-Bit Server VM Zulu25.38+107-CA (build 25.0.5+8-LTS, mixed mode, sharing)
        """;

    private const string LegacyOutput = """
        Property settings:
            java.vendor = Oracle Corporation
            java.version = 1.8.0_402
            os.arch = x86
        java version "1.8.0_402"
        Java(TM) SE Runtime Environment (build 1.8.0_402-b06)
        Java HotSpot(TM) Client VM (build 25.402-b06, mixed mode)
        """;

    [Fact]
    public void Parse_ModernOutput_ExtractsVersionVendorAndArchitecture()
    {
        var runtime = JavaVersionOutputParser.Parse(ModernOutput, "/opt/jdk25/bin/java");

        Assert.NotNull(runtime);
        Assert.Equal("25.0.5", runtime.Version);
        Assert.Equal(25, runtime.MajorVersion);
        Assert.Equal("x64", runtime.Architecture);
        Assert.Equal("Azul Systems, Inc.", runtime.Vendor);
        Assert.True(runtime.Is64Bit);
        Assert.Equal(Path.GetFullPath("/opt/jdk25/bin/java"), runtime.ExecutablePath);
    }

    [Fact]
    public void Parse_LegacyOutput_MapsJava8AndX86()
    {
        var runtime = JavaVersionOutputParser.Parse(LegacyOutput, "/opt/jdk8/bin/java");

        Assert.NotNull(runtime);
        Assert.Equal("1.8.0_402", runtime.Version);
        Assert.Equal(8, runtime.MajorVersion);
        Assert.Equal("x86", runtime.Architecture);
        Assert.Equal("Oracle Corporation", runtime.Vendor);
        Assert.False(runtime.Is64Bit);
    }

    [Fact]
    public void Parse_BannerOnlyOutput_FallsBackToBannerAndHostArchitecture()
    {
        const string output = "openjdk version \"17.0.8\" 2023-07-18 LTS\nOpenJDK Runtime Environment (build 17.0.8+7)";

        var runtime = JavaVersionOutputParser.Parse(output, "java");

        Assert.NotNull(runtime);
        Assert.Equal("17.0.8", runtime.Version);
        Assert.Equal(17, runtime.MajorVersion);
        Assert.Null(runtime.Vendor);
        Assert.NotEqual("unknown", runtime.Architecture);
    }

    [Fact]
    public void Parse_JavaVersionProperty_TakesPrecedenceOverBanner()
    {
        const string output = "java.version = 21.0.2\nos.arch = aarch64\nopenjdk version \"17.0.8\"";

        var runtime = JavaVersionOutputParser.Parse(output, "/opt/jdk21/bin/java");

        Assert.NotNull(runtime);
        Assert.Equal(21, runtime.MajorVersion);
        Assert.Equal("21.0.2", runtime.Version);
        Assert.Equal("arm64", runtime.Architecture);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("some random output without a version")]
    [InlineData("java.version = not-a-version")]
    public void Parse_InvalidOutput_ReturnsNull(string? output)
    {
        Assert.Null(JavaVersionOutputParser.Parse(output, "/opt/java/bin/java"));
    }

    [Theory]
    [InlineData("1.8.0_402", 8)]
    [InlineData("1.7.0", 7)]
    [InlineData("11.0.2+9", 11)]
    [InlineData("17.0.10", 17)]
    [InlineData("21", 21)]
    [InlineData("25.0.5", 25)]
    [InlineData("\"25.0.5\"", 25)]
    [InlineData("invalid", 0)]
    [InlineData("", 0)]
    public void ParseMajorVersion_HandlesJavaVersionFormats(string version, int expectedMajor)
    {
        Assert.Equal(expectedMajor, JavaVersionOutputParser.ParseMajorVersion(version));
    }

    [Theory]
    [InlineData("amd64", "x64")]
    [InlineData("x86_64", "x64")]
    [InlineData("x64", "x64")]
    [InlineData("x86", "x86")]
    [InlineData("i386", "x86")]
    [InlineData("i686", "x86")]
    [InlineData("aarch64", "arm64")]
    [InlineData("arm64", "arm64")]
    [InlineData("sparc", null)]
    [InlineData(null, null)]
    public void NormalizeArchitecture_MapsKnownValues(string? osArch, string? expected)
    {
        Assert.Equal(expected, JavaVersionOutputParser.NormalizeArchitecture(osArch));
    }

    [Fact]
    public void MapArchitecture_CoversCurrentHostArchitecture()
    {
        var mapped = JavaVersionOutputParser.MapArchitecture(RuntimeInformation.OSArchitecture);

        Assert.False(string.IsNullOrWhiteSpace(mapped));
    }
}
