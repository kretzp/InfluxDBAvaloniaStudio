using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CymaticLabs.InfluxDB.Data;
using InfluxDBAvaloniaStudio.Desktop.Services;

namespace InfluxDBAvaloniaStudio.Desktop.ViewModels;

public sealed partial class QueryTabViewModel : ObservableObject, IDisposable
{
    public Localizer Text => Localizer.Current;
    public IInfluxSession Session { get; }
    public string Resource { get; }
    public string Title => $"{Session.Connection.Name} / {Resource}";
    public QueryLanguage[] Languages { get; }
    public ObservableCollection<QueryTable> Tables { get; } = [];
    [ObservableProperty] private QueryLanguage selectedLanguage;
    [ObservableProperty] private string queryText;
    [ObservableProperty] private QueryTable? selectedTable;
    [ObservableProperty] private bool isBusy;
    public LocalizedStatus Message { get; } = new();
    [ObservableProperty] private string search = "";
    public bool CanRun => !IsBusy;
    public bool CanExport => !IsBusy && result is not null;
    private CancellationTokenSource? cancellation;
    private QueryResult? result;
    private bool disposed;

    public QueryTabViewModel(IInfluxSession session, string resource)
    {
        Session = session; Resource = resource;
        Languages = session.Queries.SupportedLanguages.ToArray();
        selectedLanguage = session.Profile.Generation == InfluxGeneration.V3 ? QueryLanguage.Sql
            : session.Profile.Generation == InfluxGeneration.V2 ? QueryLanguage.Flux : QueryLanguage.InfluxQL;
        queryText = selectedLanguage == QueryLanguage.Flux
            ? $"from(bucket: {System.Text.Json.JsonSerializer.Serialize(resource)})\n  |> range(start: -1h)\n  |> limit(n: 100)"
            : selectedLanguage == QueryLanguage.Sql ? "SELECT * FROM \"table_name\" LIMIT 100" : "SHOW MEASUREMENTS";
    }
    partial void OnIsBusyChanged(bool value) { OnPropertyChanged(nameof(CanRun)); OnPropertyChanged(nameof(CanExport)); }

    [RelayCommand]
    private async Task RunAsync()
    {
        if (disposed || IsBusy) return;
        if (string.IsNullOrWhiteSpace(QueryText)) { Message.Set("QueryRequired"); return; }
        IsBusy = true; Message.Set("Working");
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        var clock = Stopwatch.StartNew();
        var text = QueryText; var language = SelectedLanguage;
        try
        {
            var next = await Task.Run(() => Session.Queries.ExecuteAsync(new QueryRequest(Resource, text, language), token), token);
            if (disposed || token.IsCancellationRequested) { next.Dispose(); return; }
            Tables.Clear(); SelectedTable = null; result?.Dispose(); result = next;
            foreach (var table in next.Tables) Tables.Add(table);
            SelectedTable = Tables.FirstOrDefault();
            var seconds = clock.Elapsed.TotalSeconds;
            Message.Set(t => $"{next.PreviewCount:N0} / {next.RowCount:N0} {t["Rows"]} · {next.Tables.Count} {t["Tables"]} · {seconds:N2} s" + (next.ServerPartial ? " · " + t["Partial"] : ""));
        }
        catch (OperationCanceledException) { if (!disposed) Message.Set("Cancelled"); }
        catch (Exception ex) { if (!disposed) Message.Set("Error", ErrorText.Safe(ex, Session.Connection.Token, Session.Connection.Password)); }
        finally { IsBusy = false; cancellation.Dispose(); cancellation = null; if (disposed) { result?.Dispose(); result = null; } OnPropertyChanged(nameof(CanExport)); }
    }
    [RelayCommand] private void Cancel() => cancellation?.Cancel();

    public async Task ExportAsync(string path, bool csv)
    {
        if (!CanExport || result is null || csv && SelectedTable is null) return;
        IsBusy = true;
        cancellation = new CancellationTokenSource();
        var current = result; var table = SelectedTable; var token = cancellation.Token;
        try
        {
            await Task.Run(() => QueryExporter.WriteFileAsync(path, async (writer, ct) =>
            {
                if (csv) await QueryExporter.WriteCsvAsync(writer, table!, table!.ReadRows(ct), token: ct);
                else QueryExporter.WriteJsonBundle(writer, current, ct);
            }, token), token);
            if (!disposed) Message.Set("Exported");
        }
        catch (OperationCanceledException) { if (!disposed) Message.Set("Cancelled"); }
        catch (Exception ex) { if (!disposed) Message.Set("Error", ErrorText.Safe(ex, Session.Connection.Token, Session.Connection.Password)); }
        finally
        {
            cancellation.Dispose(); cancellation = null; IsBusy = false;
            if (disposed) { result?.Dispose(); result = null; }
        }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; cancellation?.Cancel(); Message.Dispose();
        if (!IsBusy) { result?.Dispose(); result = null; }
    }
}
