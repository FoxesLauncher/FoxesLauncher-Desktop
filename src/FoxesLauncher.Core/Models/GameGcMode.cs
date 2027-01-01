namespace FoxesLauncher.Core.Models;

/// <summary>启动游戏时使用的垃圾回收器偏好。</summary>
public enum GameGcMode
{
    /// <summary>G1GC；默认值，适合大多数场景。</summary>
    G1,

    /// <summary>ZGC；低延迟，需要较新的 JDK。</summary>
    Zgc,

    /// <summary>ParallelGC；吞吐优先。</summary>
    Parallel,

    /// <summary>SerialGC；小内存或调试场景。</summary>
    Serial,

    /// <summary>不额外指定 GC 参数，交由 JVM 决定。</summary>
    JvmDefault
}
