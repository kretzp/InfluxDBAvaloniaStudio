using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using InfluxDBAvaloniaStudio.Desktop.Views;
using CymaticLabs.InfluxDB.Data;
using CymaticLabs.InfluxDB.Studio.Tests;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.ViewModels;
using Xunit;

namespace InfluxDBAvaloniaStudio.Desktop.Tests;

public sealed class SchemaQueryTests
{
    [AvaloniaTheory]
    [InlineData(InfluxGeneration.V1)]
    [InlineData(InfluxGeneration.V2)]
    [InlineData(InfluxGeneration.V3)]
    public async Task Schema_query_executes_on_its_resource_and_preserves_existing_editor(InfluxGeneration generation)
    {
        var body = generation == InfluxGeneration.V1
            ? "{\"results\":[{\"series\":[{\"name\":\"weather\",\"columns\":[\"value\"],\"values\":[[42]]}]}]}"
            : generation == InfluxGeneration.V2
                ? "#datatype,string,long,long\n#group,false,false,false\n#default,_result,,\n,result,table,value\n,,0,42\n"
                : "[{\"value\":42}]";
        using var server = new FixtureServer(null, bodyOverride: body);
        var connection = new InfluxDbConnection
        {
            Id = "schema-test", Name = "Schema test", Endpoint = "http://127.0.0.1:" + server.Port,
            Generation = generation,
            Edition = generation == InfluxGeneration.V1 ? InfluxEdition.LegacyV1
                : generation == InfluxGeneration.V2 ? InfluxEdition.OssV2 : InfluxEdition.V3Core,
            Organization = "test", Database = "db", Bucket = "db",
            AuthMode = ConnectionAuthMode.Token, Token = "fixture-only"
        };
        if (generation == InfluxGeneration.V1) connection.AuthMode = ConnectionAuthMode.Anonymous;
        using var main = new MainViewModel(new AppearanceService(new Preferences(), new PreferencesStore()));
        var selected = new ConnectionViewModel(InfluxDbClientFactory.CreateSession(connection));
        main.Connections.Add(selected); main.SelectedConnection = selected;
        selected.SelectedResource = new CatalogResource("db", generation == InfluxGeneration.V2 ? CatalogResourceKind.Bucket : CatalogResourceKind.Database);
        var schema = new CatalogResource("room\"\\${value}", generation == InfluxGeneration.V3 ? CatalogResourceKind.Table : CatalogResourceKind.Measurement);
        selected.Children.Add(schema);
        main.NewQueryCommand.Execute(null);
        var original = main.SelectedTab!; original.QueryText = "unsaved query";

        var window = new MainWindow { DataContext = main };
        window.Show(); Dispatcher.UIThread.RunJobs();
        var list = window.FindControl<ListBox>("SchemaList")!;
        var search = window.FindControl<TextBox>("SchemaSearchBox")!;
        search.Text = "does-not-exist"; Dispatcher.UIThread.RunJobs();
        Assert.Empty(list.Items);
        search.Text = " ROOM "; Dispatcher.UIThread.RunJobs();
        Assert.Single(list.Items);
        Assert.Single(selected.Children);
        var item = list.GetVisualDescendants().OfType<ListBoxItem>().Single();
        var point = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Assert.NotNull(main.QuerySchemaCommand.ExecutionTask);
        await main.QuerySchemaCommand.ExecutionTask!;
        window.Close();

        var tab = main.SelectedTab!;
        Assert.NotSame(original, tab); Assert.Equal("unsaved query", original.QueryText);
        Assert.Equal(2, main.Tabs.Count); Assert.Equal("db", tab.Resource);
        Assert.Same(selected.Session, tab.Session);
        Assert.Single(tab.Tables); Assert.Equal(1, tab.SelectedTable!.RowCount);
        Assert.Contains(generation == InfluxGeneration.V1 ? "/query" : generation == InfluxGeneration.V2 ? "/api/v2/query" : "/api/v3/query_sql", server.Request());
        Assert.Equal(generation == InfluxGeneration.V1
            ? "SELECT * FROM \"room\\\"\\\\${value}\" LIMIT 100"
            : generation == InfluxGeneration.V3
                ? "SELECT * FROM \"room\"\"\\${value}\" LIMIT 100"
                : "from(bucket: \"db\")\n  |> range(start: -1h)\n  |> filter(fn: (r) => r._measurement == \"room\\\"\\\\\\${value}\")\n  |> limit(n: 100)", tab.QueryText);

        selected.SelectedResource = new CatalogResource("other", CatalogResourceKind.Database);
        Assert.Empty(selected.Children);
        Assert.Empty(selected.FilteredChildren);
        selected.Children.Add(new CatalogResource("room temperature", CatalogResourceKind.Measurement));
        Assert.Single(selected.FilteredChildren);
        selected.SchemaSearch = "pressure";
        Assert.Empty(selected.FilteredChildren);
        selected.SchemaSearch = "";
        Assert.Single(selected.FilteredChildren);
        await main.QuerySchemaCommand.ExecuteAsync(schema);
        Assert.Equal(2, main.Tabs.Count);
    }
}
