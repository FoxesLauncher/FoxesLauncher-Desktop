using FoxesLauncher.Core.Models;
using ProjBobcat.Class.Model;

namespace FoxesLauncher.Backend.Tests;

public sealed class ProjBobcatGameVersionMapperTests
{
    [Theory]
    [InlineData("1.20.1", null, GameLoaderKind.Vanilla)]
    [InlineData("1.20.1-forge-47.2.0", null, GameLoaderKind.Forge)]
    [InlineData("1.21.1-neoforge-21.1.0", null, GameLoaderKind.NeoForge)]
    [InlineData("custom-pack", "1.20.1-forge-47.2.0", GameLoaderKind.Forge)]
    [InlineData("1.20.1-fabric-0.16.9", null, GameLoaderKind.Fabric)]
    [InlineData("1.20.1-quilt-0.26.0", null, GameLoaderKind.Quilt)]
    [InlineData("1.20.1-OptiFine_HD_U_I6", null, GameLoaderKind.OptiFine)]
    [InlineData("1.12.2-LiteLoader-1.12.2", null, GameLoaderKind.LiteLoader)]
    [InlineData("1.20.1-custom", null, GameLoaderKind.Vanilla)]
    public void DetectLoader_RecognizesKnownLoaders(string versionId, string? inheritsFrom, GameLoaderKind expected)
    {
        Assert.Equal(expected, ProjBobcatGameVersionMapper.DetectLoader(versionId, inheritsFrom));
    }

    [Fact]
    public void DetectLoader_NeoForgeWinsOverForgeSubstring()
    {
        Assert.Equal(
            GameLoaderKind.NeoForge,
            ProjBobcatGameVersionMapper.DetectLoader("1.21.1-neoforge-21.1.0"));
    }

    [Fact]
    public void DetectLoader_SelfContainedFabricInstance_UsesMainClassAndLibraries()
    {
        var loader = ProjBobcatGameVersionMapper.DetectLoader(
            "EndlessMC",
            inheritsFrom: null,
            mainClass: "net.fabricmc.loader.impl.launch.knot.KnotClient",
            libraryNames: ["net.fabricmc:fabric-loader:0.20.1", "net.fabricmc:intermediary:1.21.8"]);

        Assert.Equal(GameLoaderKind.Fabric, loader);
    }

    [Fact]
    public void DetectLoader_SelfContainedForgeInstance_UsesMainClassAndLibraries()
    {
        var loader = ProjBobcatGameVersionMapper.DetectLoader(
            "MyPack",
            inheritsFrom: null,
            mainClass: "cpw.mods.bootstraplauncher.BootstrapLauncher",
            libraryNames: ["net.minecraftforge:forge:1.20.1-47.2.0", "cpw.mods:bootstraplauncher:2.0.2"]);

        Assert.Equal(GameLoaderKind.Forge, loader);
    }

    [Fact]
    public void DetectLoader_QuiltInstanceWithFabricApiDependency_IsQuilt()
    {
        var loader = ProjBobcatGameVersionMapper.DetectLoader(
            "MyQuiltPack",
            inheritsFrom: null,
            mainClass: "org.quiltmc.loader.impl.launch.knot.KnotClient",
            libraryNames: ["org.quiltmc:quilt-loader:0.26.0", "net.fabricmc.fabric-api:fabric-api:0.100.0"]);

        Assert.Equal(GameLoaderKind.Quilt, loader);
    }

    [Fact]
    public void FormatBrokenReason_DoesNotReportParentForSimpleMissingJson()
    {
        var reason = ProjBobcatGameVersionMapper.FormatBrokenReason(GameBrokenReason.LackGameJson);

        Assert.Equal("缺少版本 JSON", reason);
    }

    [Fact]
    public void FormatBrokenReason_CombinesParentAndChildProblems()
    {
        var reason = ProjBobcatGameVersionMapper.FormatBrokenReason(
            GameBrokenReason.Parent | GameBrokenReason.GameJsonCorrupted);

        Assert.Contains("版本 JSON 无法解析", reason, StringComparison.Ordinal);
        Assert.Contains("继承的父版本缺失或损坏", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void FormatBrokenReason_CycleDependency_IsReported()
    {
        var reason = ProjBobcatGameVersionMapper.FormatBrokenReason(GameBrokenReason.CycleDepDetected);

        Assert.Equal("版本继承存在循环依赖", reason);
    }

    [Fact]
    public void Map_BrokenVersion_UsesDirectoryNameAndReason()
    {
        var mapped = ProjBobcatGameVersionMapper.Map(new BrokenVersionInfo("broken")
        {
            BrokenReason = GameBrokenReason.LackGameJson
        });

        Assert.Equal("broken", mapped.Id);
        Assert.Equal("broken", mapped.Name);
        Assert.True(mapped.IsBroken);
        Assert.Equal("缺少版本 JSON", mapped.BrokenReason);
    }
}
