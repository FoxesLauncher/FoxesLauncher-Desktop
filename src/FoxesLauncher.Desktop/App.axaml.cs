using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using FoxesLauncher.Desktop.ViewModels;
using FoxesLauncher.Desktop.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace FoxesLauncher.Desktop;

public partial class App : Application
{
    private IHost? _host;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _host = AppHost.Create(desktop.Args ?? []);
            var viewModel = _host.Services.GetRequiredService<MainWindowViewModel>();

            desktop.MainWindow = new MainWindow
            {
                DataContext = viewModel
            };

            desktop.Exit += OnDesktopExit;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void OnDesktopExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        if (_host is null)
            return;

        var host = _host;
        _host = null;

        Log.Information("FoxesLauncher 正在退出");
        try
        {
            host.StopAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
            host.Dispose();
        }
        catch (Exception exception)
        {
            Log.Error(exception, "关闭应用宿主时出现错误");
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}