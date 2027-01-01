using ProjBobcat.Class.Model.LauncherAccount;
using ProjBobcat.Interface;

namespace FoxesLauncher.Backend;

/// <summary>
/// 仅用于当前进程的账号解析器。
///
/// 离线启动与外置 Yggdrasil 登录都不需要把账号写入共享的 .minecraft/launcher_accounts.json；
/// 同时这也绕开了 ProjBobcat 2.1.2 中 DefaultLauncherAccountParser 的 required 成员
/// 与构造函数冲突的问题（CS9035），并避免无权限写入游戏目录时认证失败。
/// 外置登录的密码与访问令牌另外保存在 ExternalAccountService 的内存会话中；
/// 后续接入微软账号时，应替换为持久化、加密保存（系统凭据库）的账号存储。
/// </summary>
internal sealed class InMemoryLauncherAccountParser : ILauncherAccountParser
{
    private readonly Lock _gate = new();

    public InMemoryLauncherAccountParser(Guid clientToken)
    {
        LauncherAccount = new LauncherAccountModel
        {
            Accounts = [],
            MojangClientToken = clientToken.ToString("N")
        };
    }

    public LauncherAccountModel LauncherAccount { get; }

    public bool AddOrReplaceAccount(string uuid, AccountModel account, out Guid? id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(uuid);
        ArgumentNullException.ThrowIfNull(account);

        lock (_gate)
        {
            var accounts = LauncherAccount.Accounts ??= [];

            if (account.Id == Guid.Empty)
                account.Id = Guid.NewGuid();

            accounts[uuid] = account;
            LauncherAccount.ActiveAccountLocalId = uuid;
            id = account.Id;
            return true;
        }
    }

    public bool RemoveAccount(Guid id)
    {
        lock (_gate)
        {
            var accounts = LauncherAccount.Accounts;
            if (accounts is null || accounts.Count == 0)
                return false;

            var match = accounts.FirstOrDefault(pair => pair.Value.Id == id);
            if (string.IsNullOrEmpty(match.Key))
                return false;

            accounts.Remove(match.Key);
            if (LauncherAccount.ActiveAccountLocalId == match.Key)
                LauncherAccount.ActiveAccountLocalId = null;

            return true;
        }
    }

    public KeyValuePair<string, AccountModel>? Find(Guid id)
    {
        lock (_gate)
        {
            var accounts = LauncherAccount.Accounts;
            if (accounts is null || accounts.Count == 0)
                return null;

            var match = accounts.FirstOrDefault(pair => pair.Value.Id == id);
            return string.IsNullOrEmpty(match.Key) ? null : match;
        }
    }

    public bool ActivateAccount(string uuid)
    {
        lock (_gate)
        {
            if (!(LauncherAccount.Accounts?.ContainsKey(uuid) ?? false))
                return false;

            LauncherAccount.ActiveAccountLocalId = uuid;
            return true;
        }
    }

    public void Save()
    {
        // 有意不落盘：离线与外置账号都只在本次进程内完成启动参数绑定。
    }
}
