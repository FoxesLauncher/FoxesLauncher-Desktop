using FoxesLauncher.Core.Models;
using ProjBobcat.Class.Model;
using ProjBobcat.Interface;

namespace FoxesLauncher.Backend;

/// <summary>
/// 将 ProjBobcat 的版本模型映射为 Core 层与 UI 无关的领域模型。
/// </summary>
internal static class ProjBobcatGameVersionMapper
{
    public static GameVersion Map(IVersionInfo versionInfo) => versionInfo switch
    {
        BrokenVersionInfo broken => MapBroken(broken),
        VersionInfo version => MapVersion(version),
        _ => new GameVersion
        {
            Id = versionInfo.DirName,
            Name = string.IsNullOrWhiteSpace(versionInfo.Name) ? versionInfo.DirName : versionInfo.Name,
            MinecraftVersion = versionInfo.DirName,
            Loader = DetectLoader(versionInfo.DirName),
            IsBroken = true,
            BrokenReason = "ProjBobcat 返回了未知的版本信息类型"
        }
    };

    private static GameVersion MapVersion(VersionInfo version)
    {
        var id = version.DirName;
        var requiredJava = version.JavaVersion?.MajorVersion;

        return new GameVersion
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(version.Name) ? id : version.Name,
            MinecraftVersion = string.IsNullOrWhiteSpace(version.GameBaseVersion) ? id : version.GameBaseVersion,
            Loader = DetectLoader(
                version.DirName,
                version.InheritsFrom,
                version.RawVersion?.MainClass,
                version.RawVersion?.Libraries?.Select(library => library.Name)),
            RequiredJavaMajor = requiredJava is > 0 ? requiredJava : null,
            IsBroken = false
        };
    }

    private static GameVersion MapBroken(BrokenVersionInfo broken)
    {
        var id = broken.DirName;

        return new GameVersion
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(broken.Name) ? id : broken.Name,
            MinecraftVersion = id,
            Loader = DetectLoader(id),
            IsBroken = true,
            BrokenReason = FormatBrokenReason(broken.BrokenReason)
        };
    }

    /// <summary>
    /// 识别加载器类型：既检查版本目录名/继承来源，也检查 mainClass 与 libraries。
    /// 自包含实例（例如名为 EndlessMC 的 Fabric 整合包）不含 fabric/forge 字样时，必须依赖后两者识别。
    /// </summary>
    internal static GameLoaderKind DetectLoader(
        string? versionId,
        string? inheritsFrom = null,
        string? mainClass = null,
        IEnumerable<string?>? libraryNames = null)
    {
        var hints = new List<string?> { versionId, inheritsFrom, mainClass };
        if (libraryNames is not null)
            hints.AddRange(libraryNames);

        // NeoForge 必须先于 Forge，Quilt 必须先于 Fabric（Quilt 实例可能同时带 Fabric API 库）。
        var text = string.Join(' ', hints.Where(hint => !string.IsNullOrWhiteSpace(hint))).ToLowerInvariant();

        if (text.Contains("neoforge", StringComparison.Ordinal))
            return GameLoaderKind.NeoForge;
        if (text.Contains("forge", StringComparison.Ordinal))
            return GameLoaderKind.Forge;
        if (text.Contains("quilt", StringComparison.Ordinal))
            return GameLoaderKind.Quilt;
        if (text.Contains("fabric", StringComparison.Ordinal))
            return GameLoaderKind.Fabric;
        if (text.Contains("optifine", StringComparison.Ordinal))
            return GameLoaderKind.OptiFine;
        if (text.Contains("liteloader", StringComparison.Ordinal))
            return GameLoaderKind.LiteLoader;

        return GameLoaderKind.Vanilla;
    }

    internal static string FormatBrokenReason(GameBrokenReason reason)
    {
        var reasons = new List<string>();

        if (reason.HasFlag(GameBrokenReason.GamePathNotFound))
            reasons.Add("版本目录不存在");
        if (reason.HasFlag(GameBrokenReason.LackGameJson))
            reasons.Add("缺少版本 JSON");
        if (reason.HasFlag(GameBrokenReason.NoCandidateJsonFound))
            reasons.Add("未找到可用的版本 JSON");
        if (reason.HasFlag(GameBrokenReason.GameJsonCorrupted))
            reasons.Add("版本 JSON 无法解析");
        if (reason.HasFlag(GameBrokenReason.CycleDepDetected))
            reasons.Add("版本继承存在循环依赖");
        // ParentVersionNotFound 的枚举值是 0，不能用 HasFlag 判断（HasFlag(0) 恒为 true）。
        // ProjBobcat 在父版本缺失时会额外设置 Parent 标志位。
        if (reason.HasFlag(GameBrokenReason.Parent))
            reasons.Add("继承的父版本缺失或损坏");

        return reasons.Count == 0 ? "未知原因" : string.Join("、", reasons);
    }
}
