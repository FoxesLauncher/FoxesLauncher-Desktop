using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 导入本地 Modrinth 整合包（.mrpack，formatVersion 1）：读取 modrinth.index.json，
/// 安装声明的 Minecraft 与加载器，下载并校验整合包文件，再解压 overrides / client-overrides。
/// </summary>
public interface IModpackImportService
{
    /// <summary>
    /// 导入整合包到 versions/&lt;实例名&gt;。失败返回中文原因与已完成计数；已下载且校验通过的文件会在重试时跳过。
    /// 参数错误与校验失败返回失败结果；调用方取消通过 <see cref="OperationCanceledException"/> 传播。
    /// </summary>
    Task<ModpackImportResult> ImportAsync(
        ModpackImportRequest request,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
