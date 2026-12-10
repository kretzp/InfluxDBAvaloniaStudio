using Avalonia.Controls;
using Avalonia.Interactivity;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.Services.Administration;

namespace InfluxDBAvaloniaStudio.Desktop.Views;

public partial class AdminConfirmationDialog : Window
{
    public Localizer Text => Localizer.Current;
    public string ActionKey { get; private set; } = "AdminConfirm";
    public string ActionLabel => Text[ActionKey];
    public string Context { get; private set; } = "";
    public string Target { get; private set; } = "";
    public string Changes { get; private set; } = "";
    public AdminConfirmationDialog() { InitializeComponent(); DataContext = this; }
    public AdminConfirmationDialog(PendingAdminMutation pending) : this()
    { ActionKey = pending.ActionKey; Context = pending.Context; Target = pending.Target; Changes = pending.Changes; DataContext = null; DataContext = this; }
    private void Cancel(object? sender, RoutedEventArgs e) => Close(false);
    private void Apply(object? sender, RoutedEventArgs e) => Close(true);
}
