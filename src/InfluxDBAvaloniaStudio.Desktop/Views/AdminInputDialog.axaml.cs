using Avalonia.Controls;
using Avalonia.Interactivity;
using InfluxDBAvaloniaStudio.Desktop.Services.Administration;
using InfluxDBAvaloniaStudio.Desktop.ViewModels.Administration;

namespace InfluxDBAvaloniaStudio.Desktop.Views;

public partial class AdminInputDialog : Window
{
    private readonly Func<IReadOnlyDictionary<string, string>, PendingAdminMutation>? prepare;
    public AdminInputDialog() => InitializeComponent();
    public AdminInputDialog(AdminForm form, Func<IReadOnlyDictionary<string, string>, PendingAdminMutation> prepare) : this() { DataContext = form; this.prepare = prepare; Height = Math.Clamp(210 + form.Inputs.Sum(i => i.IsMultiline ? 150 : 80), 360, 730); }
    private void Cancel(object? sender, RoutedEventArgs e) => Close(null);
    private void Review(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not AdminForm form || prepare is null) return;
        try { Close(prepare(form.Snapshot())); }
        catch (AdminValidationException ex) { form.Message.Set(ex.Key); }
        catch { form.Message.Set("AdminRequired"); }
    }
}
