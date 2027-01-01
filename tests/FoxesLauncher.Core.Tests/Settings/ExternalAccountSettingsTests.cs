using FoxesLauncher.Core.Models;
using FoxesLauncher.Core.Settings;

namespace FoxesLauncher.Core.Tests.Settings;

public sealed class ExternalAccountSettingsTests
{
    private static LauncherSettings CreateSettings() =>
        LauncherSettings.CreateDefault(Path.Combine(Path.GetTempPath(), "foxes-external-account-tests", "game"));

    [Fact]
    public void Validate_ExternalAccount_WithHttpsServerAndEmail_IsValid()
    {
        var settings = CreateSettings() with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "https://littleskin.cn/api/yggdrasil/",
            ExternalEmail = "player@example.com"
        };

        Assert.Empty(LauncherSettingsValidator.Validate(settings));
    }

    [Fact]
    public void Validate_ExternalAccount_WithLoopbackHttpAndUsername_IsValid()
    {
        var settings = CreateSettings() with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "http://127.0.0.1:18766/",
            ExternalEmail = "Foxes_Player"
        };

        Assert.Empty(LauncherSettingsValidator.Validate(settings));
    }

    [Fact]
    public void Validate_ExternalAccount_WithMissingOrUnsafeServerAndEmail_IsRejected()
    {
        var settings = CreateSettings() with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "http://example.com/api/yggdrasil",
            ExternalEmail = "bad name"
        };

        var errors = LauncherSettingsValidator.Validate(settings);

        Assert.Contains(errors, error => error.Contains("HTTPS", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("邮箱/用户名", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_ExternalAccount_IgnoresOfflinePlayerName()
    {
        var settings = CreateSettings() with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            PlayerName = "bad name",
            ExternalAuthServer = "https://example.com/api/yggdrasil",
            ExternalEmail = "player@example.com"
        };

        Assert.Empty(LauncherSettingsValidator.Validate(settings));
    }

    [Fact]
    public void Validate_OfflineAccount_WithInvalidPlayerName_IsRejected()
    {
        var settings = CreateSettings() with { PlayerName = "bad name" };

        var errors = LauncherSettingsValidator.Validate(settings);

        Assert.Contains(errors, error => error.Contains("离线玩家名", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_OfflineAccount_IgnoresExternalFields()
    {
        var settings = CreateSettings() with
        {
            AccountMode = AccountMode.Offline,
            ExternalAuthServer = "http://example.com/not-https",
            ExternalEmail = "bad name"
        };

        Assert.Empty(LauncherSettingsValidator.Validate(settings));
    }

    [Fact]
    public void Normalize_TrimsExternalFields()
    {
        var settings = CreateSettings() with
        {
            AccountMode = AccountMode.ExternalYggdrasil,
            ExternalAuthServer = "  https://example.com/api/yggdrasil/  ",
            ExternalEmail = "  player@example.com  "
        };

        var normalized = LauncherSettingsValidator.Normalize(settings);

        Assert.Equal("https://example.com/api/yggdrasil", normalized.ExternalAuthServer);
        Assert.Equal("player@example.com", normalized.ExternalEmail);
    }
}
