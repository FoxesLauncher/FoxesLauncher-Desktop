using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>设置页与首页按版本启动设置共用的“垃圾回收器（GC）”下拉框选项。</summary>
public sealed record GcModeOption(GameGcMode Mode, string Label, string Description)
{
    // 让 ComboBox 的 UI Automation 名称显示友好的中文标签。
    public override string ToString() => Label;

    public static IReadOnlyList<GcModeOption> CreateDefaults() =>
    [
        new(
            GameGcMode.G1,
            "G1GC（推荐）",
            "默认选择；吞吐与停顿较均衡，也是启动器此前一直使用的选项。"),
        new(
            GameGcMode.Zgc,
            "ZGC（低延迟）",
            "追求更低的停顿；需要 JDK 17 及以上（Java 21 可用），通常会占用更多内存。"),
        new(
            GameGcMode.Parallel,
            "ParallelGC（吞吐优先）",
            "适合更看重吞吐的场景；旧版 Java 兼容性较好。"),
        new(
            GameGcMode.Serial,
            "SerialGC（小内存/调试）",
            "单线程回收，适合很小内存或调试；现代客户端一般不建议。"),
        new(
            GameGcMode.JvmDefault,
            "不指定（由 JVM 决定）",
            "不额外传递 GC 参数，交给 JVM 默认策略（Java 21 默认通常是 G1）。")
    ];
}
