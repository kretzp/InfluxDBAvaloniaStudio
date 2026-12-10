using Avalonia.Controls;
using Avalonia.Interactivity;
using InfluxDBAvaloniaStudio.Desktop.Services;

namespace InfluxDBAvaloniaStudio.Desktop.Views;

public partial class DeleteProfileDialog : Window
{
    public Localizer Text => Localizer.Current;
    public string ProfileName { get; } = "";
    public string Endpoint { get; } = "";
    public DeleteProfileDialog() { InitializeComponent(); DataContext = this; }
    public DeleteProfileDialog(string name, string endpoint) : this() { ProfileName = name; Endpoint = endpoint; DataContext = null; DataContext = this; }
    private void Cancel(object? sender, RoutedEventArgs e) => Close(false);
    private void Confirm(object? sender, RoutedEventArgs e) => Close(true);
}
