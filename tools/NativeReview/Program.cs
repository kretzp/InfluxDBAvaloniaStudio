using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using CymaticLabs.InfluxDB.Data;
using InfluxDBAvaloniaStudio.Desktop;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.Services.Profiles;
using InfluxDBAvaloniaStudio.Desktop.ViewModels;
using InfluxDBAvaloniaStudio.Desktop.ViewModels.Administration;
using InfluxDBAvaloniaStudio.Desktop.Views;
using InfluxDBAvaloniaStudio.Desktop.Tests;

internal static class Program
{
    public static string[] Options = [];
    [STAThread] public static void Main(string[] args)
    {
        Options = args;
        AppBuilder.Configure<ReviewApp>().UsePlatformDetect().WithInterFont().LogToTrace().StartWithClassicDesktopLifetime(args);
    }
}
internal sealed class ReviewApp : App
{
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        var args = Program.Options;
        string Option(string key, string fallback) { var at = Array.IndexOf(args, key); return at >= 0 && at + 1 < args.Length ? args[at + 1] : fallback; }
        var root = Path.Combine(Path.GetTempPath(), "InfluxAvaloniaNativeReview", Guid.NewGuid().ToString("N"));
        var appearance = new AppearanceService(new Preferences { Language = Option("--language", "de"), Theme = Option("--theme", "Light") }, new PreferencesStore(root));
        appearance.Apply();
        var model = new MainViewModel(appearance, new ProfileRepository(Path.Combine(root, "profiles"), CredentialVault.Create(Path.Combine(root, "profiles"))));
        var state = new AdminState();
        var server = new AdminServer(request => request.Uri.AbsolutePath == "/query" && request.Query.StartsWith("SELECT")
            ? new AdminResponse("{\"results\":[{\"series\":[{\"name\":\"weather\",\"columns\":[\"time\",\"room\",\"value\"],\"values\":[[\"2026-12-10T12:00:00Z\",\"Küche / Kitchen\",21.5],[\"2026-12-10T12:01:00Z\",\"Büro / Office\",22.75]]}]}]}") : state.Route(request));
        var generation = int.Parse(Option("--generation", "1"));
        for (var gen = 1; gen <= 3; gen++)
        {
            var connection = new InfluxDbConnection { Id = Guid.NewGuid().ToString("N"), Name = gen == 1 ? "Review · InfluxDB 1.x" : gen == 2 ? "Review · OSS 2.x" : "Review · Core 3", Endpoint = server.Endpoint,
                Generation = (InfluxGeneration)gen, Edition = (InfluxEdition)gen, AuthMode = gen == 1 ? ConnectionAuthMode.Anonymous : ConnectionAuthMode.Token, OrganizationId = "org-id" };
            if (gen > 1) connection.Token = "synthetic-native-review-token";
            var item = new ConnectionViewModel(InfluxDbClientFactory.CreateSession(connection));
            item.Resources.Add(new CatalogResource(gen == 2 ? "bucket" : "db", gen == 2 ? CatalogResourceKind.Bucket : CatalogResourceKind.Database));
            item.SelectedResource = item.Resources[0]; item.Children.Add(new CatalogResource("weather", CatalogResourceKind.Table));
            model.Connections.Add(item); if (gen == generation) model.SelectedConnection = item;
        }
        var scene = Option("--scene", "main");
        var main = new MainWindow { DataContext = model };
        if (scene is "main" or "query")
        {
            desktop.MainWindow = main;
            if (scene == "query")
            {
                var tab = new QueryTabViewModel(model.SelectedConnection!.Session, "db");
                model.Tabs.Add(tab); model.SelectedTab = tab;
            }
        }
        else if (scene == "connection") desktop.MainWindow = new ConnectionDialog(model);
        else if (scene == "profiles") desktop.MainWindow = new ProfileManagerWindow(model);
        else
        {
            var admin = new AdministrationViewModel(model.SelectedConnection!.Session, "db") { Measurement = "weather", Username = "reader", Tag = "room" };
            if (scene is "input" or "confirm" or "user")
            {
                admin.SelectedSection = admin.Sections.Single(s => s.Kind == (scene == "user" ? AdminSectionKind.Users : generation == 1 ? AdminSectionKind.ContinuousQueries : generation == 2 ? AdminSectionKind.Buckets : AdminSectionKind.CoreDatabases));
                var form = admin.BuildForm(AdminActionKind.Create);
                foreach (var input in form.Inputs) if (input.Key == "name") input.Value = "review_resource";
                if (scene is "input" or "user") desktop.MainWindow = new AdminInputDialog(form, values => admin.Prepare(AdminActionKind.Create, values));
                else
                {
                    if (generation == 1) { form.Inputs.Single(i => i.Key == "source").Value = "weather"; form.Inputs.Single(i => i.Key == "destination").Value = "archive"; }
                    desktop.MainWindow = new AdminConfirmationDialog(admin.Prepare(AdminActionKind.Create, form.Snapshot()));
                }
                desktop.Exit += (_, _) => { form.Dispose(); admin.Dispose(); };
            }
            else desktop.MainWindow = new AdministrationWindow { DataContext = admin };
        }
        if (scene == "profiles") desktop.Startup += async (_, _) => await model.LoadProfilesAsync();
        if (Option("--minimum", "false") == "true") { desktop.MainWindow.Width = desktop.MainWindow.MinWidth; desktop.MainWindow.Height = desktop.MainWindow.MinHeight; }
        desktop.MainWindow.Title += $" [Review:{scene}:V{generation}:{Option("--language", "de")}:{Option("--theme", "Light")}]";
        desktop.Exit += (_, _) => { model.Dispose(); server.Dispose(); };
    }
}
