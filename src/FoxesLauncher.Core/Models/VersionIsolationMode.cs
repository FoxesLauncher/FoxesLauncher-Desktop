namespace FoxesLauncher.Core.Models;

/// <summary>
/// 版本隔离策略：决定启动某个版本时使用 versions/&lt;版本&gt; 作为游戏目录，还是共享 .minecraft 根目录。
/// </summary>
public enum VersionIsolationMode
{
    /// <summary>版本目录中存在实例数据（mods、config、saves 等）时隔离，否则共享根目录。</summary>
    Auto,

    /// <summary>始终使用 versions/&lt;版本&gt; 作为游戏目录。</summary>
    Always,

    /// <summary>始终使用 .minecraft 根目录作为游戏目录。</summary>
    Never
}
