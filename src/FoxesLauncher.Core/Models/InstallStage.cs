namespace FoxesLauncher.Core.Models;

/// <summary>安装或补全资源的当前阶段。</summary>
public enum InstallStage
{
    /// <summary>获取版本清单、版本 JSON、解析运行库。</summary>
    Preparing,

    /// <summary>补全客户端 jar、运行库与本地库。</summary>
    VersionFiles,

    /// <summary>补全资源索引与资源文件。</summary>
    Assets,

    /// <summary>全部完成。</summary>
    Completed
}
