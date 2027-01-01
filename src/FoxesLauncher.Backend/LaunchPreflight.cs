using FoxesLauncher.Core.Security;
using FoxesLauncher.Core.Services;
using ProjBobcat.Class.Model;
using ProjBobcat.DefaultComponent.Launch;

namespace FoxesLauncher.Backend;

/// <summary>
/// 启动前检查结果。Errors 会阻断启动，Warnings 会作为启动日志提示但允许继续。
/// </summary>
internal sealed record PreflightReport(IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings)
{
    public bool CanLaunch => Errors.Count == 0;
}

/// <summary>
/// 在把版本交给 ProjBobcat 之前检查运行所需的关键文件，避免把缺客户端 jar / 运行库的版本交给 JVM
/// 后只得到难以定位的 JVM 参数错误。只做本地存在性检查，不下载任何内容。
/// </summary>
internal static class LaunchPreflight
{
    private const int MaxReportedMissingFiles = 5;

    public static PreflightReport Inspect(
        string root,
        VersionInfo versionInfo,
        DefaultVersionLocator locator,
        JavaRuntimeInfo javaRuntimeInfo,
        bool useVersionIsolation)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var duplicates = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        ResolvedGameVersion? resolved;
        try
        {
            resolved = locator.ResolveGame(versionInfo, NativeReplacementPolicy.Disabled, javaRuntimeInfo);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException or System.Text.Json.JsonException or NotSupportedException)
        {
            errors.Add("无法解析版本运行库：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300));
            return new PreflightReport(errors, warnings);
        }

        if (resolved is null)
        {
            errors.Add("无法解析版本运行库：版本信息不完整或继承链损坏。");
            return new PreflightReport(errors, warnings);
        }

        // 客户端 jar 始终在根版本目录下（继承版本的子版本没有独立 jar）。
        var rootVersionId = string.IsNullOrWhiteSpace(resolved.RootVersion) ? resolved.DirName : resolved.RootVersion;
        var jarRelativePath = Path.Combine("versions", rootVersionId, rootVersionId + ".jar");
        if (!File.Exists(Path.Combine(root, jarRelativePath)))
            errors.Add($"缺少客户端 jar：{jarRelativePath}");

        var libraryRoot = Path.Combine(root, "libraries");
        var missingFiles = new List<string>();

        foreach (var library in resolved.Libraries)
        {
            if (string.IsNullOrWhiteSpace(library.Path))
            {
                errors.Add($"运行库路径未解析：{library.Name ?? "未知运行库"}");
                continue;
            }

            var fullPath = ResolveUnder(libraryRoot, library.Path);
            if (fullPath is null)
            {
                errors.Add($"运行库路径无效：{library.Path}");
                continue;
            }

            if (duplicates.Add(fullPath) && !File.Exists(fullPath))
                missingFiles.Add(library.Path);
        }

        foreach (var native in resolved.Natives)
        {
            var relativePath = native.FileInfo?.Path;
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                errors.Add($"本地库路径未解析：{native.FileInfo?.Name ?? "未知本地库"}");
                continue;
            }

            var fullPath = ResolveUnder(libraryRoot, relativePath);
            if (fullPath is null)
            {
                errors.Add($"本地库路径无效：{relativePath}");
                continue;
            }

            if (duplicates.Add(fullPath) && !File.Exists(fullPath))
                missingFiles.Add(relativePath);
        }

        if (missingFiles.Count > 0)
        {
            errors.AddRange(missingFiles.Take(MaxReportedMissingFiles).Select(path => $"缺少运行库/本地库：{path}"));
            if (missingFiles.Count > MaxReportedMissingFiles)
                errors.Add($"另有 {missingFiles.Count - MaxReportedMissingFiles} 个运行库/本地库文件缺失。");
        }

        // 资源索引缺失不直接阻断（游戏可能仍能启动），但需要提示用户资源不完整。
        var assetIndexId = resolved.AssetInfo?.Id ?? versionInfo.Assets ?? versionInfo.Id;
        if (!string.IsNullOrWhiteSpace(assetIndexId))
        {
            var assetIndexRelativePath = Path.Combine("assets", "indexes", assetIndexId + ".json");
            if (!File.Exists(Path.Combine(root, assetIndexRelativePath)))
                warnings.Add($"未找到资源索引 {assetIndexRelativePath}，游戏可能缺少贴图/声音等资源。");
        }

        var versionDirectory = Path.Combine(root, "versions", versionInfo.DirName);
        if (!useVersionIsolation && VersionIsolationPolicy.HasInstanceData(versionDirectory))
        {
            warnings.Add(
                $"版本目录 versions{Path.DirectorySeparatorChar}{versionInfo.DirName} 含 mods、config、saves 等实例数据，" +
                "但当前以共享 .minecraft 目录启动，这些实例内容不会被加载。请在设置中把版本隔离切换为“自动”或“始终隔离”。");
        }

        if (useVersionIsolation && !HasJarFiles(Path.Combine(versionDirectory, "mods")) && HasJarFiles(Path.Combine(root, "mods")))
        {
            warnings.Add(
                "已启用版本隔离，但 mod 位于共享根目录 .minecraft/mods，而版本目录没有 mods；本次启动不会加载根目录的 mod。");
        }

        return new PreflightReport(errors, warnings);
    }

    private static string? ResolveUnder(string baseDirectory, string relativePath)
    {
        try
        {
            var root = Path.GetFullPath(baseDirectory);
            var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
            var rootWithSeparator = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

            return fullPath.StartsWith(rootWithSeparator, comparison) ? fullPath : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static bool HasJarFiles(string directory)
    {
        try
        {
            return Directory.Exists(directory) &&
                   Directory.EnumerateFiles(directory, "*.jar", SearchOption.TopDirectoryOnly).Any();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
