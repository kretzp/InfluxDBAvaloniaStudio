using Avalonia.Controls;
using Avalonia.Interactivity;
using InfluxDBAvaloniaStudio.Desktop.ViewModels;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.Services.Profiles;

namespace InfluxDBAvaloniaStudio.Desktop.Views;

public partial class ConnectionDialog : Window
{
    private readonly MainViewModel? main;
    private readonly ConnectionDraft draft;
    public ConnectionDialog() : this(null, null) { }
    public ConnectionDialog(MainViewModel? main, SavedProfile? profile = null, LocalizedStatus? reason = null)
    {
        this.main = main;
        draft = profile is null ? new ConnectionDraft() : new ConnectionDraft(profile);
        if (main is not null) draft.ConnectionResolver = main.ResolveDraftAsync;
        InitializeComponent(); DataContext = draft;
        if (reason is not null) draft.Message.Set(_ => reason.Value);
        Closed += (_, _) => draft.Dispose();
        Closing += (_, e) => { if (draft.IsBusy) e.Cancel = true; };
    }
    private void Cancel(object? sender, RoutedEventArgs e) => Close();
    private async void Save(object? sender, RoutedEventArgs e) => await SaveAsync(false);
    private async void Connect(object? sender, RoutedEventArgs e) => await SaveAsync(true);
    private async Task SaveAsync(bool connect)
    {
        if (main is null || draft.IsBusy) return;
        draft.IsBusy = true; draft.Message.Set("Working");
        try
        {
            // Resolve first: opting out of persistence can delete the previous stored secret after the save.
            var resolved = connect ? await main.ResolveDraftAsync(draft) : null;
            if (!await main.SaveProfileAsync(draft)) return;
            if (!connect || await main.ConnectAsync(draft, resolved))
            {
                draft.IsBusy = false; Close();
            }
        }
        catch (Exception ex) { ProfileErrors.Set(draft.Message, ex, draft.Secret); }
        finally { draft.IsBusy = false; }
    }
}
