using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Core.Abstractions;

/// <summary>
/// 外置 Yggdrasil 账号的登录边界：登录时验证凭据并准备 authlib-injector，登录状态只保存在当前进程内存中。
/// 退出登录器或调用 <see cref="Logout"/> 后需要重新登录；密码与访问令牌不写入磁盘。
/// </summary>
public interface IExternalAccountService
{
    /// <summary>当前进程内已登录的外置账号（非敏感展示信息）；未登录时为 <see langword="null"/>。</summary>
    ExternalAccountSessionInfo? CurrentSession { get; }

    /// <summary>
    /// 验证 Yggdrasil 凭据并将账号登录状态保存在内存中，同时准备（必要时下载并校验）authlib-injector。
    /// 失败时清除已有登录状态并返回中文原因；不会记录或持久化密码与访问令牌。
    /// </summary>
    Task<ExternalAccountLoginResult> LoginAsync(
        string authServer,
        string email,
        string password,
        CancellationToken cancellationToken = default);

    /// <summary>清除内存中的外置登录状态与凭据。</summary>
    void Logout();
}
