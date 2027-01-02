namespace FoxesLauncher.Core.Models;

/// <summary>资源包在 resourcepacks/ 中的存放形式。</summary>
public enum ResourcePackKind
{
    /// <summary>单个 .zip 文件。</summary>
    Zip,

    /// <summary>文件夹形式的资源包（内含 pack.mcmeta）。</summary>
    Folder
}
