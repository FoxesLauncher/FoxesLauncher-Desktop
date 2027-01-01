using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Backend;

/// <summary>
/// 纯函数形式的下载地址解析：官方源直接使用原始 URL；BMCLAPI 源优先使用镜像地址，并保留官方地址作为回退。
/// </summary>
internal static class DownloadUrlResolver
{
    public const string BmclapiRoot = "https://bmclapi2.bangbang93.com";
    public const string OfficialManifestUrl = "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";

    private static readonly (string OfficialPrefix, string MirrorPrefix)[] MirrorPrefixes =
    [
        ("https://libraries.minecraft.net/", BmclapiRoot + "/maven/"),
        ("https://maven.fabricmc.net/", BmclapiRoot + "/maven/"),
        ("https://maven.minecraftforge.net/", BmclapiRoot + "/maven/"),
        ("https://files.minecraftforge.net/maven/", BmclapiRoot + "/maven/"),
        ("https://maven.quiltmc.org/repository/release/", BmclapiRoot + "/maven/"),
        ("https://resources.download.minecraft.net/", BmclapiRoot + "/assets/"),
        ("https://piston-meta.mojang.com/", BmclapiRoot + "/"),
        ("https://launchermeta.mojang.com/", BmclapiRoot + "/"),
        ("https://launcher.mojang.com/", BmclapiRoot + "/")
    ];

    public static string ManifestUrl(DownloadSource source) => source == DownloadSource.Bmclapi
        ? BmclapiRoot + "/mc/game/version_manifest_v2.json"
        : OfficialManifestUrl;

    public static string VersionJsonUrl(DownloadSource source, string officialUrl, string versionId) =>
        source == DownloadSource.Bmclapi
            ? $"{BmclapiRoot}/version/{Uri.EscapeDataString(versionId)}/json"
            : officialUrl;

    public static IReadOnlyList<string> ForClient(DownloadSource source, string? officialUrl, string rootVersionId)
    {
        var urls = new List<string>();
        if (source == DownloadSource.Bmclapi)
            urls.Add($"{BmclapiRoot}/version/{Uri.EscapeDataString(rootVersionId)}/client");

        AddOfficial(urls, officialUrl);
        return urls;
    }

    public static IReadOnlyList<string> ForAssetIndex(DownloadSource source, string? officialUrl, string? sha1, string id)
    {
        var official = NormalizeHttpUrl(officialUrl);
        if (official is null && !string.IsNullOrWhiteSpace(sha1))
            official = $"https://piston-meta.mojang.com/v1/packages/{sha1}/{id}.json";

        var urls = new List<string>();
        if (official is not null && source == DownloadSource.Bmclapi)
            AddDistinct(urls, ToMirror(official));

        AddOfficial(urls, official);
        return urls;
    }

    public static IReadOnlyList<string> ForAsset(DownloadSource source, string hash)
    {
        var prefix = hash[..2];
        var official = $"https://resources.download.minecraft.net/{prefix}/{hash}";
        var urls = new List<string>();
        if (source == DownloadSource.Bmclapi)
            urls.Add($"{BmclapiRoot}/assets/{prefix}/{hash}");

        urls.Add(official);
        return urls;
    }

    public static IReadOnlyList<string> ForLibrary(DownloadSource source, string? url, string? name)
    {
        var official = NormalizeHttpUrl(url) ?? BuildMavenUrl(name);
        if (official is null)
            return [];

        var urls = new List<string>();
        if (source == DownloadSource.Bmclapi)
            AddDistinct(urls, ToMirror(official));

        AddOfficial(urls, official);
        return urls;
    }

    /// <summary>把官方下载地址改写为 BMCLAPI 镜像地址；无法识别时返回 null。</summary>
    public static string? ToMirror(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        foreach (var (officialPrefix, mirrorPrefix) in MirrorPrefixes)
        {
            if (url.StartsWith(officialPrefix, StringComparison.OrdinalIgnoreCase))
                return mirrorPrefix + url[officialPrefix.Length..];
        }

        return null;
    }

    /// <summary>按 Maven 坐标生成相对路径，例如 group:artifact:version:classifier@ext。</summary>
    public static string? MavenPathFromName(string? coordinate)
    {
        if (string.IsNullOrWhiteSpace(coordinate))
            return null;

        var name = coordinate.Trim();
        var extension = "jar";
        var at = name.LastIndexOf('@');
        if (at >= 0)
        {
            extension = name[(at + 1)..];
            name = name[..at];
        }

        var parts = name.Split(':');
        if (parts.Length < 3 || parts.Take(3).Any(string.IsNullOrWhiteSpace) || string.IsNullOrWhiteSpace(extension))
            return null;

        var group = parts[0];
        var artifact = parts[1];
        var version = parts[2];
        var classifier = parts.Length > 3 && !string.IsNullOrWhiteSpace(parts[3]) ? "-" + parts[3] : string.Empty;
        return $"{group.Replace('.', '/')}/{artifact}/{version}/{artifact}-{version}{classifier}.{extension}";
    }

    private static string? BuildMavenUrl(string? coordinate)
    {
        var path = MavenPathFromName(coordinate);
        if (path is null)
            return null;

        var baseUrl = coordinate!.StartsWith("net.minecraftforge:", StringComparison.OrdinalIgnoreCase)
            ? "https://maven.minecraftforge.net/"
            : coordinate.StartsWith("net.fabricmc:", StringComparison.OrdinalIgnoreCase)
                ? "https://maven.fabricmc.net/"
                : coordinate.StartsWith("org.quiltmc:", StringComparison.OrdinalIgnoreCase)
                    ? "https://maven.quiltmc.org/repository/release/"
                    : "https://libraries.minecraft.net/";

        return baseUrl + path;
    }

    private static string? NormalizeHttpUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        var trimmed = url.Trim();
        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? trimmed
            : null;
    }

    private static void AddOfficial(List<string> urls, string? url)
    {
        var normalized = NormalizeHttpUrl(url);
        if (normalized is not null)
            AddDistinct(urls, normalized);
    }

    private static void AddDistinct(List<string> urls, string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;

        if (!urls.Contains(url, StringComparer.OrdinalIgnoreCase))
            urls.Add(url);
    }
}
