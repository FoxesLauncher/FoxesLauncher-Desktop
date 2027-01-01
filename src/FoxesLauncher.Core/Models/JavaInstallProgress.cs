namespace FoxesLauncher.Core.Models;

/// <summary>Java 运行时下载/安装进度。</summary>
public sealed record JavaInstallProgress(double Fraction, string Message);
