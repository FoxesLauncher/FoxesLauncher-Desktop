using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// 本地实例管理：统计版本目录 mods 中的 jar 数量、删除版本目录。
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
