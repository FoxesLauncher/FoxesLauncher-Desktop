using CommunityToolkit.Mvvm.Input;
using FoxesLauncher.Core.Models;

namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>设置页检测到的本机 Java 运行时列表项：展示名称与路径，并可一键填入 Java 路径。</summary>
public sealed class DetectedJavaRuntimeViewModel
{
    public DetectedJavaRuntimeViewModel(JavaRuntime runtime, Action<DetectedJavaRuntimeViewModel> use)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(use);
        DisplayName = runtime.DisplayName;
        ExecutablePath = runtime.ExecutablePath;
        MajorVersion = runtime.MajorVersion;
        UseCommand = new RelayCommand(() => use(this));
        UseAutomationName = $"使用 {DisplayName}（{ExecutablePath}）";
    }

    public string DisplayName { get; }

    public string ExecutablePath { get; }

    public int MajorVersion { get; }

    public IRelayCommand UseCommand { get; }

    /// <summary>按钮的无障碍名称：包含运行时与路径，便于区分同名版本。</summary>
    public string UseAutomationName { get; }
}
