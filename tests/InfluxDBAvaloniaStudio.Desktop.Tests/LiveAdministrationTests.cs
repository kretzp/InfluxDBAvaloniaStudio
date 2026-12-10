using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CymaticLabs.InfluxDB.Data;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.ViewModels.Administration;
using InfluxDBAvaloniaStudio.Desktop.Views;
using Xunit;

namespace InfluxDBAvaloniaStudio.Desktop.Tests;

// Only the repository harness enables these destructive tests, against its own loopback containers.
[Trait("Suite", "LiveAdministration")]
public sealed class LiveAdministrationTests
{
    private static string Env(string key) => Environment.GetEnvironmentVariable("INFLUX_ADMIN_" + key) ?? "";
    private static void Enabled(int generation)
    {
        Assert.SkipUnless(Env("RUN").Length == 32 && Env($"V{generation}_URL").Length > 0, "Use tools/test-live-administration.ps1 with disposable containers.");
        var uri = new Uri(Env($"V{generation}_URL"));
        Assert.Equal("127.0.0.1", uri.Host); Assert.Equal("http", uri.Scheme); Assert.True(uri.Port > 0);
    }
    private static string Unique(string purpose) => "admin_" + purpose + "_" + Guid.NewGuid().ToString("N");
    private static Dictionary<string, string> Values(params (string, string)[] pairs) => pairs.ToDictionary(p => p.Item1, p => p.Item2);
    private static IInfluxSession Session(int generation, string? credential = null, string? user = null)
    {
        var connection = new InfluxDbConnection
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = "Disposable live qualification",
            Endpoint = Env($"V{generation}_URL"),
            Generation = (InfluxGeneration)generation,
            Edition = (InfluxEdition)generation,
            AuthMode = generation == 1 ? ConnectionAuthMode.Basic : ConnectionAuthMode.Token,
            Username = generation == 1 ? user ?? Env("USER") : "",
            OrganizationId = generation == 2 ? Env("V2_ORGID") : ""
        };
        if (generation == 1) connection.Password = credential ?? Env("PASSWORD");
        else connection.Token = credential ?? Env($"V{generation}_TOKEN");
        return InfluxDbClientFactory.CreateSession(connection);
    }
    private static HttpClient Http(int generation)
    {
        var http = new HttpClient { BaseAddress = new Uri(Env($"V{generation}_URL") + "/"), Timeout = TimeSpan.FromSeconds(45) };
        http.DefaultRequestHeaders.Authorization = generation == 1
            ? new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(Env("USER") + ":" + Env("PASSWORD"))))
            : new AuthenticationHeaderValue(generation == 2 ? "Token" : "Bearer", Env($"V{generation}_TOKEN"));
        return http;
    }
    private static async Task<JsonNode> Json(HttpClient http, string path, object payload)
    {
        using var response = await http.PostAsync(path, new StringContent(System.Text.Json.JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
        Assert.True(response.IsSuccessStatusCode, $"Setup {path} failed with HTTP {(int)response.StatusCode}.");
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }
    private static async Task Seed(HttpClient http, string path, string points)
    {
        using var response = await http.PostAsync(path, new StringContent(points));
        Assert.True(response.IsSuccessStatusCode, $"Seeding failed with HTTP {(int)response.StatusCode}.");
    }
    private static async Task Select(AdministrationViewModel model, AdminSectionKind kind, string? entry = null)
    {
        model.SelectedSection = model.Sections.Single(s => s.Kind == kind); await model.RefreshAsync();
        Assert.False(model.NeedsRefresh, model.Message.Value);
        if (entry is not null) model.SelectedEntry = model.Rows.Single(r => r.Name == entry);
    }
    private static async Task Apply(AdministrationViewModel model, AdminActionKind action, Dictionary<string, string>? values = null, bool confirmed = true)
    {
        Assert.True(model.CanAction(action), model.Message.Value);
        using var form = model.BuildForm(action);
        foreach (var input in form.Inputs)
            if (values is not null && values.TryGetValue(input.Key, out var value)) input.Value = value;
        var owner = new Window(); owner.Show();
        try
        {
            using var pending = form.Inputs.Count == 0 ? model.Prepare(action, new Dictionary<string, string>()) : await Review();
            var dialog = new AdminConfirmationDialog(pending);
            var answer = dialog.ShowDialog<bool>(owner);
            Click(dialog, Localizer.Current[confirmed ? "AdminApply" : "Cancel"]);
            Assert.Equal(confirmed, await model.ExecuteConfirmedAsync(pending, await answer));
            if (confirmed) Assert.False(model.NeedsRefresh, model.Message.Value);
        }
        finally { owner.Close(); }
        async Task<InfluxDBAvaloniaStudio.Desktop.Services.Administration.PendingAdminMutation> Review()
        {
            var editor = new AdminInputDialog(form, inputs => model.Prepare(action, inputs));
            var result = editor.ShowDialog<InfluxDBAvaloniaStudio.Desktop.Services.Administration.PendingAdminMutation?>(owner);
            Click(editor, Localizer.Current["AdminReview"]);
            Assert.True(result.IsCompleted, "The parameter form rejected live-test inputs: " + form.Message.Value);
            return (await result)!;
        }
    }
    private static void Click(Window window, string label) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == label)
        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static async Task<long> Count(IInfluxSession session, string db, string query, QueryLanguage language = QueryLanguage.InfluxQL)
    {
        using var result = await session.Queries.ExecuteAsync(new QueryRequest(db, query, language)); return result.RowCount;
    }
    private static async Task<string> NewV1(AdministrationViewModel model)
    {
        var db = Unique("db"); await Select(model, AdminSectionKind.Databases);
        await Apply(model, AdminActionKind.Create, Values(("name", db))); Assert.Contains(model.Rows, r => r.Name == db); model.Database = db; return db;
    }
    private static async Task DropV1(AdministrationViewModel model, string db)
    { await Select(model, AdminSectionKind.Databases, db); await Apply(model, AdminActionKind.Delete); Assert.DoesNotContain(model.Rows, r => r.Name == db); }

    [AvaloniaFact, Trait("Profile", "V1")]
    public async Task V1_schema_retention_series_measurements_and_cancelled_deletion()
    {
        Enabled(1); using var session = Session(1); using var http = Http(1); using var model = new AdministrationViewModel(session);
        var db = await NewV1(model);
        await Select(model, AdminSectionKind.Databases, db); await Apply(model, AdminActionKind.Delete, confirmed: false);
        await model.RefreshAsync(); Assert.Contains(model.Rows, r => r.Name == db);
        await Select(model, AdminSectionKind.RetentionPolicies);
        await Apply(model, AdminActionKind.Create, Values(("name", "seven_days"), ("duration", "7d"), ("replication", "1"), ("default", "true")));
        model.SelectedEntry = model.Rows.Single(r => r.Name == "seven_days");
        Assert.True(((InfluxDbRetentionPolicy)model.SelectedEntry.Target).Default);
        await Apply(model, AdminActionKind.Edit, Values(("duration", "14d"), ("replication", "1"), ("default", "true")));
        Assert.Equal("336h0m0s", ((InfluxDbRetentionPolicy)model.Rows.Single(r => r.Name == "seven_days").Target).Duration);
        await Seed(http, $"write?db={db}", "weather,room=kitchen value=42\nweather,room=office value=43\nuntouched value=7");
        model.Measurement = "weather"; model.Tag = "room";
        foreach (var kind in new[] { AdminSectionKind.Series, AdminSectionKind.TagKeys, AdminSectionKind.TagValues, AdminSectionKind.FieldKeys })
        { await Select(model, kind); Assert.True(model.Rows.Count > 0, "Empty live section: " + kind); }
        await Select(model, AdminSectionKind.Series); await Apply(model, AdminActionKind.Delete);
        Assert.Empty(model.Rows); Assert.Equal(1, await Count(session, db, "SELECT * FROM untouched"));
        await Seed(http, $"write?db={db}", "weather,room=kitchen value=42");
        await Select(model, AdminSectionKind.Measurements, "weather"); await Apply(model, AdminActionKind.Delete);
        Assert.DoesNotContain(model.Rows, r => r.Name == "weather");
        foreach (var kind in new[] { AdminSectionKind.Diagnostics, AdminSectionKind.Statistics }) { await Select(model, kind); Assert.True(model.Rows.Count > 0, "Empty live section: " + kind); }
        await Select(model, AdminSectionKind.RetentionPolicies, "seven_days"); await Apply(model, AdminActionKind.Delete);
        Assert.DoesNotContain(model.Rows, r => r.Name == "seven_days"); await DropV1(model, db);
    }

    [AvaloniaFact, Trait("Profile", "V1")]
    public async Task V1_continuous_query_and_backfill_produce_expected_aggregates()
    {
        Enabled(1); using var session = Session(1); using var http = Http(1); using var model = new AdministrationViewModel(session);
        var db = await NewV1(model); var start = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.AddMinutes(-20).ToUnixTimeSeconds() / 60 * 60);
        var ns = start.ToUnixTimeSeconds() * 1_000_000_000;
        await Seed(http, $"write?db={db}&precision=ns", $"weather,room=a value=10 {ns}\nweather,room=a value=20 {ns + 1_000_000_000}\nweather,room=a value=30 {ns + 60_000_000_000}");
        var values = Values(("name", "downsample"), ("source", "weather"), ("sourcePolicy", "autogen"), ("destination", "cq_output"), ("destinationPolicy", "autogen"),
            ("expressions", "MEAN(\"value\") AS \"mean\""), ("interval", "1m"), ("tags", "room"), ("fill", "none"), ("every", "1m"), ("for", "1h"));
        await Select(model, AdminSectionKind.ContinuousQueries); await Apply(model, AdminActionKind.Create, values);
        Assert.Contains(model.Rows, r => r.Name == "downsample");
        values["destination"] = "archive"; values["from"] = start.ToString("O"); values["to"] = start.AddMinutes(2).ToString("O"); values["filters"] = "\"value\" > 0";
        await Select(model, AdminSectionKind.Backfill); await Apply(model, AdminActionKind.Run, values);
        using (var result = await session.Queries.ExecuteAsync(new QueryRequest(db, "SELECT mean FROM archive ORDER BY time")))
        {
            Assert.Equal(2, result.RowCount);
            Assert.Equal(new[] { "15", "30" }, result.Tables.SelectMany(t => t.ReadRows()).Select(row => row.Last().Format()));
        }
        await Select(model, AdminSectionKind.ContinuousQueries, "downsample"); await Apply(model, AdminActionKind.Delete); Assert.Empty(model.Rows);
        await DropV1(model, db);
    }

    [AvaloniaFact, Trait("Profile", "V1")]
    public async Task V1_accounts_passwords_privileges_and_server_denial()
    {
        Enabled(1); using var session = Session(1); using var http = Http(1); using var model = new AdministrationViewModel(session);
        var db = await NewV1(model); await Seed(http, $"write?db={db}", "probe value=1");
        var user = Unique("user"); var password = " quoted'password\\with spaces ";
        await Select(model, AdminSectionKind.Users); await Apply(model, AdminActionKind.Create, Values(("name", user), ("password", password), ("admin", "false")));
        model.Username = user; await Select(model, AdminSectionKind.Privileges); await Apply(model, AdminActionKind.Grant, Values(("privilege", "READ")));
        using (var reader = Session(1, password, user))
        {
            Assert.Equal(1, await Count(reader, db, "SELECT * FROM probe"));
            using var denied = new AdministrationViewModel(reader);
            using var pending = denied.Prepare(AdminActionKind.Create, Values(("name", Unique("forbidden"))));
            Assert.False(await denied.ExecuteConfirmedAsync(pending, true)); Assert.True(denied.NeedsRefresh);
        }
        await Apply(model, AdminActionKind.Revoke, Values(("privilege", "READ")));
        using (var reader = Session(1, password, user)) await Assert.ThrowsAnyAsync<Exception>(() => Count(reader, db, "SELECT * FROM probe"));
        await Select(model, AdminSectionKind.Users, user); await Apply(model, AdminActionKind.Password, Values(("password", "replacement-password")));
        model.SelectedEntry = model.Rows.Single(r => r.Name == user); await Apply(model, AdminActionKind.GrantAdmin);
        Assert.True(((InfluxDbUser)model.Rows.Single(r => r.Name == user).Target).IsAdmin);
        using (var changed = Session(1, "replacement-password", user)) Assert.Equal(1, await Count(changed, db, "SELECT * FROM probe"));
        using (var obsolete = Session(1, password, user)) await Assert.ThrowsAnyAsync<Exception>(() => Count(obsolete, db, "SELECT * FROM probe"));
        model.SelectedEntry = model.Rows.Single(r => r.Name == user); await Apply(model, AdminActionKind.RevokeAdmin);
        Assert.False(((InfluxDbUser)model.Rows.Single(r => r.Name == user).Target).IsAdmin);
        model.SelectedEntry = model.Rows.Single(r => r.Name == user); await Apply(model, AdminActionKind.Delete); Assert.DoesNotContain(model.Rows, r => r.Name == user);
        await DropV1(model, db);
    }

    [AvaloniaFact, Trait("Profile", "V1")]
    public async Task V1_stops_a_real_running_query_without_removing_its_data()
    {
        Enabled(1); using var session = Session(1); using var http = Http(1); using var model = new AdministrationViewModel(session);
        var db = await NewV1(model);
        var start = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds() * 1_000_000_000;
        await Seed(http, $"write?db={db}&precision=ns", $"kill_probe value=1 {start}");
        var query = $"SELECT mean(value) FROM kill_probe WHERE time >= {start} AND time < {start + 1_000_000_000} GROUP BY time(1ns) fill(0)";
        using var request = new HttpRequestMessage(HttpMethod.Post, "query")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            { ["db"] = db, ["q"] = query, ["chunked"] = "true", ["chunk_size"] = "10" })
        };
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using (var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop.Token))
        {
            Assert.True(response.IsSuccessStatusCode);
            await Select(model, AdminSectionKind.RunningQueries);
            model.SelectedEntry = model.Rows.Single(r => r.Target is InfluxDbRunningQuery q && q.Database == db && q.Query.Contains("kill_probe"));
            Assert.True(((InfluxDbRunningQuery)model.SelectedEntry.Target).PID > 0);
            await Apply(model, AdminActionKind.Delete);
            for (int attempt = 0; attempt < 20 && model.Rows.Any(r => r.Target is InfluxDbRunningQuery q && q.Query.Contains("kill_probe")); attempt++)
            { await Task.Delay(50, TestContext.Current.CancellationToken); await model.RefreshAsync(); }
            Assert.DoesNotContain(model.Rows, r => r.Target is InfluxDbRunningQuery q && q.Query.Contains("kill_probe"));
        }
        stop.Cancel(); Assert.Equal(1, await Count(session, db, "SELECT * FROM kill_probe")); await DropV1(model, db);
    }

    [AvaloniaFact, Trait("Profile", "V2")]
    public async Task OSS_buckets_retention_DBRP_and_protected_resources()
    {
        Enabled(2); using var session = Session(2); using var model = new AdministrationViewModel(session);
        await model.RefreshAsync(); var baseline = model.Rows.Single(r => r.Name == Env("V2_BUCKET"));
        var name = Unique("bucket"); await Apply(model, AdminActionKind.Create, Values(("name", name), ("seconds", "86400")));
        model.SelectedEntry = model.Rows.Single(r => r.Name == name); var id = ((NativeResource)model.SelectedEntry.Target).Id;
        await Apply(model, AdminActionKind.Edit, Values(("name", name + "_renamed"), ("seconds", "172800")));
        var bucket = (NativeResource)model.Rows.Single(r => r.Name == name + "_renamed").Target; Assert.Equal(id, bucket.Id); Assert.Equal(172800, bucket.RetentionSeconds);
        model.Database = bucket.Name; await Select(model, AdminSectionKind.Dbrp);
        Assert.Equal(id, model.SelectedParent!.Id);
        model.SelectedEntry = model.Rows.First(r => ((NativeResource)r.Target).IsProtected);
        Assert.False(model.CanAction(AdminActionKind.Edit)); Assert.False(model.CanAction(AdminActionKind.Delete));
        await Apply(model, AdminActionKind.Create, Values(("name", Unique("alias")), ("policy", "original"), ("default", "false")));
        model.SelectedEntry = model.Rows.Single(r => ((NativeResource)r.Target).RetentionPolicy == "original");
        await Apply(model, AdminActionKind.Edit, Values(("policy", "updated"), ("default", "true")));
        model.SelectedEntry = model.Rows.Single(r => ((NativeResource)r.Target).RetentionPolicy == "updated"); Assert.True(((NativeResource)model.SelectedEntry.Target).IsDefault);
        await Apply(model, AdminActionKind.Delete); Assert.DoesNotContain(model.Rows, r => ((NativeResource)r.Target).RetentionPolicy == "updated");
        await Select(model, AdminSectionKind.Buckets, bucket.Name); await Apply(model, AdminActionKind.Edit, Values(("name", bucket.Name), ("seconds", "0")));
        Assert.Equal(0, ((NativeResource)model.Rows.Single(r => r.Name == bucket.Name).Target).RetentionSeconds);
        model.SelectedEntry = model.Rows.Single(r => r.Name == bucket.Name); await Apply(model, AdminActionKind.Delete);
        Assert.DoesNotContain(model.Rows, r => r.Name == bucket.Name); Assert.Contains(model.Rows, r => r.Name == baseline.Name);
        model.SelectedEntry = model.Rows.First(r => ((NativeResource)r.Target).IsProtected); Assert.False(model.CanAction(AdminActionKind.Delete));
    }

    [AvaloniaFact, Trait("Profile", "V2")]
    public async Task OSS_read_only_token_cannot_mutate_buckets_or_DBRP()
    {
        Enabled(2); using var http = Http(2);
        var token = (string)(await Json(http, "api/v2/authorizations", new
        {
            orgID = Env("V2_ORGID"),
            permissions = new[] {
            new { action = "read", resource = new { type = "buckets", orgID = Env("V2_ORGID") } },
            new { action = "read", resource = new { type = "dbrp", orgID = Env("V2_ORGID") } } }
        }))["token"]!;
        using var session = Session(2, token); using var model = new AdministrationViewModel(session);
        await model.RefreshAsync(); Assert.False(model.NeedsRefresh, model.Message.Value);
        foreach (var action in new[] { AdminActionKind.Create, AdminActionKind.Edit, AdminActionKind.Delete })
        {
            model.SelectedEntry = model.Rows.Single(r => r.Name == Env("V2_BUCKET"));
            using var pending = model.Prepare(action, Values(("name", Unique("denied")), ("seconds", "0")));
            Assert.False(await model.ExecuteConfirmedAsync(pending, true)); Assert.True(model.NeedsRefresh); await model.RefreshAsync(); Assert.False(model.NeedsRefresh, model.Message.Value);
        }
        model.Database = Env("V2_BUCKET"); await Select(model, AdminSectionKind.Dbrp);
        using var mapping = model.Prepare(AdminActionKind.Create, Values(("name", Unique("denied")), ("policy", "rp"), ("default", "false")));
        Assert.False(await model.ExecuteConfirmedAsync(mapping, true)); Assert.True(model.NeedsRefresh);
    }

    [AvaloniaFact, Trait("Profile", "V3")]
    public async Task Core_databases_retention_effects_tables_additive_columns_and_deletion()
    {
        Enabled(3); using var session = Session(3); using var http = Http(3); using var model = new AdministrationViewModel(session);
        var service = (ICoreAdministration)session;
        await model.RefreshAsync(); var unrelatedName = Unique("unrelated");
        await Apply(model, AdminActionKind.Create, Values(("name", unrelatedName), ("retention", "none")));
        var unrelated = (NativeResource)model.Rows.Single(r => r.Name == unrelatedName).Target;
        await service.CreateTableAsync(unrelated, "sentinel", [], new Dictionary<string, string> { ["value"] = "int64" });
        var db = Unique("core"); await Apply(model, AdminActionKind.Create, Values(("name", db), ("retention", "7d")));
        model.SelectedEntry = model.Rows.Single(r => r.Name == db);
        var old = DateTimeOffset.UtcNow.AddHours(-2).ToUnixTimeSeconds() * 1_000_000_000;
        await Seed(http, $"api/v3/write_lp?db={db}&precision=nanosecond", "retention_check value=1 " + old);
        Assert.Equal(1, await Count(session, db, "SELECT * FROM retention_check", QueryLanguage.Sql));
        await Apply(model, AdminActionKind.Edit, Values(("retention", "1h")));
        Assert.Equal(0, await Count(session, db, "SELECT * FROM retention_check", QueryLanguage.Sql));
        model.SelectedEntry = model.Rows.Single(r => r.Name == db); await Apply(model, AdminActionKind.Edit, Values(("retention", "none")));
        model.Database = db; await Select(model, AdminSectionKind.CoreTables);
        await Apply(model, AdminActionKind.Create, Values(("name", "managed_table"), ("tags", "room"), ("fields", "value=float64")));
        model.SelectedEntry = model.Rows.Single(r => r.Name == "managed_table");
        await Apply(model, AdminActionKind.Edit, Values(("tags", "site"), ("fields", "count=int64")));
        using (var schema = await session.Queries.ExecuteAsync(new QueryRequest(db, V3CoreSession.SchemaQuery("managed_table", SchemaKind.FieldKeys), QueryLanguage.Sql)))
        {
            var cells = schema.Tables.SelectMany(t => t.ReadRows()).SelectMany(r => r).Select(c => c.Format()).ToArray();
            Assert.Contains("room", cells); Assert.Contains("site", cells); Assert.Contains("count", cells); Assert.Contains("value", cells);
        }
        model.SelectedEntry = model.Rows.Single(r => r.Name == "managed_table"); await Apply(model, AdminActionKind.Delete);
        Assert.DoesNotContain(model.Rows, r => r.Name == "managed_table"); Assert.Contains(model.Rows, r => r.Name == "retention_check");
        await Select(model, AdminSectionKind.CoreDatabases, db); await Apply(model, AdminActionKind.Delete); Assert.DoesNotContain(model.Rows, r => r.Name == db);
        Assert.Contains(model.Rows, r => r.Name == unrelated.Name);
        Assert.Contains(await service.ReadTablesAsync(unrelated), r => r.Name == "sentinel");
        model.SelectedEntry = model.Rows.Single(r => r.Name == unrelated.Name); await Apply(model, AdminActionKind.Delete);
    }

    [AvaloniaFact, Trait("Profile", "V3")]
    public async Task Core_invalid_token_is_denied_and_blocks_dialog_actions()
    {
        Enabled(3); using var session = Session(3, "invalid-disposable-test-token"); using var model = new AdministrationViewModel(session);
        await model.RefreshAsync(); Assert.True(model.NeedsRefresh); Assert.Empty(model.Rows); Assert.False(model.CanAction(AdminActionKind.Create));
        var error = await Assert.ThrowsAsync<InfluxApiException>(() => ((ICoreAdministration)session).CreateDatabaseAsync(Unique("denied"), "none"));
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }
}
