using System.Collections.ObjectModel;
using InfluxDBAvaloniaStudio.Desktop.Services.Profiles;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CymaticLabs.InfluxDB.Data;
using InfluxDBAvaloniaStudio.Desktop.Services;

namespace InfluxDBAvaloniaStudio.Desktop.ViewModels;

public sealed partial class ConnectionViewModel : ObservableObject, IDisposable
{
    public IInfluxSession Session { get; }
    public ConnectionViewModel(IInfluxSession session)
    {
        Session = session;
        Children.CollectionChanged += (_, _) => OnPropertyChanged(nameof(FilteredChildren));
    }
    public string Name => Session.Connection.Name;
    public string Endpoint => Session.Connection.Endpoint;
    public string Generation => Session.Profile.Generation switch { InfluxGeneration.V1 => "1.x", InfluxGeneration.V2 => "OSS 2.x", _ => "Core 3" };
    public ObservableCollection<CatalogResource> Resources { get; } = [];
    public ObservableCollection<CatalogResource> Children { get; } = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(FilteredChildren))] private string schemaSearch = "";
    public IEnumerable<CatalogResource> FilteredChildren => Children.Where(child =>
        child.Name.Contains(SchemaSearch?.Trim() ?? "", StringComparison.OrdinalIgnoreCase));
    [ObservableProperty] private CatalogResource? selectedResource;
    partial void OnSelectedResourceChanged(CatalogResource? value) => Children.Clear();
    public void Dispose() => Session.Dispose();
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    public Localizer Text => Localizer.Current;
    public AppearanceService Appearance { get; }
    public ObservableCollection<ConnectionViewModel> Connections { get; } = [];
    public ObservableCollection<QueryTabViewModel> Tabs { get; } = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAdminister))] private ConnectionViewModel? selectedConnection;
    [ObservableProperty] private QueryTabViewModel? selectedTab;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanManageProfiles)), NotifyPropertyChangedFor(nameof(CanUseProfile)), NotifyPropertyChangedFor(nameof(CanAdminister))] private bool isBusy;
    public LocalizedStatus Message { get; } = new();
    public bool CanAdminister => !IsBusy && SelectedConnection is not null;
    public bool IsSessionActive(IInfluxSession session) => !disposed && Connections.Any(c => c.Session == session);
    public bool HasTabs => Tabs.Count > 0;
    public bool HasNoTabs => !HasTabs;
    private bool disposed;

    public MainViewModel(AppearanceService appearance, ProfileRepository? profiles = null)
    {
        Appearance = appearance; profileRepository = profiles;
        Message.Set(appearance.LoadError is null ? "Ready" : "LoadFailed");
        Tabs.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(HasTabs)); OnPropertyChanged(nameof(HasNoTabs)); };
    }

    public async Task<bool> ConnectAsync(ConnectionDraft draft, InfluxDbConnection? resolved = null)
    {
        if (IsBusy || disposed) return false;
        IsBusy = true;
        IInfluxSession? session = null;
        InfluxDbConnection? connection = null;
        try
        {
            connection = resolved ?? await ResolveDraftAsync(draft);
            var existing = Connections.FirstOrDefault(c => c.Session.Connection.Id == connection.Id);
            if (existing is not null) { SelectedConnection = existing; Message.Set("Connected"); return true; }
            session = InfluxDbClientFactory.CreateSession(connection);
            var resources = await Task.Run(async () =>
            {
                var catalog = (await session.Catalog.ListResourcesAsync()).ToArray();
                if (connection.Generation == InfluxGeneration.V2 && !string.IsNullOrWhiteSpace(connection.Bucket))
                {
                    using var probe = await session.Queries.ExecuteAsync(new QueryRequest(null, "import \"array\"\narray.from(rows: [{ok: true}])", QueryLanguage.Flux, previewRowLimit: 0, maxCacheBytes: 1024 * 1024), profileLifetime.Token);
                }
                else if (connection.Generation == InfluxGeneration.V3 && !string.IsNullOrWhiteSpace(connection.Database))
                {
                    using var probe = await session.Queries.ExecuteAsync(new QueryRequest(connection.Database, "SELECT 1 AS ok", QueryLanguage.Sql, previewRowLimit: 0, maxCacheBytes: 1024 * 1024), profileLifetime.Token);
                }
                return catalog;
            });
            if (disposed) { session.Dispose(); return false; }
            var item = new ConnectionViewModel(session);
            foreach (var resource in resources) item.Resources.Add(resource);
            item.SelectedResource = item.Resources.FirstOrDefault();
            Connections.Add(item); SelectedConnection = item;
            Message.Set("Connected");
            return true;
        }
        catch (Exception ex)
        {
            session?.Dispose();
            ProfileErrors.Set(draft.Message, ex, draft.Secret, connection?.Token, connection?.Password);
            return false;
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void NewQuery()
    {
        if (SelectedConnection?.SelectedResource is not { } resource) { Message.Set("ChooseResource"); return; }
        var tab = new QueryTabViewModel(SelectedConnection.Session, resource.Name);
        Tabs.Add(tab); SelectedTab = tab;
    }

    [RelayCommand]
    private async Task QuerySchemaAsync(CatalogResource? schema)
    {
        var connection = SelectedConnection;
        if (disposed || IsBusy || connection?.SelectedResource is not { } resource || schema is null
            || !connection.Children.Contains(schema)
            || schema.Kind is not (CatalogResourceKind.Measurement or CatalogResourceKind.Table)) return;

        var tab = new QueryTabViewModel(connection.Session, resource.Name);
        tab.QueryText = connection.Session.Profile.Generation switch
        {
            InfluxGeneration.V2 => $"from(bucket: {V2Session.FluxString(resource.Name)})\n  |> range(start: -1h)\n  |> filter(fn: (r) => r._measurement == {V2Session.FluxString(schema.Name)})\n  |> limit(n: 100)",
            InfluxGeneration.V3 => "SELECT * FROM \"" + schema.Name.Replace("\"", "\"\"") + "\" LIMIT 100",
            _ => "SELECT * FROM \"" + schema.Name.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\" LIMIT 100"
        };
        Tabs.Add(tab); SelectedTab = tab;
        await tab.RunCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private async Task LoadSchemaAsync()
    {
        var connection = SelectedConnection;
        if (connection?.SelectedResource is not { } resource || IsBusy) return;
        IsBusy = true;
        try
        {
            var children = (await Task.Run(() => connection.Session.Catalog.ListChildrenAsync(resource))).ToArray();
            if (disposed || !Connections.Contains(connection) || connection.SelectedResource != resource) return;
            connection.Children.Clear();
            foreach (var child in children) connection.Children.Add(child);
            Message.Set("Ready");
        }
        catch (Exception ex) { Message.Set("Error", ErrorText.Safe(ex, connection.Session.Connection.Token, connection.Session.Connection.Password)); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void CloseTab(QueryTabViewModel? tab)
    {
        if (tab is null) return;
        tab.Dispose(); Tabs.Remove(tab); SelectedTab = Tabs.LastOrDefault();
    }

    [RelayCommand]
    private void Disconnect()
    {
        if (SelectedConnection is not { } connection || IsBusy) return;
        foreach (var tab in Tabs.Where(t => t.Session == connection.Session).ToArray()) CloseTab(tab);
        Connections.Remove(connection); connection.Dispose(); SelectedConnection = Connections.FirstOrDefault();
        Message.Set("Disconnected");
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true; profileLifetime.Cancel();
        foreach (var tab in Tabs) tab.Dispose();
        foreach (var connection in Connections) connection.Dispose();
        Message.Dispose(); Appearance.Dispose();
    }
}
