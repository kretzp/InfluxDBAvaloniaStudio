using Avalonia.Controls;
using Avalonia.Interactivity;
using InfluxDBAvaloniaStudio.Desktop.Services.Administration;
using InfluxDBAvaloniaStudio.Desktop.ViewModels.Administration;

namespace InfluxDBAvaloniaStudio.Desktop.Views;

public partial class AdministrationWindow : Window
{
    public AdministrationWindow()
    {
        InitializeComponent();
        Opened += async (_, _) => { if (DataContext is AdministrationViewModel model) await model.RefreshAsync(); };
        Closing += (_, args) => { if (DataContext is AdministrationViewModel { IsBusy: true } model) { args.Cancel = true; model.Message.Set("AdminWait"); } };
        Closed += (_, _) => (DataContext as AdministrationViewModel)?.Dispose();
    }
    private async void SectionChanged(object? sender, SelectionChangedEventArgs e)
    { if (DataContext is AdministrationViewModel model) await model.RefreshAsync(); }
    private async void Refresh(object? sender, RoutedEventArgs e)
    { if (DataContext is AdministrationViewModel model) await model.RefreshAsync(); }
    private void CloseWindow(object? sender, RoutedEventArgs e) => Close();
    private async void Action(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not AdministrationViewModel model || sender is not Button { DataContext: AdminActionItem action } || !model.CanAction(action.Kind)) return;
        try
        {
            using var form = model.BuildForm(action.Kind);
            using var pending = form.Inputs.Count == 0 ? model.Prepare(action.Kind, new Dictionary<string, string>())
                : await new AdminInputDialog(form, values => model.Prepare(action.Kind, values)).ShowDialog<PendingAdminMutation?>(this);
            if (pending is null) return;
            var confirmed = await new AdminConfirmationDialog(pending).ShowDialog<bool>(this);
            await model.ExecuteConfirmedAsync(pending, confirmed);
        }
        catch (Exception ex)
        {
            if (ex is AdminValidationException validation) model.Message.Set(validation.Key);
            else model.Message.Set("AdminFailed", ViewModels.ErrorText.Safe(ex, model.Session.Connection.Password, model.Session.Connection.Token));
        }
    }
}
