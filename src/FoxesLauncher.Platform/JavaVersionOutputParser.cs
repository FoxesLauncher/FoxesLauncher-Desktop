using System.Globalization;
using System.Runtime.InteropServices;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Platform;

/// <summary>
/// 解析 <c>java -XshowSettings:properties -version</c> 的输出。独立成纯函数以便进行单元测试。
/// </summary>
internal static class JavaVersionOutputParser
{
    public static JavaRuntime? Parse(string? output, string executablePath)
    {
        if (string.IsNullOrWhiteSpace(output))
            return null;

        var properties = ParseProperties(output);
        var version = GetProperty(properties, "java.version") ?? ParseVersionFromBanner(output);

        if (string.IsNullOrWhiteSpace(version))
            return null;

        var major = ParseMajorVersion(version);
        if (major <= 0)
            return null;

        var architecture = NormalizeArchitecture(GetProperty(properties, "os.arch"))
                           ?? MapArchitecture(RuntimeInformation.OSArchitecture);
        var vendor = GetProperty(properties, "java.vendor") ?? GetProperty(properties, "java.vm.vendor");

        return new JavaRuntime
        {
            ExecutablePath = Path.GetFullPath(executablePath),
            Version = version.Trim(),
            MajorVersion = major,
            Architecture = architecture,
            Vendor = string.IsNullOrWhiteSpace(vendor) ? null : vendor.Trim()
        };
    }

    internal static int ParseMajorVersion(string version)
    {
        var value = version.Trim().Trim('"');
        if (value.Length == 0)
            return 0;

        var parts = value.Split('.', '_', '-', '+');
        if (parts.Length == 0 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first))
            return 0;

        // Java 8 及更早版本使用 1.8.0_402 这类格式。
        if (first == 1 && parts.Length > 1)
            return int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var second) ? second : 0;

        return first;
    }

    internal static string? NormalizeArchitecture(string? osArch)
    {
        if (string.IsNullOrWhiteSpace(osArch))
            return null;

        return osArch.Trim().ToLowerInvariant() switch
        {
            "amd64" or "x86_64" or "x64" => "x64",
            "x86" or "i386" or "i486" or "i586" or "i686" => "x86",
            "aarch64" or "arm64" => "arm64",
            _ => null
        };
    }

    internal static string MapArchitecture(Architecture architecture) => architecture switch
    {
        Architecture.X64 => "x64",
        Architecture.X86 => "x86",
        Architecture.Arm64 => "arm64",
        Architecture.Arm => "arm",
        _ => "unknown"
    };

    private static Dictionary<string, string> ParseProperties(string output)
    {
        var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            var separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0)
                continue;

            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 1)..].Trim();

            if (key.Contains(' ') || value.Length == 0)
                continue;

            properties[key] = value;
        }

        return properties;
    }

    private static string? GetProperty(Dictionary<string, string> properties, string key) =>
        properties.TryGetValue(key, out var value) ? value : null;

    private static string? ParseVersionFromBanner(string output)
    {
        // openjdk version "25.0.5" 2026-10-20 LTS
        // java version "1.8.0_402"
        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (!line.Contains("version", StringComparison.OrdinalIgnoreCase))
                continue;

            var firstQuote = line.IndexOf('"');
            if (firstQuote < 0)
                continue;

            var secondQuote = line.IndexOf('"', firstQuote + 1);
            if (secondQuote <= firstQuote + 1)
                continue;

            return line[(firstQuote + 1)..secondQuote];
        }

        return null;
    }
}
