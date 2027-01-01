namespace FoxesLauncher.Core.Models;

/// <summary>
/// 已探测到的 Java 运行时。
/// </summary>
public sealed record JavaRuntime
{
    /// <summary>java / java.exe 的完整路径。</summary>
    public required string ExecutablePath { get; init; }

    /// <summary>完整版本号字符串，例如 21.0.5。</summary>
    public required string Version { get; init; }

    /// <summary>Java 主版本，例如 8、17、21。</summary>
    public required int MajorVersion { get; init; }

    /// <summary>规范化后的架构标识：x64、x86 或 arm64。</summary>
    public required string Architecture { get; init; }

    /// <summary>发行商名称，例如 Eclipse Adoptium。</summary>
    public string? Vendor { get; init; }

    /// <summary>是否为 64 位运行时。</summary>
    public bool Is64Bit => Architecture is "x64" or "arm64";

    /// <summary>面向界面的简短显示名。</summary>
    public string DisplayName
    {
        get
        {
            var vendor = string.IsNullOrWhiteSpace(Vendor) ? "Java" : Vendor;
            return $"{vendor} {Version} ({Architecture})";
        }
    }
}
