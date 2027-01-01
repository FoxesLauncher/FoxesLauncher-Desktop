using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>
/// 版本卡片与版本下拉框共用的展示模型。只读地包装 <see cref="GameVersion"/>，不修改领域模型。
/// </summary>
public sealed class VersionOptionViewModel
{
    public VersionOptionViewModel(GameVersion version)
    {
        Version = version;
    }

    public GameVersion Version { get; }

    public string Id => Version.Id;

    public string Name => Version.Name;

    public string LoaderLabel => VersionPresentation.LoaderLabel(Version.Loader);

    public bool IsBroken => Version.IsBroken;

    public bool IsVanilla => Version.Loader == GameLoaderKind.Vanilla;

    public string MinecraftLabel => IsBroken ? "Minecraft 版本未知" : $"Minecraft {Version.MinecraftVersion}";

    public string JavaLabel => IsBroken
        ? "无法启动"
        : Version.RequiredJavaMajor is int major
            ? $"需要 Java {major}"
            : "Java 自动匹配";

    public string IdLabel => $"ID · {Version.Id}";

    /// <summary>下拉框中的右侧标签；损坏版本明确标注，避免误选。</summary>
    public string ChoiceTag => IsBroken ? "已损坏" : LoaderLabel;

    public string BrokenReasonLabel => Version.BrokenReason ?? "版本文件缺失或损坏。";

    public string Headline => IsBroken ? $"{Name}（不可用）" : Name;

    // 下拉框的 UI Automation 名称应可读，而不是类型名。
    public override string ToString() => IsBroken ? $"{Name}（已损坏）" : $"{Name} · {ChoiceTag}";
}
