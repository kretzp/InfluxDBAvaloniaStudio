using Avalonia.Controls;
using Avalonia.Interactivity;
using InfluxDBAvaloniaStudio.Desktop.ViewModels;

namespace InfluxDBAvaloniaStudio.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Opened += async (_, _) => { if (DataContext is MainViewModel model) await model.LoadProfilesAsync(); };
    }
    private async void Administration(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel model || model.SelectedConnection is not { } connection) return;
        var admin = new ViewModels.Administration.AdministrationViewModel(connection.Session, connection.SelectedResource?.Name, () => model.IsSessionActive(connection.Session));
        await new AdministrationWindow { DataContext = admin }.ShowDialog(this);
    }
    private async void ManageProfiles(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel model) await new ProfileManagerWindow(model).ShowDialog(this);
    }
    private async void AddConnection(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel model || !model.CanManageProfiles) return;
        await new ConnectionDialog(model).ShowDialog(this);
    }
}
