namespace FoxesLauncher.Core.Models;

/// <summary>
/// 安装/补全请求的前置校验。版本 ID 会被用作目录名，必须拒绝路径分隔符、越级与文件名非法字符。
/// </summary>
public static class InstallRequestValidator
{
    private static readonly char[] InvalidVersionIdChars = ['/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    public static IReadOnlyList<string> Validate(InstallVersionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ValidateCore(request.GameDirectory, request.VersionId, request.DownloadSource);
    }

    public static IReadOnlyList<string> Validate(CompleteResourcesRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ValidateCore(request.GameDirectory, request.VersionId, request.DownloadSource);
    }

    public static IReadOnlyList<string> Validate(LoaderInstallRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = new List<string>();

        if (!IsSafeVersionId(request.MinecraftVersion))
            errors.Add("Minecraft 版本 ID 包含无效字符。");

        if (!IsSafeVersionId(request.LoaderVersion))
            errors.Add("加载器版本包含无效字符。");

        if (request.Loader is not (GameLoaderKind.Fabric or GameLoaderKind.Quilt or GameLoaderKind.Forge or GameLoaderKind.NeoForge))
            errors.Add("当前只支持安装 Fabric、Quilt、Forge 或 NeoForge 加载器。");

        if (request.Loader is GameLoaderKind.Forge or GameLoaderKind.NeoForge &&
            !string.IsNullOrWhiteSpace(request.VersionId) &&
            !string.Equals(request.VersionId.Trim(), request.DefaultVersionId, StringComparison.OrdinalIgnoreCase))
        {
            var loaderName = request.Loader == GameLoaderKind.Forge ? "Forge" : "NeoForge";
            errors.Add($"{loaderName} 官方安装器使用固定的版本名“{request.DefaultVersionId}”，不能自定义版本 ID。");
        }

        if (!IsSafeVersionId(request.ResolveVersionId()))
            errors.Add("版本 ID 包含无效字符。");

        if (string.IsNullOrWhiteSpace(request.GameDirectory) || !Path.IsPathFullyQualified(request.GameDirectory))
            errors.Add("游戏目录必须是绝对路径。");

        if (!Enum.IsDefined(request.DownloadSource))
            errors.Add("不支持的下载源。");

        return errors;
    }

    /// <summary>版本 ID 是否可安全用作 versions/ 下的目录名。</summary>
    public static bool IsSafeVersionId(string? versionId)
    {
        if (string.IsNullOrWhiteSpace(versionId))
            return false;

        if (versionId.Length > 128)
            return false;

        if (versionId is "." or "..")
            return false;

        if (versionId.Trim().Length != versionId.Length)
            return false;

        if (versionId.IndexOfAny(InvalidVersionIdChars) >= 0)
            return false;

        return !versionId.Any(char.IsControl);
    }

    private static List<string> ValidateCore(string gameDirectory, string versionId, DownloadSource source)
    {
        var errors = new List<string>();

        if (!IsSafeVersionId(versionId))
            errors.Add("版本 ID 包含无效字符。");

        if (string.IsNullOrWhiteSpace(gameDirectory) || !Path.IsPathFullyQualified(gameDirectory))
            errors.Add("游戏目录必须是绝对路径。");

        if (!Enum.IsDefined(source))
            errors.Add("不支持的下载源。");

        return errors;
    }
}
