using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Services;

/// <summary>
/// 版本隔离决策。放在 Core 中，保证界面展示与启动后端使用同一套规则。
/// </summary>
public static class VersionIsolationPolicy
{
    // 只要版本目录里出现这些实例数据之一，就视为“独立实例”：Auto 模式下使用该版本目录启动。
    private static readonly string[] InstanceMarkers =
    [
        "mods",
        "config",
        "saves",
        "resourcepacks",
        "shaderpacks",
        "options.txt",
        "servers.dat",
        ".fabric",
        ".mixin.out"
    ];

    /// <summary>
    /// 解析最终是否启用版本隔离。<paramref name="versionDirectory"/> 应为 &lt;gameDir&gt;/versions/&lt;versionId&gt;。
    /// </summary>
    public static bool ShouldIsolate(VersionIsolationMode mode, string versionDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(versionDirectory);

        return mode switch
        {
            VersionIsolationMode.Always => true,
            VersionIsolationMode.Never => false,
            _ => HasInstanceData(versionDirectory)
        };
    }

    /// <summary>
    /// 版本目录中是否存在典型的实例数据（mods、config、saves 等）。
    /// </summary>
    public static bool HasInstanceData(string versionDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(versionDirectory);

        if (!Directory.Exists(versionDirectory))
            return false;

        foreach (var marker in InstanceMarkers)
        {
            var path = Path.Combine(versionDirectory, marker);
            if (Directory.Exists(path) || File.Exists(path))
                return true;
        }

        return false;
    }
}
