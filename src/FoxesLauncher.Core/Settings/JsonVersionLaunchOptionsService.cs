using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Core.Settings;

/// <summary>
/// 将按版本启动选项保存为配置目录下的 version-launch-options.json。
/// 文件格式：{ "versions": { "&lt;版本 ID&gt;": { ... } } }。写入使用临时文件 + 原子替换；
/// 文件缺失或损坏时按“没有版本覆盖”处理，不影响全局设置与启动。
/// </summary>
public sealed class JsonVersionLaunchOptionsService : IVersionLaunchOptionsService, IDisposable
{
    public const string FileName = "version-launch-options.json";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly IAppPaths _paths;
    private readonly ILogger<JsonVersionLaunchOptionsService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public JsonVersionLaunchOptionsService(IAppPaths paths, ILogger<JsonVersionLaunchOptionsService> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    /// <summary>按版本启动设置文件的完整路径（配置目录下）。</summary>
    public string FilePath => Path.Combine(_paths.ConfigDirectory, FileName);

    public async Task<IReadOnlyDictionary<string, VersionLaunchOptions>> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await LoadCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(
        string versionId,
        VersionLaunchOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateVersionId(versionId);

        var normalized = VersionLaunchOptionsValidator.Normalize(options);
        var errors = VersionLaunchOptionsValidator.Validate(normalized);
        if (errors.Count > 0)
            throw new SettingsValidationException(errors);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await LoadCoreAsync(cancellationToken).ConfigureAwait(false);
            entries[versionId] = normalized;
            await WriteCoreAsync(entries, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("已保存版本 {VersionId} 的启动设置", versionId);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> DeleteAsync(string versionId, CancellationToken cancellationToken = default)
    {
        ValidateVersionId(versionId);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var entries = await LoadCoreAsync(cancellationToken).ConfigureAwait(false);
            if (!entries.Remove(versionId))
                return false;

            await WriteCoreAsync(entries, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("已清除版本 {VersionId} 的启动设置覆盖", versionId);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<Dictionary<string, VersionLaunchOptions>> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var entries = new Dictionary<string, VersionLaunchOptions>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(FilePath))
            return entries;

        try
        {
            var json = await File.ReadAllTextAsync(FilePath, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(json))
                return entries;

            var file = JsonSerializer.Deserialize<VersionLaunchOptionsFile>(json, SerializerOptions);
            if (file?.Versions is null)
                return entries;

            var invalidCount = 0;
            foreach (var (versionId, loaded) in file.Versions)
            {
                if (loaded is null || !InstallRequestValidator.IsSafeVersionId(versionId))
                {
                    invalidCount++;
                    continue;
                }

                var normalized = VersionLaunchOptionsValidator.Normalize(loaded);
                var errors = VersionLaunchOptionsValidator.Validate(normalized);
                if (errors.Count > 0)
                {
                    invalidCount++;
                    _logger.LogWarning(
                        "忽略无效的按版本启动设置（{VersionId}）：{Errors}",
                        versionId,
                        string.Join("；", errors));
                    continue;
                }

                entries[versionId] = normalized;
            }

            if (invalidCount > 0)
                _logger.LogWarning("按版本启动设置中有 {InvalidCount} 项无效或缺少版本 ID，已忽略", invalidCount);

            return entries;
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(exception, "按版本启动设置文件无法解析，按没有版本覆盖处理");
            return new Dictionary<string, VersionLaunchOptions>(StringComparer.OrdinalIgnoreCase);
        }
        catch (IOException exception)
        {
            _logger.LogWarning(exception, "读取按版本启动设置文件失败，按没有版本覆盖处理");
            return new Dictionary<string, VersionLaunchOptions>(StringComparer.OrdinalIgnoreCase);
        }
        catch (UnauthorizedAccessException exception)
        {
            _logger.LogWarning(exception, "没有权限读取按版本启动设置文件，按没有版本覆盖处理");
            return new Dictionary<string, VersionLaunchOptions>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private async Task WriteCoreAsync(
        IReadOnlyDictionary<string, VersionLaunchOptions> entries,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_paths.ConfigDirectory);

        var file = new VersionLaunchOptionsFile();
        foreach (var (versionId, options) in entries)
            file.Versions[versionId] = options;

        var json = JsonSerializer.Serialize(file, SerializerOptions);
        var tempPath = Path.Combine(
            _paths.ConfigDirectory,
            $"version-launch-options.{Guid.NewGuid():N}.tmp");

        try
        {
            await File.WriteAllTextAsync(tempPath, json, new UTF8Encoding(false), cancellationToken)
                .ConfigureAwait(false);
            File.Move(tempPath, FilePath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (IOException)
            {
                // 清理临时文件失败不影响已完成的保存。
            }
        }
    }

    private static void ValidateVersionId(string versionId)
    {
        if (!InstallRequestValidator.IsSafeVersionId(versionId))
            throw new ArgumentException("版本 ID 包含无效字符。", nameof(versionId));
    }

    public void Dispose() => _gate.Dispose();

    private sealed class VersionLaunchOptionsFile
    {
        public Dictionary<string, VersionLaunchOptions?> Versions { get; init; } = new(StringComparer.Ordinal);
    }
}
