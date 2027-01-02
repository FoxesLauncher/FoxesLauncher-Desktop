using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 把本地实例导出为 Modrinth 整合包（.mrpack）：versions/&lt;id&gt;/mods 中能在 Modrinth 识别的
/// 已启用 .jar 写入 modrinth.index.json 的 files（只记录下载地址、SHA1/SHA512、大小与环境）；
/// 无法识别的 mod 与 config/ 目录文件放入 overrides；只读实例，不修改实例文件。
/// </summary>
public interface IModpackExportService
{
    /// <summary>导出指定实例为 .mrpack；输出已存在时拒绝，不覆盖；失败/取消清理临时文件。</summary>
    Task<ModpackExportResult> ExportAsync(ModpackExportRequest request, CancellationToken cancellationToken = default);
}
