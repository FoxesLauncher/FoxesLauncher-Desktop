using System.IO.Compression;
using System.Text;
using System.Text.Json;
using FoxesLauncher.Core.Abstractions;
using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Security;
using Microsoft.Extensions.Logging;

namespace FoxesLauncher.Backend;

/// <summary>
/// 资源包管理：列出 versions/&lt;id&gt;/resourcepacks 顶层的 zip 与文件夹，按 options.txt 标注启用状态；
/// 启用/禁用写入 resourcePacks（禁用时清理 incompatibleResourcePacks）；导入 zip（校验 pack.mcmeta）；
/// 删除 zip/文件夹并尽量清理 options.txt 条目。只操作所选实例目录，不跟随链接。
/// </summary>
public sealed class ResourcePackService : IResourcePackService
{
    private const long MaxPackBytes = 512L * 1024 * 1024;
    private const int MaxZipEntries = 20000;
    private const long MaxMetadataBytes = 256L * 1024;
    private const int MaxPackNameLength = 200;

    private readonly ILogger<ResourcePackService> _logger;

    public ResourcePackService(ILogger<ResourcePackService> logger)
    {
        _logger = logger;
    }

    public async Task<ResourcePackListResult> ListAsync(
        string gameDirectory,
        string versionId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetInstance(gameDirectory, versionId, out var versionDirectory, out var error))
            return ResourcePackListResult.Failure(error);

