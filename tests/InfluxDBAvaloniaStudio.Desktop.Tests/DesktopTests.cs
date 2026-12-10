using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.Controls;
using Avalonia.VisualTree;
using InfluxDBAvaloniaStudio.Desktop;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.ViewModels;
using InfluxDBAvaloniaStudio.Desktop.Views;
using CymaticLabs.InfluxDB.Data;
using Xunit;
using CymaticLabs.InfluxDB.Studio.Tests;

[assembly: AvaloniaTestApplication(typeof(InfluxDBAvaloniaStudio.Desktop.Tests.TestApplication))]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace InfluxDBAvaloniaStudio.Desktop.Tests;

public static class TestApplication
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

public sealed class DesktopTests
{
    [AvaloniaTheory]
    [InlineData("de", "Light", "Verbindungen")]
    [InlineData("de", "Dark", "Verbindungen")]
    [InlineData("en", "Light", "Connections")]
    [InlineData("en", "Dark", "Connections")]
    public void Shell_and_dialog_render_in_both_languages_and_themes(string language, string theme, string expected)
    {
        var root = Path.Combine(Path.GetTempPath(), "influx-ui-" + Guid.NewGuid().ToString("N"));
        var appearance = new AppearanceService(new Preferences { Language = language, Theme = theme }, new PreferencesStore(root));
        appearance.Apply();
        using var model = new MainViewModel(appearance);
        var window = new MainWindow { DataContext = model };
        window.Show(); Dispatcher.UIThread.RunJobs();
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == expected);
        Assert.Equal(theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light, window.ActualThemeVariant);
        var dialog = new ConnectionDialog(model);
        dialog.Show(window); Dispatcher.UIThread.RunJobs();
        Assert.Equal(Localizer.Current["ConnectionSettings"], dialog.Title);
        dialog.Close(); window.Close();
    }

    [AvaloniaFact]
    public void Language_switch_updates_an_existing_window_and_theme_choices_survive_restart()
    {
        var root = Path.Combine(Path.GetTempPath(), "influx-preferences-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new PreferencesStore(root);
            var appearance = new AppearanceService(new Preferences { Language = "en" }, store);
            appearance.Apply();
            using var model = new MainViewModel(appearance);
            var window = new MainWindow { DataContext = model }; window.Show();
            appearance.LanguageIndex = 1; appearance.ThemeIndex = 2;
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Verbindungen");
            Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
            Assert.Equal("Bereit", model.Message.Value);
            appearance.LanguageIndex = 2; Dispatcher.UIThread.RunJobs();
            Assert.Equal("Ready", model.Message.Value);
            Assert.Equal("Dark", appearance.ThemeOptions[2].Label);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Dark");
            appearance.LanguageIndex = 1;
            Assert.Equal("de", store.Load().Language); Assert.Equal("Dark", store.Load().Theme);
            appearance.ThemeIndex = 0;
            Assert.Equal(ThemeVariant.Default, Application.Current!.RequestedThemeVariant);
            window.Close();
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void Changing_connection_identity_clears_the_draft_secret()
    {
        var draft = new ConnectionDraft { Name = "test", Secret = "test-only" };
        draft.Endpoint = "http://localhost:8181"; Assert.Empty(draft.Secret);
        draft.Secret = "test-only"; draft.GenerationIndex = 2; Assert.Empty(draft.Secret);
        draft.Secret = "test-only"; draft.Organization = "another"; Assert.Empty(draft.Secret);
        draft.Secret = "test-only"; draft.Username = "another"; Assert.Empty(draft.Secret);
    }

    [Fact]
    public void Corrupt_preferences_are_preserved_and_defaulted()
    {
        var root = Path.Combine(Path.GetTempPath(), "influx-preferences-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root); var file = Path.Combine(root, "preferences.json");
            File.WriteAllText(file, "broken"); var store = new PreferencesStore(root);
            Assert.Equal("System", store.Load().Theme); Assert.NotNull(store.LoadError);
            Assert.Equal("broken", File.ReadAllText(file));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [AvaloniaFact]
    public async Task Query_tabs_keep_their_own_session_and_dispose_results_when_closed()
    {
        using var server = new FixtureServer("query.json");
        using var session = (V1Session)server.Client();
        using var tab = new QueryTabViewModel(session, "db");
        var view = new QueryView { DataContext = tab };
        var window = new Window { Content = view }; window.Show();
        await tab.RunCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(session, tab.Session); Assert.Equal(2, tab.Tables.Count);
        Assert.Contains(view.GetVisualDescendants(), control => control is DataGrid);
        var grid = view.GetVisualDescendants().OfType<DataGrid>().Single();
        Assert.Equal(tab.SelectedTable!.Columns.Count, grid.Columns.Count); Assert.NotEmpty(grid.ItemsSource.Cast<object>());
        grid.Columns[1].Sort(System.ComponentModel.ListSortDirection.Descending);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(22.5, Convert.ToDouble(grid.CollectionView.Cast<ResultRow>().First()[1]));
        tab.Search = "absent"; Assert.Empty(grid.ItemsSource.Cast<object>());
        var table = tab.SelectedTable!;
        tab.Dispose(); Assert.Throws<ObjectDisposedException>(() => table.ReadRows().ToArray());
        window.Close();
    }
    [AvaloniaFact]
    public async Task Changing_the_selected_connection_does_not_retarget_an_open_query_and_export_uses_all_cached_rows()
    {
        const string flux = "#datatype,string,long,string\n#group,false,false,false\n#default,_result,,\n,result,table,value\n,,0,first\n,,0,second\n";
        using var v2server = new FixtureServer(null, bodyOverride: flux);
        using var v3server = new FixtureServer(null, bodyOverride: "[{\"value\":42}]");
        using var appearance = new AppearanceService(new Preferences(), new PreferencesStore());
        using var main = new MainViewModel(appearance);
        using var v2draft = new ConnectionDraft { GenerationIndex = 1, Name = "OSS", Endpoint = "http://127.0.0.1:" + v2server.Port, Organization = "test", Bucket = "bucket", Secret = "fixture-only" };
        using var v3draft = new ConnectionDraft { GenerationIndex = 2, Name = "Core", Endpoint = "http://127.0.0.1:" + v3server.Port, Database = "database", Secret = "fixture-only" };
        Assert.True(await main.ConnectAsync(v2draft));
        main.NewQueryCommand.Execute(null); var first = main.SelectedTab!;
        Assert.True(await main.ConnectAsync(v3draft));
        main.NewQueryCommand.Execute(null); var second = main.SelectedTab!;
        await first.RunCommand.ExecuteAsync(null); await second.RunCommand.ExecuteAsync(null);
        Assert.Equal(InfluxGeneration.V2, first.Session.Profile.Generation);
        Assert.Equal(InfluxGeneration.V3, second.Session.Profile.Generation);
        Assert.Equal(2, first.SelectedTable!.RowCount); Assert.Single(second.Tables);
        Assert.Contains("POST /api/v2/query", v2server.Request());
        Assert.Contains("POST /api/v3/query_sql", v3server.Request());
        var requestsBeforeExport = v2server.Requests.Count;
        first.Search = "first";
        var directory = Path.Combine(Path.GetTempPath(), "influx-export-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(directory);
            var file = Path.Combine(directory, "results.json");
            await first.ExportAsync(file, false);
            var json = File.ReadAllText(file); Assert.Contains("first", json); Assert.Contains("second", json);
            Assert.Equal(requestsBeforeExport, v2server.Requests.Count);
            main.DisconnectCommand.Execute(null);
            Assert.Single(main.Tabs); Assert.Same(first, main.SelectedTab);
            await first.RunCommand.ExecuteAsync(null); Assert.Equal(2, first.SelectedTable.RowCount);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [AvaloniaFact]
    public async Task Closing_a_running_query_cancels_the_response_and_does_not_publish_late_results()
    {
        using var server = new FixtureServer("query.json", bodyDelay: 3000);
        using var session = (V1Session)server.Client();
        using var tab = new QueryTabViewModel(session, "db");
        var running = tab.RunCommand.ExecuteAsync(null);
        tab.Dispose(); await running;
        Assert.Empty(tab.Tables); Assert.False(tab.CanExport);
    }
    [Fact]
    public void Table_sort_preserves_large_integer_precision_and_fractional_timestamp_order()
    {
        var comparer = QueryValueComparer.Instance;
        Assert.True(comparer.Compare(QueryValue.From(9007199254740993L), QueryValue.From(9007199254740992d)) > 0);
        Assert.True(comparer.Compare(QueryValue.From(ulong.MaxValue), QueryValue.From(long.MaxValue)) > 0);
        Assert.True(comparer.Compare(QueryValue.From(1.25m), QueryValue.From(1.5d)) < 0);
        QueryTimestamp.TryParse("2026-01-01T00:00:00Z", out var whole);
        QueryTimestamp.TryParse("2026-01-01T00:00:00.000000001Z", out var fractional);
        Assert.True(comparer.Compare(QueryValue.From(whole), QueryValue.From(fractional)) < 0);
        Assert.True(comparer.Compare(QueryValue.From(null), QueryValue.From(0L)) < 0);
        Assert.True(comparer.Compare(QueryValue.From(System.Numerics.BigInteger.Pow(10, 400)), QueryValue.From(double.PositiveInfinity)) < 0);
    }
}
