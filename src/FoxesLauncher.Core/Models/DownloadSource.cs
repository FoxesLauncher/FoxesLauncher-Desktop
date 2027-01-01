namespace FoxesLauncher.Core.Models;

/// <summary>版本安装与资源补全时使用的下载来源。</summary>
public enum DownloadSource
{
    /// <summary>Mojang 官方源。</summary>
    Official,

    /// <summary>BMCLAPI 镜像（国内访问更快；镜像失败时回退官方源）。</summary>
    Bmclapi
}
