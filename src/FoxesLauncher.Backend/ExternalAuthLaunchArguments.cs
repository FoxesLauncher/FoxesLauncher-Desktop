using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Backend;

/// <summary>构造外置登录所需的 JVM 参数：关闭 authlib-injector 日志文件，并将 Agent 指向认证服务器 API 根地址。</summary>
internal static class ExternalAuthLaunchArguments
{
    public const string NoLogFileArgument = "-Dauthlibinjector.noLogFile";

    public static IReadOnlyList<string> Build(string authlibInjectorPath, string authServer)
    {
        if (string.IsNullOrWhiteSpace(authlibInjectorPath) ||
            !Path.IsPathFullyQualified(authlibInjectorPath) ||
            authlibInjectorPath.Any(character => character == '"' || character == '=' || char.IsControl(character)))
        {
            throw new ArgumentException("authlib-injector 路径无效（必须是绝对路径，且不能包含引号、等号或控制字符）。");
        }

        var normalizedServer = ExternalAccountRules.NormalizeAuthServer(authServer);
        if (ExternalAccountRules.ValidateAuthServer(normalizedServer) is { } error)
            throw new ArgumentException(error);

        // ProjBobcat 用空格拼接 JVM 参数，路径用引号包裹以支持含空格的目录；JVM 会移除引号后解析 Agent 参数。
        return
        [
            NoLogFileArgument,
            $"-javaagent:\"{authlibInjectorPath}\"={normalizedServer}"
        ];
    }
}
