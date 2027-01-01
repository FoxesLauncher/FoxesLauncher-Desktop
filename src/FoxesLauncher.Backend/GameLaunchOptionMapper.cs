using FoxesLauncher.Core.Models;
using ProjBobcat.Class.Model;
using ProjBobcat.Class.Model.LauncherProfile;

namespace FoxesLauncher.Backend;

/// <summary>ProjBobcat <see cref="GameArguments"/> 中由本启动器决定的部分（不含 Java 与服务器/世界参数）。</summary>
public sealed record GameLaunchOptionValues(
    uint MinMemoryMb,
    uint MaxMemoryMb,
    GcType GcType,
    ResolutionModel? Resolution,
    IReadOnlyList<string> AdditionalJvmArguments,
    string? AdvanceArguments);

/// <summary>
/// 把 Core 的启动选项（内存、GC、窗口分辨率、全屏与额外 JVM 参数）映射为 ProjBobcat 参数值。
/// 独立成纯函数便于单元测试；实际参数拼装仍由 ProjBobcat 完成。
/// </summary>
public static class GameLaunchOptionMapper
{
    /// <summary>
    /// 全屏启动参数。ProjBobcat 2.1.2 的 <c>Resolution.FullScreen</c> 未被消费，
    /// 因此用 <c>GameArguments.AdvanceArguments</c> 把 --fullscreen 追加到游戏参数末尾。
    /// </summary>
    public const string FullscreenArgument = "--fullscreen";

    public static GameLaunchOptionValues Map(LaunchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // 全屏时不再传 --width/--height（由游戏使用显示器当前分辨率），避免两套窗口参数互相干扰。
        return new GameLaunchOptionValues(
            (uint)request.MinMemoryMb,
            (uint)request.MaxMemoryMb,
            MapGc(request.GcMode),
            request.LaunchFullscreen ? null : CreateResolution(request.WindowWidth, request.WindowHeight),
            LauncherRules.ParseAdditionalJvmArguments(request.AdditionalJvmArguments),
            request.LaunchFullscreen ? FullscreenArgument : null);
    }

    public static GcType MapGc(GameGcMode mode) => mode switch
    {
        GameGcMode.G1 => GcType.G1Gc,
        GameGcMode.Zgc => GcType.ZGc,
        GameGcMode.Parallel => GcType.ParallelGc,
        GameGcMode.Serial => GcType.SerialGc,
        GameGcMode.JvmDefault => GcType.Disable,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "不支持的 GC 选项。")
    };

    /// <summary>0×0 表示使用游戏默认窗口尺寸，返回 <see langword="null"/>。</summary>
    public static ResolutionModel? CreateResolution(int width, int height) =>
        width <= 0 || height <= 0
            ? null
            : new ResolutionModel
            {
                Width = (uint)width,
                Height = (uint)height,
                FullScreen = false
            };

    public static string DescribeGc(GameGcMode mode) => mode switch
    {
        GameGcMode.G1 => "G1",
        GameGcMode.Zgc => "ZGC",
        GameGcMode.Parallel => "Parallel",
        GameGcMode.Serial => "Serial",
        GameGcMode.JvmDefault => "JVM 默认",
        _ => "未知"
    };
}
