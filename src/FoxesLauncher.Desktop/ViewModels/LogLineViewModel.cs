namespace FoxesLauncher.Desktop.ViewModels;

/// <summary>启动日志面板中的一行。</summary>
public sealed class LogLineViewModel
{
    public LogLineViewModel(DateTimeOffset timestamp, string message, bool isError)
    {
        TimeText = timestamp.ToString("HH:mm:ss");
        Message = message;
        IsError = isError;
    }

    public string TimeText { get; }

    public string Message { get; }

    public bool IsError { get; }
}
