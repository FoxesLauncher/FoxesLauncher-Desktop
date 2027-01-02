namespace FoxesLauncher.Core.Models;

/// <summary>下载托管 Java 运行时使用的来源。</summary>
public enum JavaDownloadSource
{
    /// <summary>Minecraft 官方 Java 运行时（Mojang 运行时清单，逐文件 SHA1 校验）。</summary>
    Mojang = 0,

    /// <summary>Eclipse Temurin（Adoptium API，单归档 zip/tar.gz，SHA-256 校验）。</summary>
    Adoptium = 1
}
