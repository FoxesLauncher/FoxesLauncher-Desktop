namespace FoxesLauncher.Core.Models;

/// <summary>启动账号类型。</summary>
public enum AccountMode
{
    /// <summary>离线模式：使用设置中的离线玩家名。</summary>
    Offline,

    /// <summary>外置登录：通过第三方 Yggdrasil 认证服务器，并由 authlib-injector 注入启动。</summary>
    ExternalYggdrasil
}
