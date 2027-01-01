using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FoxesLauncher.Core.Security;

namespace FoxesLauncher.Backend;

/// <summary>Forge 与 NeoForge 官方安装器共用的游戏目录前置条件：launcher_profiles.json 保障与原版版本 JSON 校验。</summary>
internal static class LoaderInstallerSupport
{
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    /// <summary>
    /// 官方安装器要求游戏目录中存在合法的 launcher_profiles.json（含 profiles 对象）。
    /// 缺失时写入最小有效档案；文件损坏时返回错误，不覆盖用户档案。
    /// </summary>
    public static string? EnsureLauncherProfiles(string root, string minecraftVersion, string loaderName)
    {
        var path = Path.Combine(root, "launcher_profiles.json");
        if (File.Exists(path))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                if (document.RootElement.ValueKind != JsonValueKind.Object ||
                    !document.RootElement.TryGetProperty("profiles", out var profiles) ||
                    profiles.ValueKind != JsonValueKind.Object)
                {
                    return $"launcher_profiles.json 格式不正确（缺少 profiles 对象），无法运行 {loaderName} 安装器。请先修复该文件（或备份后删除）再重试。";
                }

                return null;
            }
            catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
            {
                return $"launcher_profiles.json 无法解析，无法运行 {loaderName} 安装器。请先修复该文件（或备份后删除）再重试。";
            }
        }

        // 官方安装器要求游戏目录中存在 launcher profile；缺失时创建一个最小有效档案。
        try
        {
            var profile = new JsonObject
            {
                ["name"] = minecraftVersion,
                ["type"] = "custom",
                ["lastVersionId"] = minecraftVersion,
                ["gameDir"] = root
            };
            var document = new JsonObject
            {
                ["profiles"] = new JsonObject { [minecraftVersion] = profile },
                ["selectedProfile"] = minecraftVersion,
                ["clientToken"] = "f0e5a0d1-7c3b-4a5e-9d2f-1b6c8e4a2d70",
                ["launcherVersion"] = new JsonObject { ["name"] = "2.1.3", ["format"] = 21 }
            };

            WriteTextAtomic(path, document.ToJsonString(IndentedJson));
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return "无法创建 launcher_profiles.json：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200);
        }
    }

    /// <summary>校验原版父版本 JSON（mainClass、id 与目录名一致），并读取 javaVersion.majorVersion。</summary>
    public static string? ValidateBaseVersion(
        string parentJsonPath,
        string minecraftVersion,
        string loaderName,
        out int? requiredJavaMajor)
    {
        requiredJavaMajor = null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(parentJsonPath));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return $"Minecraft {minecraftVersion} 的版本 JSON 格式不正确，无法安装 {loaderName}。";

            if (!TryGetString(root, "mainClass", out var mainClass) || string.IsNullOrWhiteSpace(mainClass))
                return $"Minecraft {minecraftVersion} 的版本 JSON 缺少 mainClass，无法安装 {loaderName}。";

            if (!TryGetString(root, "id", out var id) ||
                !string.Equals(id, minecraftVersion, StringComparison.OrdinalIgnoreCase))
            {
                return $"Minecraft {minecraftVersion} 的版本 JSON 的 id 与目录名不一致，无法安装 {loaderName}（请使用标准原版版本目录）。";
            }

            if (root.TryGetProperty("javaVersion", out var javaVersion) &&
                javaVersion.ValueKind == JsonValueKind.Object &&
                javaVersion.TryGetProperty("majorVersion", out var majorElement) &&
                majorElement.ValueKind == JsonValueKind.Number &&
                majorElement.TryGetInt32(out var major) &&
                major > 0)
            {
                requiredJavaMajor = major;
            }

            return null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return "无法读取 Minecraft " + minecraftVersion + " 的版本 JSON：" +
                   SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200);
        }
    }

    public static bool TryGetString(JsonElement element, string name, out string? value)
    {
        if (element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String)
        {
            value = property.GetString();
            return true;
        }

        value = null;
        return false;
    }

    private static void WriteTextAtomic(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tempPath = path + ".foxes-tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(tempPath, content, new UTF8Encoding(false));
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // 临时文件清理失败不影响主流程。
            }
        }
    }
}
