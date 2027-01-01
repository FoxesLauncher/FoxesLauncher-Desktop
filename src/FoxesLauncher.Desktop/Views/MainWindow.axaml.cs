using Avalonia.Controls;
using FoxesLauncher.Desktop.ViewModels;

namespace FoxesLauncher.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        if (DataContext is MainWindowViewModel viewModel)
            await viewModel.InitializeAsync();
    }
}
