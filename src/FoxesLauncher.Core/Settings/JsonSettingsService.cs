using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Core.Settings;

/// <summary>
/// 将设置保存为配置目录下的 settings.json。写入使用临时文件 + 原子替换，避免中断导致文件损坏。
/// </summary>
public sealed class JsonSettingsService : ISettingsService, IDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly IAppPaths _paths;
    private readonly ILogger<JsonSettingsService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private LauncherSettings? _current;

    public JsonSettingsService(IAppPaths paths, ILogger<JsonSettingsService> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public LauncherSettings? Current => _current;

    public async Task<LauncherSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_current is not null)
                return _current;

            _current = await LoadCoreAsync(cancellationToken).ConfigureAwait(false);
            return _current;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(LauncherSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var normalized = LauncherSettingsValidator.Normalize(settings);
        var errors = LauncherSettingsValidator.Validate(normalized);
        if (errors.Count > 0)
            throw new SettingsValidationException(errors);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await WriteCoreAsync(normalized, cancellationToken).ConfigureAwait(false);
            _current = normalized;
            _logger.LogInformation("设置已保存到 {SettingsPath}", _paths.SettingsFilePath);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<LauncherSettings> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var defaults = LauncherSettings.CreateDefault(_paths.DefaultGameDirectory);

        if (!File.Exists(_paths.SettingsFilePath))
        {
            _logger.LogInformation("未找到设置文件，使用默认设置");
            return defaults;
        }

        try
        {
            var json = await File.ReadAllTextAsync(_paths.SettingsFilePath, cancellationToken).ConfigureAwait(false);
            var loaded = JsonSerializer.Deserialize<LauncherSettings>(json, SerializerOptions);
            if (loaded is null)
            {
                _logger.LogWarning("设置文件内容为空，回退到默认设置");
                return defaults;
            }

            loaded = SanitizeMissingFields(loaded, defaults);
            var normalized = LauncherSettingsValidator.Normalize(loaded);
            var errors = LauncherSettingsValidator.Validate(normalized);

            if (errors.Count > 0)
            {
                // 保留用户文件中的值，让设置页可以展示并修正问题；不在这里静默覆盖用户的文件。
                _logger.LogWarning(
                    "设置文件包含 {ErrorCount} 个无效项：{Errors}",
                    errors.Count,
                    string.Join("；", errors));
            }

            return normalized;
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(exception, "设置文件无法解析，回退到默认设置");
            return defaults;
        }
        catch (IOException exception)
        {
            _logger.LogWarning(exception, "读取设置文件失败，回退到默认设置");
            return defaults;
        }
        catch (UnauthorizedAccessException exception)
        {
            _logger.LogWarning(exception, "没有权限读取设置文件，回退到默认设置");
            return defaults;
        }
    }

    private static LauncherSettings SanitizeMissingFields(LauncherSettings loaded, LauncherSettings defaults) => loaded with
    {
        GameDirectory = string.IsNullOrWhiteSpace(loaded.GameDirectory) ? defaults.GameDirectory : loaded.GameDirectory,
        PlayerName = string.IsNullOrWhiteSpace(loaded.PlayerName) ? defaults.PlayerName : loaded.PlayerName,
        MinMemoryMb = loaded.MinMemoryMb <= 0 ? defaults.MinMemoryMb : loaded.MinMemoryMb,
        MaxMemoryMb = loaded.MaxMemoryMb <= 0 ? defaults.MaxMemoryMb : loaded.MaxMemoryMb
    };

    private async Task WriteCoreAsync(LauncherSettings settings, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_paths.ConfigDirectory);

        var json = JsonSerializer.Serialize(settings, SerializerOptions);
        var tempPath = Path.Combine(
            _paths.ConfigDirectory,
            $"settings.{Guid.NewGuid():N}.tmp");

        try
        {
            await File.WriteAllTextAsync(tempPath, json, new UTF8Encoding(false), cancellationToken)
                .ConfigureAwait(false);
            File.Move(tempPath, _paths.SettingsFilePath, overwrite: true);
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

    public void Dispose() => _gate.Dispose();
}
