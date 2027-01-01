using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// 本地实例管理：统计/列出版本目录 mods 中的文件、启用禁用与删除单个 mod、删除版本目录。
/// 只操作所选游戏目录的 versions/&lt;versionId&gt;；不会跟随链接，也不会触碰其它版本或 launcher_profiles.json。
/// </summary>
public sealed class GameInstanceService : IGameInstanceService
{
    private readonly ILogger<GameInstanceService> _logger;

    public GameInstanceService(ILogger<GameInstanceService> logger)
    {
        _logger = logger;
    }

    public async Task<int> CountModsAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default)
    {
        if (!TryResolveVersionDirectory(gameDirectory, versionId, out var versionDirectory))
            return 0;

        return await Task.Run(
            () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var modsDirectory = Path.Combine(versionDirectory, "mods");
                    if (!Directory.Exists(modsDirectory))
                        return 0;

                    return Directory.EnumerateFiles(modsDirectory, "*.jar", SearchOption.TopDirectoryOnly).Count();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
                {
                    _logger.LogDebug("统计 mods 数量失败：{VersionDirectory}：{ErrorType}", versionDirectory, exception.GetType().Name);
                    return 0;
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ModFileInfo>> ListModsAsync(
        string gameDirectory,
        string versionId,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveVersionDirectory(gameDirectory, versionId, out var versionDirectory))
            return [];

        return await Task.Run(
            () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var modsDirectory = Path.Combine(versionDirectory, "mods");
                    if (!Directory.Exists(modsDirectory))
                        return [];

                    var mods = new List<ModFileInfo>();
                    foreach (var path in Directory.EnumerateFiles(modsDirectory, "*", SearchOption.TopDirectoryOnly))
                    {
                        var fileName = Path.GetFileName(path);
                        if (!TryGetModBaseName(fileName, out var baseName))
                            continue;

                        var info = new FileInfo(path);
                        var enabled = fileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);
                        mods.Add(new ModFileInfo
                        {
                            FileName = fileName,
                            DisplayName = baseName,
                            IsEnabled = enabled,
                            SizeBytes = info.Length,
                            LastModified = info.LastWriteTimeUtc
                        });
                    }

                    return mods
                        .OrderBy(mod => mod.DisplayName, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(mod => mod.FileName, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
                {
                    _logger.LogDebug("列出 mods 失败：{VersionDirectory}：{ErrorType}", versionDirectory, exception.GetType().Name);
                    return [];
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<ModFileOperationResult> SetModEnabledAsync(
        string gameDirectory,
        string versionId,
        string fileName,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryGetModBaseName(fileName, out var baseName))
            return ModFileOperationResult.Failure("mod 文件名无效（只支持 mods 目录下的 .jar 与 .jar.disabled 文件）。", fileName);

        if (!TryResolveVersionDirectory(gameDirectory, versionId, out var versionDirectory))
            return ModFileOperationResult.Failure("版本 ID 或游戏目录无效，无法修改 mod。", fileName);

        var modsDirectory = Path.Combine(versionDirectory, "mods");
        if (!Directory.Exists(modsDirectory))
            return ModFileOperationResult.Failure($"该版本没有 mods 目录（versions/{versionId}/mods）。", fileName);

        if (IsReparsePoint(versionDirectory) || IsReparsePoint(modsDirectory))
        {
            _logger.LogWarning("拒绝修改链接形式的 mods 目录：{ModsDirectory}", modsDirectory);
            return ModFileOperationResult.Failure("mods 目录是链接（junction/符号链接），为避免修改链接指向的外部文件，已取消操作。", fileName);
        }

        var sourceName = enabled ? baseName + ".jar.disabled" : baseName + ".jar";
        var targetName = enabled ? baseName + ".jar" : baseName + ".jar.disabled";
        var sourcePath = Path.Combine(modsDirectory, sourceName);
        var targetPath = Path.Combine(modsDirectory, targetName);

        try
        {
            if (!File.Exists(sourcePath))
                return ModFileOperationResult.Failure($"mod 文件不存在：{sourceName}（可能已被其它程序重命名或删除）。", fileName);
            if (File.Exists(targetPath))
                return ModFileOperationResult.Failure($"目标文件已存在：{targetName}。请先手动处理重复的 mod 文件。", fileName);

            await Task.Run(() => File.Move(sourcePath, targetPath), cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("已{Action} mod：{Source} → {Target}", enabled ? "启用" : "禁用", sourceName, targetName);
            return ModFileOperationResult.Success(targetName);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "修改 mod 状态失败：{ModFile}", sourcePath);
            return ModFileOperationResult.Failure(
                "重命名 mod 文件失败（可能正被游戏占用或没有权限）：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300),
                fileName);
        }
    }

    public async Task<ModFileOperationResult> DeleteModAsync(
        string gameDirectory,
        string versionId,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryGetModBaseName(fileName, out _))
            return ModFileOperationResult.Failure("mod 文件名无效（只支持 mods 目录下的 .jar 与 .jar.disabled 文件）。", fileName);

        if (!TryResolveVersionDirectory(gameDirectory, versionId, out var versionDirectory))
            return ModFileOperationResult.Failure("版本 ID 或游戏目录无效，无法删除 mod。", fileName);

        var modsDirectory = Path.Combine(versionDirectory, "mods");
        if (!Directory.Exists(modsDirectory))
            return ModFileOperationResult.Failure($"该版本没有 mods 目录（versions/{versionId}/mods）。", fileName);

        if (IsReparsePoint(versionDirectory) || IsReparsePoint(modsDirectory))
        {
            _logger.LogWarning("拒绝删除链接形式的 mods 目录中的文件：{ModsDirectory}", modsDirectory);
            return ModFileOperationResult.Failure("mods 目录是链接（junction/符号链接），为避免修改链接指向的外部文件，已取消删除。", fileName);
        }

        var targetPath = Path.Combine(modsDirectory, fileName);
        try
        {
            if (!File.Exists(targetPath))
                return ModFileOperationResult.Failure($"mod 文件不存在：{fileName}（可能已被其它程序删除）。", fileName);

            await Task.Run(() => File.Delete(targetPath), cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("已删除 mod 文件：{ModFile}", targetPath);
            return ModFileOperationResult.Success(fileName);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "删除 mod 文件失败：{ModFile}", targetPath);
            return ModFileOperationResult.Failure(
                "删除 mod 文件失败（可能正被游戏占用或没有权限）：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300),
                fileName);
        }
    }

    public async Task<InstanceDeleteResult> DeleteVersionAsync(string gameDirectory, string versionId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryResolveVersionDirectory(gameDirectory, versionId, out var versionDirectory))
            return InstanceDeleteResult.Failure("版本 ID 或游戏目录无效，无法删除版本。");

        if (!Directory.Exists(versionDirectory))
            return InstanceDeleteResult.Failure($"未找到版本目录 versions/{versionId}。");

        try
        {
            if (File.GetAttributes(versionDirectory).HasFlag(FileAttributes.ReparsePoint))
            {
                _logger.LogWarning("拒绝删除链接形式的版本目录：{VersionDirectory}", versionDirectory);
                return InstanceDeleteResult.Failure("版本目录是链接（junction/符号链接），为避免误删其它位置的文件，已取消删除。");
            }

            await Task.Run(() => Directory.Delete(versionDirectory, recursive: true), cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("已删除版本目录：{VersionDirectory}", versionDirectory);
            return InstanceDeleteResult.Success(versionDirectory);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "删除版本目录失败：{VersionDirectory}", versionDirectory);
            return InstanceDeleteResult.Failure(
                "删除版本目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300) + "。若游戏仍在运行，请先关闭游戏后重试。");
        }
    }

    /// <summary>
    /// 解析 mod 展示名：去掉 .jar 或 .jar.disabled 后缀。只接受 mods 目录下的纯文件名；
    /// 含路径分隔符、首尾空白或不以 .jar/.jar.disabled 结尾的名称一律拒绝。
    /// </summary>
    internal static bool TryGetModBaseName(string? fileName, out string baseName)
    {
        baseName = string.Empty;
        if (string.IsNullOrWhiteSpace(fileName) || fileName != fileName.Trim())
            return false;

        if (fileName.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar, '/', '\\']) >= 0)
            return false;

        string name;
        if (fileName.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase))
            name = fileName[..^ ".jar.disabled".Length];
        else if (fileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
            name = fileName[..^ ".jar".Length];
        else
            return false;

        if (string.IsNullOrWhiteSpace(name))
            return false;

        baseName = name;
        return true;
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool TryResolveVersionDirectory(string gameDirectory, string versionId, out string versionDirectory)
    {
        versionDirectory = string.Empty;
        if (string.IsNullOrWhiteSpace(gameDirectory) ||
            !Path.IsPathFullyQualified(gameDirectory) ||
            !InstallRequestValidator.IsSafeVersionId(versionId))
        {
            return false;
        }

        try
        {
            var root = ProjBobcatGameLauncher.NormalizeDirectory(gameDirectory);
            var versionsRoot = Path.Combine(root, "versions");
            var target = SafePath.ResolveUnder(versionsRoot, versionId);
            if (target is null)
                return false;

            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!string.Equals(
                    Path.GetDirectoryName(target),
                    Path.TrimEndingDirectorySeparator(versionsRoot),
                    comparison))
            {
                return false;
            }

            versionDirectory = target;
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
