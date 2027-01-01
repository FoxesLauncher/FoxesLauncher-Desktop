using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>设置页账号类型下拉选项。</summary>
public sealed record AccountModeOption(AccountMode Mode, string Label, string Description)
{
    public override string ToString() => Label;
}
