using Avalonia.Controls;
using Avalonia.Interactivity;
using InfluxDBAvaloniaStudio.Desktop.ViewModels;

namespace InfluxDBAvaloniaStudio.Desktop.Views;

public partial class ProfileManagerWindow : Window
{
    public ProfileManagerWindow() => InitializeComponent();
    public ProfileManagerWindow(MainViewModel main) : this() => DataContext = main;
    private async void AddProfile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel { CanManageProfiles: true } main) await new ConnectionDialog(main).ShowDialog(this);
    }
    private async void EditProfile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel { CanManageProfiles: true, SelectedProfile: { } profile } main)
            await new ConnectionDialog(main, profile).ShowDialog(this);
    }
    private async void ConnectProfile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel { CanManageProfiles: true, SelectedProfile: { } profile } main) return;
        if (await main.ConnectProfileAsync(profile)) Close();
        else await new ConnectionDialog(main, profile, main.Message).ShowDialog(this);
    }
    private async void DeleteProfile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel { CanManageProfiles: true, SelectedProfile: { } profile } main) return;
        if (await new DeleteProfileDialog(profile.Name, profile.Endpoint).ShowDialog<bool>(this)) await main.DeleteProfileAsync(profile);
    }
    private void CloseWindow(object? sender, RoutedEventArgs e) => Close();
}