        return await Task.Run(() => ListCore(versionDirectory, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ResourcePackOperationResult> SetEnabledAsync(
        string gameDirectory,
        string versionId,
        string packName,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetInstance(gameDirectory, versionId, out var versionDirectory, out var error))
            return ResourcePackOperationResult.Failure(error, packName);
        if (!IsSafePackName(packName))
            return ResourcePackOperationResult.Failure("资源包名称无效，无法修改启用状态。", packName);

        var result = await Task.Run(
            () => SetEnabledCore(versionDirectory, packName, enabled, cancellationToken),
            cancellationToken).ConfigureAwait(false);
        if (result.Succeeded)
        {
            _logger.LogInformation(
                "已{Action}资源包：{PackName}（版本 {VersionId}）",
                enabled ? "启用" : "禁用",
                packName,
                versionId);
        }

        return result;
    }

    public async Task<ResourcePackOperationResult> ImportAsync(
        string gameDirectory,
        string versionId,
        string sourceZipPath,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetInstance(gameDirectory, versionId, out var versionDirectory, out var error))
            return ResourcePackOperationResult.Failure(error);

        var sourcePath = (sourceZipPath ?? string.Empty).Trim();
        if (sourcePath.Length == 0 || !Path.IsPathFullyQualified(sourcePath))
            return ResourcePackOperationResult.Failure("请填写资源包 zip 文件的绝对路径。");
        if (!sourcePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return ResourcePackOperationResult.Failure("只支持导入 .zip 格式的资源包。");
        if (!File.Exists(sourcePath))
            return ResourcePackOperationResult.Failure("未找到资源包文件：" + SensitiveDataRedactor.RedactAndTruncate(sourcePath, 200) + "。");
        if (GameInstanceService.IsReparsePoint(sourcePath))
            return ResourcePackOperationResult.Failure("资源包文件是链接（符号链接），已取消导入。");

        long sourceSize;
        try
        {
            sourceSize = new FileInfo(sourcePath).Length;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ResourcePackOperationResult.Failure(
                "读取资源包文件失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) + "。");
        }

        if (sourceSize == 0)
            return ResourcePackOperationResult.Failure("资源包文件为空，无法导入。");
        if (sourceSize > MaxPackBytes)
            return ResourcePackOperationResult.Failure("资源包文件过大（上限 512 MB），无法导入。");

        var fileName = Path.GetFileName(sourcePath);
        if (!IsSafePackName(fileName))
            return ResourcePackOperationResult.Failure("资源包文件名无效，无法导入。");

        var packsDirectory = Path.Combine(versionDirectory, "resourcepacks");
        if (File.Exists(packsDirectory))
            return ResourcePackOperationResult.Failure("resourcepacks 路径不是目录，无法导入资源包。");
        var targetPath = Path.Combine(packsDirectory, fileName);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(targetPath), comparison))
            return ResourcePackOperationResult.Failure("源文件已位于当前实例的 resourcepacks 目录中。", fileName);
        if (Directory.Exists(targetPath) || File.Exists(targetPath))
            return ResourcePackOperationResult.Failure($"resourcepacks 中已存在同名资源包：{fileName}。请先删除或重命名原文件。", fileName);

        var validationError = ValidateResourcePackZip(sourcePath);
        if (validationError is not null)
            return ResourcePackOperationResult.Failure(validationError, fileName);

        try
        {
            Directory.CreateDirectory(packsDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ResourcePackOperationResult.Failure(
                "创建 resourcepacks 目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) + "。",
                fileName);
        }

        var tempPath = targetPath + ".part";
        try
        {
            await using (var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            await using (var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, targetPath, overwrite: false);
            var importedSize = new FileInfo(targetPath).Length;
            _logger.LogInformation("已导入资源包：{PackName}（{SizeBytes} 字节）→ {TargetPath}", fileName, importedSize, targetPath);
            return ResourcePackOperationResult.Success(fileName, sizeBytes: importedSize);
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(tempPath);
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDeleteFile(tempPath);
            _logger.LogWarning(exception, "导入资源包失败：{SourcePath} → {TargetPath}", sourcePath, targetPath);
            return ResourcePackOperationResult.Failure(
                "导入资源包失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300) +
                "。若目标文件已存在或正在使用，请先关闭游戏或更换文件名。",
                fileName);
        }
    }

    public async Task<ResourcePackOperationResult> DeleteAsync(
        string gameDirectory,
        string versionId,
        string packName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetInstance(gameDirectory, versionId, out var versionDirectory, out var error))
            return ResourcePackOperationResult.Failure(error, packName);
        if (!IsSafePackName(packName))
            return ResourcePackOperationResult.Failure("资源包名称无效，无法删除。", packName);

        var packsDirectory = Path.Combine(versionDirectory, "resourcepacks");
        var targetPath = Path.Combine(packsDirectory, packName);
        var isFile = File.Exists(targetPath);
        var isDirectory = !isFile && Directory.Exists(targetPath);
        if (!isFile && !isDirectory)
            return ResourcePackOperationResult.Failure($"未找到资源包：{packName}。", packName);
        if (isFile && !packName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return ResourcePackOperationResult.Failure($"未找到资源包：{packName}。", packName);
        if (GameInstanceService.IsReparsePoint(targetPath))
            return ResourcePackOperationResult.Failure("资源包是链接（junction/符号链接），为避免误删其它位置的文件，已取消删除。", packName);

        // 先尽量从 options.txt 中移除条目；清理失败只记日志，不阻断删除。
        TryRemovePackFromOptions(Path.Combine(versionDirectory, "options.txt"), packName);

        try
        {
            if (isFile)
            {
                await Task.Run(() => File.Delete(targetPath), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                if (ContainsReparsePoint(targetPath))
                    return ResourcePackOperationResult.Failure("资源包文件夹中包含链接（junction/符号链接），已取消删除。", packName);
                await Task.Run(() => Directory.Delete(targetPath, recursive: true), cancellationToken).ConfigureAwait(false);
            }

            _logger.LogInformation("已删除资源包：{PackName}（版本 {VersionId}）", packName, versionId);
            return ResourcePackOperationResult.Success(packName);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "删除资源包失败：{TargetPath}", targetPath);
            return ResourcePackOperationResult.Failure(
                "删除资源包失败（可能正被游戏占用或没有权限）：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 300) +
                "。若游戏仍在运行，请先关闭游戏后重试。",
                packName);
        }
    }

    private ResourcePackListResult ListCore(string versionDirectory, CancellationToken cancellationToken)
    {
        var packsDirectory = Path.Combine(versionDirectory, "resourcepacks");
        if (!Directory.Exists(packsDirectory))
            return ResourcePackListResult.Success([]);

        string? optionsWarning = null;
        var enabledNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var optionsPath = Path.Combine(versionDirectory, "options.txt");
        if (File.Exists(optionsPath))
        {
            if (GameInstanceService.IsReparsePoint(optionsPath))
            {
                optionsWarning = "options.txt 是链接（符号链接），无法读取启用的资源包。";
            }
            else
            {
                try
                {
                    var text = File.ReadAllText(optionsPath);
                    var line = text.Replace("\r\n", "\n", StringComparison.Ordinal)
                        .Split('\n')
                        .FirstOrDefault(candidate => candidate.StartsWith("resourcePacks:", StringComparison.Ordinal));
                    if (line is not null)
                    {
                        if (TryParseStringArray(line, "resourcePacks", out var entries))
                        {
                            foreach (var entry in entries)
                            {
                                if (entry.StartsWith("file/", StringComparison.OrdinalIgnoreCase))
                                    enabledNames.Add(entry[5..]);
                            }
                        }
                        else
                        {
                            optionsWarning = "options.txt 中的 resourcePacks 配置无法解析，已按未启用显示资源包。";
                        }
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    optionsWarning = "读取 options.txt 失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 150) + "。";
                }
            }
        }

        var packs = new List<ResourcePackInfo>();
        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(packsDirectory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var name = Path.GetFileName(entry);
                    if (string.IsNullOrEmpty(name) || GameInstanceService.IsReparsePoint(entry))
                        continue;

                    if (Directory.Exists(entry))
                    {
                        packs.Add(new ResourcePackInfo
                        {
                            Name = name,
                            DisplayName = name,
                            Kind = ResourcePackKind.Folder,
                            SizeBytes = GetDirectorySize(entry),
                            IsEnabled = enabledNames.Contains(name)
                        });
                    }
                    else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        packs.Add(new ResourcePackInfo
                        {
                            Name = name,
                            DisplayName = name[..^4],
                            Kind = ResourcePackKind.Zip,
                            SizeBytes = new FileInfo(entry).Length,
                            IsEnabled = enabledNames.Contains(name)
                        });
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _logger.LogDebug("读取资源包条目失败：{Entry}：{ErrorType}", entry, exception.GetType().Name);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ResourcePackListResult.Failure(
                "读取 resourcepacks 目录失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) + "。");
        }

        return ResourcePackListResult.Success(
            packs.OrderBy(pack => pack.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(pack => pack.Name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            optionsWarning);
    }

    private ResourcePackOperationResult SetEnabledCore(
        string versionDirectory,
        string packName,
        bool enabled,
        CancellationToken cancellationToken)
    {
        var packsDirectory = Path.Combine(versionDirectory, "resourcepacks");
        var targetPath = Path.Combine(packsDirectory, packName);
        var isFile = File.Exists(targetPath);
        var isDirectory = !isFile && Directory.Exists(targetPath);
        if (!isFile && !isDirectory)
            return ResourcePackOperationResult.Failure($"未找到资源包：{packName}。", packName);
        if (isFile && !packName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return ResourcePackOperationResult.Failure($"未找到资源包：{packName}。", packName);
        if (GameInstanceService.IsReparsePoint(targetPath))
            return ResourcePackOperationResult.Failure("资源包是链接（junction/符号链接），为避免修改链接指向的外部文件，已取消操作。", packName);

        cancellationToken.ThrowIfCancellationRequested();

        var optionsPath = Path.Combine(versionDirectory, "options.txt");
        if (!TryLoadOptions(optionsPath, out var document, out var error))
            return ResourcePackOperationResult.Failure(error, packName);

        var entry = "file/" + packName;
        var lineIndex = document.Lines.FindIndex(line => line.StartsWith("resourcePacks:", StringComparison.Ordinal));
        List<string> resourcePacks;
        if (lineIndex >= 0)
        {
            if (!TryParseStringArray(document.Lines[lineIndex], "resourcePacks", out resourcePacks))
                return ResourcePackOperationResult.Failure("options.txt 中的 resourcePacks 配置无法解析，已取消修改资源包启用状态。", packName);
        }
        else
        {
            resourcePacks = ["vanilla"];
        }

        resourcePacks.RemoveAll(candidate => string.Equals(candidate, entry, StringComparison.OrdinalIgnoreCase));
        if (enabled)
            resourcePacks.Add(entry);

        var newLine = "resourcePacks:" + JsonSerializer.Serialize(resourcePacks);
        var changed = false;
        if (lineIndex >= 0)
        {
            if (!string.Equals(document.Lines[lineIndex], newLine, StringComparison.Ordinal))
            {
                document.Lines[lineIndex] = newLine;
                changed = true;
            }
        }
        else if (enabled)
        {
            document.Lines.Add(newLine);
            changed = true;
        }

        if (!enabled)
        {
            var incompatibleIndex = document.Lines.FindIndex(
                line => line.StartsWith("incompatibleResourcePacks:", StringComparison.Ordinal));
            if (incompatibleIndex >= 0 &&
                TryParseStringArray(document.Lines[incompatibleIndex], "incompatibleResourcePacks", out var incompatible))
            {
                if (incompatible.RemoveAll(candidate => string.Equals(candidate, entry, StringComparison.OrdinalIgnoreCase)) > 0)
                {
                    document.Lines[incompatibleIndex] = "incompatibleResourcePacks:" + JsonSerializer.Serialize(incompatible);
                    changed = true;
                }
            }
        }

        if (changed && !TryWriteOptions(optionsPath, document, out error))
            return ResourcePackOperationResult.Failure(error, packName);

        return ResourcePackOperationResult.Success(packName, isEnabled: enabled);
    }

    private void TryRemovePackFromOptions(string optionsPath, string packName)
    {
        try
        {
            if (!File.Exists(optionsPath))
                return;
            if (GameInstanceService.IsReparsePoint(optionsPath))
            {
                _logger.LogWarning("options.txt 是链接，跳过清理资源包条目：{OptionsPath}", optionsPath);
                return;
            }

            if (!TryLoadOptions(optionsPath, out var document, out var error))
            {
                _logger.LogWarning("清理资源包条目时读取 options.txt 失败：{Error}", error);
                return;
            }

            var entry = "file/" + packName;
            var changed = false;
            foreach (var key in new[] { "resourcePacks", "incompatibleResourcePacks" })
            {
                var index = document.Lines.FindIndex(line => line.StartsWith(key + ":", StringComparison.Ordinal));
                if (index < 0 || !TryParseStringArray(document.Lines[index], key, out var values))
                    continue;
                if (values.RemoveAll(candidate => string.Equals(candidate, entry, StringComparison.OrdinalIgnoreCase)) > 0)
                {
                    document.Lines[index] = key + ":" + JsonSerializer.Serialize(values);
                    changed = true;
                }
            }

            if (!changed)
                return;
            if (!TryWriteOptions(optionsPath, document, out error))
                _logger.LogWarning("清理资源包条目时写入 options.txt 失败：{Error}", error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "清理 options.txt 中的资源包条目失败：{PackName}", packName);
        }
    }

    private static bool TryLoadOptions(string optionsPath, out OptionsDocument document, out string error)
    {
        document = null!;
        error = string.Empty;
        if (!File.Exists(optionsPath))
        {
            document = new OptionsDocument { Newline = Environment.NewLine, EndsWithNewline = true };
            return true;
        }

        if (GameInstanceService.IsReparsePoint(optionsPath))
        {
            error = "options.txt 是链接（符号链接），为避免改写链接指向的文件，已取消修改资源包启用状态。";
            return false;
        }

        try
        {
            var text = File.ReadAllText(optionsPath);
            var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var endsWithNewline = text.EndsWith('\n');
            var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (endsWithNewline)
                normalized = normalized[..^1];
            var lines = normalized.Length == 0 ? new List<string>() : normalized.Split('\n').ToList();
            document = new OptionsDocument { Lines = lines, Newline = newline, EndsWithNewline = endsWithNewline, Existed = true };
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = "读取 options.txt 失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) + "。";
            return false;
        }
    }

    private static bool TryWriteOptions(string optionsPath, OptionsDocument document, out string error)
    {
        error = string.Empty;
        var content = document.Lines.Count == 0
            ? string.Empty
            : string.Join(document.Newline, document.Lines) + (document.EndsWithNewline ? document.Newline : string.Empty);
        var tempPath = optionsPath + ".foxes.tmp";
        try
        {
            File.WriteAllText(tempPath, content, new UTF8Encoding(false));
            File.Move(tempPath, optionsPath, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDeleteFile(tempPath);
            error = "写入 options.txt 失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 250) +
                "。若游戏仍在运行，请先关闭游戏后重试。";
            return false;
        }
    }

    private static bool TryParseStringArray(string line, string key, out List<string> values)
    {
        values = [];
        var prefix = key + ":";
        if (!line.StartsWith(prefix, StringComparison.Ordinal))
            return false;

        try
        {
            var parsed = JsonSerializer.Deserialize<List<string>>(line[prefix.Length..].Trim());
            if (parsed is null)
                return false;
            values = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string? ValidateResourcePackZip(string sourcePath)
    {
        try
        {
            using var archive = ZipFile.OpenRead(sourcePath);
            if (archive.Entries.Count > MaxZipEntries)
                return $"资源包压缩包条目过多（上限 {MaxZipEntries} 个），无法导入。";

            var metadataEntry = archive.Entries.FirstOrDefault(entry => string.Equals(entry.FullName, "pack.mcmeta", StringComparison.Ordinal));
            if (metadataEntry is null)
                return "所选文件不是有效的资源包：压缩包根目录缺少 pack.mcmeta。";
            if (metadataEntry.Length > MaxMetadataBytes)
                return "资源包中的 pack.mcmeta 过大，无法导入。";

            using var stream = metadataEntry.Open();
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var json = reader.ReadToEnd();
            try
            {
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    return "资源包中的 pack.mcmeta 格式不正确，无法导入。";
            }
            catch (JsonException)
            {
                return "资源包中的 pack.mcmeta 无法解析，无法导入。";
            }

            return null;
        }
        catch (InvalidDataException)
        {
            return "所选文件不是有效的 zip 压缩包。";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "读取资源包 zip 失败：" + SensitiveDataRedactor.RedactAndTruncate(exception.Message, 200) + "。";
        }
    }

    private static bool TryGetInstance(string gameDirectory, string versionId, out string versionDirectory, out string error)
    {
        versionDirectory = string.Empty;
        error = string.Empty;
        if (!GameInstanceService.TryResolveVersionDirectory(gameDirectory, versionId, out var resolved))
        {
            error = "版本 ID 或游戏目录无效，无法管理资源包。";
            return false;
        }

        if (!Directory.Exists(resolved))
        {
            error = $"未找到版本目录 versions/{versionId}。";
            return false;
        }

        if (GameInstanceService.IsReparsePoint(resolved))
        {
            error = "版本目录是链接（junction/符号链接），已取消资源包操作。";
            return false;
        }

        var packsDirectory = Path.Combine(resolved, "resourcepacks");
        if (Directory.Exists(packsDirectory) && GameInstanceService.IsReparsePoint(packsDirectory))
        {
            error = "resourcepacks 目录是链接（junction/符号链接），为避免修改链接指向的外部文件，已取消操作。";
            return false;
        }

        versionDirectory = resolved;
        return true;
    }

    private static bool IsSafePackName(string? packName)
    {
        if (string.IsNullOrWhiteSpace(packName) || packName.Length > MaxPackNameLength || packName != packName.Trim())
            return false;
        if (packName.Contains('/') || packName.Contains('\\'))
            return false;
        if (packName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return false;
        return ModrinthModpackImportService.TryNormalizeRelativePath(packName, out _);
    }

    private static bool ContainsReparsePoint(string directory)
    {
        try
        {
            var pending = new Stack<string>();
            pending.Push(directory);
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                foreach (var entry in Directory.EnumerateFileSystemEntries(current))
                {
                    if (GameInstanceService.IsReparsePoint(entry))
                        return true;
                    if (Directory.Exists(entry))
                        pending.Push(entry);
                }
            }

            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static long GetDirectorySize(string directory)
    {
        long total = 0;
        try
        {
            var pending = new Stack<string>();
            pending.Push(directory);
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                foreach (var entry in Directory.EnumerateFileSystemEntries(current))
                {
                    if (GameInstanceService.IsReparsePoint(entry))
                        continue;
                    if (Directory.Exists(entry))
                        pending.Push(entry);
                    else
                        total += new FileInfo(entry).Length;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        return total;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private sealed class OptionsDocument
    {
        public List<string> Lines { get; init; } = [];

        public string Newline { get; init; } = "\n";

        public bool EndsWithNewline { get; init; } = true;

        public bool Existed { get; init; }
    }
}
