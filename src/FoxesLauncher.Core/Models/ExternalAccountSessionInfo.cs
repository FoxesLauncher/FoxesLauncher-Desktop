namespace FoxesLauncher.Core.Models;

/// <summary>
/// 当前进程内有效的外置账号登录信息（只包含非敏感展示字段）。
/// 密码、访问令牌与 authlib-injector 路径由 Backend 的内存会话保存，不进入设置文件、日志或该模型。
/// </summary>
public sealed record ExternalAccountSessionInfo
{
    public required string AuthServer { get; init; }

    public required string Email { get; init; }

    /// <summary>认证服务器选中的游戏档案名（启动时作为游戏用户名）。</summary>
    public required string PlayerName { get; init; }

    /// <summary>认证服务器选中的游戏档案 UUID。</summary>
    public required string Uuid { get; init; }
}
