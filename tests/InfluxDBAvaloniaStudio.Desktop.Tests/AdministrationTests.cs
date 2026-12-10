using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CymaticLabs.InfluxDB.Data;
using InfluxDBAvaloniaStudio.Desktop.Services;
using InfluxDBAvaloniaStudio.Desktop.Services.Administration;
using InfluxDBAvaloniaStudio.Desktop.ViewModels.Administration;
using InfluxDBAvaloniaStudio.Desktop.Views;
using Xunit;

namespace InfluxDBAvaloniaStudio.Desktop.Tests;

public sealed class AdministrationTests
{
    private static IInfluxSession Session(AdminServer server, int generation)
    {
        var connection = new InfluxDbConnection
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = "Fixture",
            Endpoint = server.Endpoint,
            Generation = (InfluxGeneration)generation,
            Edition = (InfluxEdition)generation,
            AuthMode = generation == 1 ? ConnectionAuthMode.Anonymous : ConnectionAuthMode.Token,
            OrganizationId = "org-id",
            Bucket = "bucket",
            Database = "db"
        };
        if (generation != 1) connection.Token = "synthetic-session-token";
        return InfluxDbClientFactory.CreateSession(connection);
    }
    private static void Section(AdministrationViewModel model, AdminSectionKind kind) => model.SelectedSection = model.Sections.Single(s => s.Kind == kind);
    private static Dictionary<string, string> Values() => new()
    {
        ["name"] = "created",
        ["duration"] = "7d",
        ["replication"] = "1",
        ["default"] = "true",
        ["source"] = "weather",
        ["destination"] = "archive",
        ["sourcePolicy"] = "",
        ["destinationPolicy"] = "autogen",
        ["expressions"] = "MEAN(\"value\") AS \"mean\"",
        ["interval"] = "5m",
        ["tags"] = "room",
        ["fill"] = "none",
        ["every"] = "1m",
        ["for"] = "1h",
        ["from"] = "2026-01-01T00:00:00Z",
        ["to"] = "2026-01-02T00:00:00Z",
        ["filters"] = "\"value\" > 0",
        ["password"] = " synthetic'p\\ass ",
        ["admin"] = "true",
        ["privilege"] = "READ",
        ["seconds"] = "86400",
        ["policy"] = "seven_days",
        ["retention"] = "7d",
        ["fields"] = "value=float64"
    };

    [AvaloniaTheory]
    [InlineData(AdminSectionKind.Databases, AdminActionKind.Create, "CREATE DATABASE")]
    [InlineData(AdminSectionKind.Databases, AdminActionKind.Delete, "DROP DATABASE")]
    [InlineData(AdminSectionKind.RetentionPolicies, AdminActionKind.Create, "CREATE RETENTION POLICY")]
    [InlineData(AdminSectionKind.RetentionPolicies, AdminActionKind.Edit, "ALTER RETENTION POLICY")]
    [InlineData(AdminSectionKind.RetentionPolicies, AdminActionKind.Delete, "DROP RETENTION POLICY")]
    [InlineData(AdminSectionKind.Measurements, AdminActionKind.Delete, "DROP MEASUREMENT")]
    [InlineData(AdminSectionKind.Series, AdminActionKind.Delete, "DROP SERIES FROM")]
    [InlineData(AdminSectionKind.ContinuousQueries, AdminActionKind.Create, "CREATE CONTINUOUS QUERY")]
    [InlineData(AdminSectionKind.ContinuousQueries, AdminActionKind.Delete, "DROP CONTINUOUS QUERY")]
    [InlineData(AdminSectionKind.Backfill, AdminActionKind.Run, "SELECT MEAN")]
    [InlineData(AdminSectionKind.RunningQueries, AdminActionKind.Delete, "KILL QUERY 17")]
    [InlineData(AdminSectionKind.Users, AdminActionKind.Create, "CREATE USER")]
    [InlineData(AdminSectionKind.Users, AdminActionKind.Password, "SET PASSWORD FOR")]
    [InlineData(AdminSectionKind.Users, AdminActionKind.Delete, "DROP USER")]
    [InlineData(AdminSectionKind.Users, AdminActionKind.GrantAdmin, "GRANT ALL PRIVILEGES TO")]
    [InlineData(AdminSectionKind.Users, AdminActionKind.RevokeAdmin, "REVOKE ALL PRIVILEGES FROM")]
    [InlineData(AdminSectionKind.Privileges, AdminActionKind.Grant, "GRANT READ ON")]
    [InlineData(AdminSectionKind.Privileges, AdminActionKind.Revoke, "REVOKE READ ON")]
    public async Task Legacy_actions_require_confirmation_and_use_the_expected_single_statement(AdminSectionKind section, AdminActionKind action, string prefix)
    {
        var state = new AdminState { AdminUser = action == AdminActionKind.RevokeAdmin };
        using var server = new AdminServer(state.Route); using var session = Session(server, 1);
        using var model = new AdministrationViewModel(session, "db") { Measurement = "weather", Username = "reader", Tag = "room" };
        Section(model, section); await model.RefreshAsync();
        Assert.True(model.CanAction(action), model.Message.Value);
        var before = server.Snapshot().Length; var values = Values();
        using var pending = model.Prepare(action, values);
        Assert.Equal(before, server.Snapshot().Length); Assert.Contains(server.Endpoint, pending.Context);
        Assert.DoesNotContain(values["password"], pending.Changes);
        Assert.True(await model.ExecuteConfirmedAsync(pending, true), model.Message.Value);
        var writes = server.Snapshot().Skip(before).Where(r => !r.Query.StartsWith("SHOW")).ToArray();
        Assert.Single(writes); Assert.StartsWith(prefix, writes[0].Query);
        Assert.False(model.NeedsRefresh, model.Message.Value);
        if (section == AdminSectionKind.Backfill) Assert.Contains("time < '2026-01-02", pending.Changes);
    }

    [AvaloniaTheory]
    [InlineData(2, AdminSectionKind.Buckets, AdminActionKind.Create, "POST", "/api/v2/buckets")]
    [InlineData(2, AdminSectionKind.Buckets, AdminActionKind.Edit, "PATCH", "/api/v2/buckets/bucket-id")]
    [InlineData(2, AdminSectionKind.Buckets, AdminActionKind.Delete, "DELETE", "/api/v2/buckets/bucket-id")]
    [InlineData(2, AdminSectionKind.Dbrp, AdminActionKind.Create, "POST", "/api/v2/dbrps")]
    [InlineData(2, AdminSectionKind.Dbrp, AdminActionKind.Edit, "PATCH", "/api/v2/dbrps/mapping-id")]
    [InlineData(2, AdminSectionKind.Dbrp, AdminActionKind.Delete, "DELETE", "/api/v2/dbrps/mapping-id")]
    [InlineData(3, AdminSectionKind.CoreDatabases, AdminActionKind.Create, "POST", "/api/v3/configure/database")]
    [InlineData(3, AdminSectionKind.CoreDatabases, AdminActionKind.Edit, "PUT", "/api/v3/configure/database")]
    [InlineData(3, AdminSectionKind.CoreDatabases, AdminActionKind.Delete, "DELETE", "/api/v3/configure/database")]
    [InlineData(3, AdminSectionKind.CoreTables, AdminActionKind.Create, "POST", "/api/v3/configure/table")]
    [InlineData(3, AdminSectionKind.CoreTables, AdminActionKind.Edit, "PATCH", "/api/v3/configure/table")]
    [InlineData(3, AdminSectionKind.CoreTables, AdminActionKind.Delete, "DELETE", "/api/v3/configure/table")]
    public async Task Native_actions_use_owned_snapshots_and_refresh_real_fixture_state(int generation, AdminSectionKind section, AdminActionKind action, string method, string path)
    {
        var state = new AdminState(); using var server = new AdminServer(state.Route); using var session = Session(server, generation);
        using var model = new AdministrationViewModel(session, "db"); Section(model, section); await model.RefreshAsync();
        Assert.True(model.CanAction(action), model.Message.Value); var before = server.Snapshot().Length;
        using var pending = model.Prepare(action, Values());
        Assert.DoesNotContain("synthetic-session-token", pending.Context + pending.Target + pending.Changes);
        Assert.True(await model.ExecuteConfirmedAsync(pending, true), model.Message.Value);
        var writes = server.Snapshot().Skip(before).Where(r => r.Method != "GET" && r.Uri.AbsolutePath != "/api/v3/query_sql").ToArray();
        Assert.Single(writes); Assert.Equal(method, writes[0].Method); Assert.Equal(path, writes[0].Uri.AbsolutePath);
        Assert.False(model.NeedsRefresh, model.Message.Value);
        if (action == AdminActionKind.Create) Assert.Contains(model.Rows, r => r.Name == "created");
    }

    [AvaloniaFact]
    public async Task Cancelling_stale_contexts_and_reusing_an_applied_action_send_no_mutation()
    {
        var state = new AdminState(); using var server = new AdminServer(state.Route); using var session = Session(server, 3);
        using var model = new AdministrationViewModel(session); await model.RefreshAsync(); var before = server.Snapshot().Length;
        using (var cancelled = model.Prepare(AdminActionKind.Delete, Values())) Assert.False(await model.ExecuteConfirmedAsync(cancelled, false));
        Assert.Equal(before, server.Snapshot().Length);
        using (var stale = model.Prepare(AdminActionKind.Delete, Values()))
        { model.SelectedEntry = model.Rows.Last(); Assert.False(await model.ExecuteConfirmedAsync(stale, true)); }
        Assert.Equal(before, server.Snapshot().Length);
        model.SelectedEntry = model.Rows.First(); var values = Values();
        using var once = model.Prepare(AdminActionKind.Create, values); values["name"] = "retargeted";
        Assert.True(await model.ExecuteConfirmedAsync(once, true)); var after = server.Snapshot().Length;
        Assert.False(await model.ExecuteConfirmedAsync(once, true)); Assert.Equal(after, server.Snapshot().Length);
        Assert.Contains(model.Rows, r => r.Name == "created"); Assert.DoesNotContain(model.Rows, r => r.Name == "retargeted");
    }

    [AvaloniaFact]
    public async Task Protected_native_resources_and_virtual_mappings_are_read_only()
    {
        var state = new AdminState { SystemBucket = true }; using var server = new AdminServer(state.Route); using var session = Session(server, 2);
        using var model = new AdministrationViewModel(session); await model.RefreshAsync();
        Assert.False(model.CanAction(AdminActionKind.Edit)); Assert.False(model.CanAction(AdminActionKind.Delete));
        Section(model, AdminSectionKind.Dbrp); await model.RefreshAsync(); Assert.False(model.CanAction(AdminActionKind.Create));
        state.SystemBucket = false; state.VirtualMapping = true; await model.RefreshAsync();
        Assert.False(model.CanAction(AdminActionKind.Edit)); Assert.False(model.CanAction(AdminActionKind.Delete));
        Assert.DoesNotContain(server.Snapshot(), r => r.Method != "GET");
        using var coreSession = Session(server, 3); using var core = new AdministrationViewModel(coreSession); await core.RefreshAsync();
        core.SelectedEntry = core.Rows.Single(r => r.Name == "_internal"); Assert.False(core.CanAction(AdminActionKind.Delete));
    }

    [AvaloniaFact]
    public async Task Errors_do_not_retry_writes_and_require_a_successful_refresh()
    {
        var state = new AdminState { MutationStatus = 403 }; using var server = new AdminServer(state.Route); using var session = Session(server, 3);
        using var model = new AdministrationViewModel(session); await model.RefreshAsync();
        using var pending = model.Prepare(AdminActionKind.Create, Values());
        Assert.False(await model.ExecuteConfirmedAsync(pending, true)); Assert.True(model.NeedsRefresh); Assert.False(model.CanAction(AdminActionKind.Create));
        Assert.Single(server.Snapshot(), r => r.Method == "POST");
        state.MutationStatus = 200; await model.RefreshAsync(); Assert.True(model.CanAction(AdminActionKind.Create));
    }

    [AvaloniaFact]
    public async Task Busy_mutations_are_serialized_and_disconnected_sessions_reject_pending_actions()
    {
        var state = new AdminState { MutationDelay = 200 }; using var server = new AdminServer(state.Route); using var session = Session(server, 3);
        bool active = true; using var model = new AdministrationViewModel(session, active: () => active); await model.RefreshAsync();
        using var first = model.Prepare(AdminActionKind.Create, Values()); using var second = model.Prepare(AdminActionKind.Create, Values());
        var running = model.ExecuteConfirmedAsync(first, true); Assert.True(model.IsBusy); Assert.False(await model.ExecuteConfirmedAsync(second, true));
        Assert.True(await running); Assert.Single(server.Snapshot(), r => r.Method == "POST");
        using var disconnected = model.Prepare(AdminActionKind.Create, Values()); var count = server.Snapshot().Length; active = false;
        Assert.False(await model.ExecuteConfirmedAsync(disconnected, true)); Assert.Equal(count, server.Snapshot().Length);
    }

    [AvaloniaFact]
    public async Task Restricted_legacy_capabilities_block_actions_before_http()
    {
        var state = new AdminState(); using var server = new AdminServer(state.Route); using var real = Session(server, 1);
        using var session = new RestrictedLegacy(real, new ServerCapabilities(InfluxCapability.QueryInfluxQL));
        using var model = new AdministrationViewModel(session, "db"); Assert.False(model.CanRefresh); Assert.False(model.CanAction(AdminActionKind.Create));
        await model.RefreshAsync(); Assert.Throws<AdminValidationException>(() => model.Prepare(AdminActionKind.Create, Values())); Assert.Empty(server.Snapshot());
    }

    [AvaloniaFact]
    public async Task Invalid_retention_columns_and_backfill_boundaries_never_send_http()
    {
        var state = new AdminState(); using var server = new AdminServer(state.Route); using var session = Session(server, 3);
        using var model = new AdministrationViewModel(session, "db"); await model.RefreshAsync(); var count = server.Snapshot().Length;
        var values = Values(); values["retention"] = "0"; Assert.Throws<AdminValidationException>(() => model.Prepare(AdminActionKind.Create, values));
        Section(model, AdminSectionKind.CoreTables); await model.RefreshAsync(); count = server.Snapshot().Length;
        values = Values(); values["fields"] = "time=int64"; Assert.Throws<AdminValidationException>(() => model.Prepare(AdminActionKind.Create, values));
        Assert.Equal(count, server.Snapshot().Length);
        using var legacySession = Session(server, 1); using var legacy = new AdministrationViewModel(legacySession, "db"); Section(legacy, AdminSectionKind.Backfill);
        values = Values(); values["to"] = values["from"]; Assert.Throws<AdminValidationException>(() => legacy.Prepare(AdminActionKind.Run, values));
        values = Values(); values["expressions"] = "mean(value); DROP DATABASE db"; Assert.Throws<AdminValidationException>(() => legacy.Prepare(AdminActionKind.Run, values));
        Assert.Equal(count, server.Snapshot().Length);
    }

    [AvaloniaTheory]
    [InlineData("de", false)]
    [InlineData("de", true)]
    [InlineData("en", false)]
    [InlineData("en", true)]
    public async Task Management_views_render_localized_forms_and_confirmation_with_masked_passwords(string language, bool dark)
    {
        Localizer.Current.SetLanguage(language); Avalonia.Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var state = new AdminState(); using var server = new AdminServer(state.Route); using var session = Session(server, 1);
        using var model = new AdministrationViewModel(session, "db");
        var window = new AdministrationWindow { DataContext = model }; window.Show();
        while (model.IsBusy) await Task.Delay(10, TestContext.Current.CancellationToken);
        Section(model, AdminSectionKind.Users); await model.RefreshAsync();
        while (model.IsBusy) await Task.Delay(10, TestContext.Current.CancellationToken);
        using var form = model.BuildForm(AdminActionKind.Create);
        var editor = new AdminInputDialog(form, values => model.Prepare(AdminActionKind.Create, values)); editor.Show(window); Dispatcher.UIThread.RunJobs();
        Assert.Equal(Localizer.Current["AdminParameters"], editor.Title);
        form.Inputs.Single(i => i.Key == "name").Value = "new_user";
        form.Inputs.Single(i => i.Key == "password").Value = " synthetic-password "; Dispatcher.UIThread.RunJobs();
        Assert.Equal(" synthetic-password ", form.Snapshot()["password"]);
        Assert.Single(editor.GetVisualDescendants().OfType<TextBox>(), t => t.PasswordChar == '●');
        using var pending = model.Prepare(AdminActionKind.Create, form.Snapshot()); editor.Close();
        var confirmation = new AdminConfirmationDialog(pending); confirmation.Show(window); Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain("synthetic-password", confirmation.Changes); Assert.Equal(Localizer.Current["AdminConfirm"], confirmation.Title);
        Assert.Equal(dark ? ThemeVariant.Dark : ThemeVariant.Light, confirmation.ActualThemeVariant); confirmation.Close(); window.Close();
    }
    [AvaloniaTheory]
    [InlineData(2, "en", false)]
    [InlineData(2, "en", true)]
    [InlineData(2, "de", false)]
    [InlineData(2, "de", true)]
    [InlineData(3, "en", false)]
    [InlineData(3, "en", true)]
    [InlineData(3, "de", false)]
    [InlineData(3, "de", true)]
    public async Task Native_forms_render_translated_labels_and_keep_preparation_offline(int generation, string language, bool dark)
    {
        Localizer.Current.SetLanguage(language);
        Avalonia.Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        using var server = new AdminServer(new AdminState().Route); using var session = Session(server, generation);
        using var model = new AdministrationViewModel(session); await model.RefreshAsync();
        using var form = model.BuildForm(AdminActionKind.Create);
        foreach (var input in form.Inputs) input.Value = Values()[input.Key];
        var owner = new Window(); owner.Show();
        var editor = new AdminInputDialog(form, values => model.Prepare(AdminActionKind.Create, values)); editor.Show(owner);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(editor.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == Localizer.Current["AdminName"]);
        Assert.Equal(dark ? ThemeVariant.Dark : ThemeVariant.Light, editor.ActualThemeVariant);
        var count = server.Snapshot().Length;
        using var pending = model.Prepare(AdminActionKind.Create, form.Snapshot());
        Assert.Equal(count, server.Snapshot().Length);
        Assert.Contains(Localizer.Current["AdminName"], pending.Changes);
        editor.Close(); owner.Close();
    }

    [AvaloniaTheory]
    [InlineData(AdminSectionKind.RetentionPolicies)]
    [InlineData(AdminSectionKind.Series)]
    [InlineData(AdminSectionKind.TagKeys)]
    [InlineData(AdminSectionKind.TagValues)]
    [InlineData(AdminSectionKind.FieldKeys)]
    [InlineData(AdminSectionKind.Privileges)]
    [InlineData(AdminSectionKind.Diagnostics)]
    [InlineData(AdminSectionKind.Statistics)]
    public async Task Scoped_schema_reads_escape_identifiers_and_populate_entries(AdminSectionKind section)
    {
        using var server = new AdminServer(new AdminState().Route); using var session = Session(server, 1);
        using var model = new AdministrationViewModel(session, "db") { Measurement = "quote\"slash\\name", Username = "quote\"slash\\name", Tag = "quote\"slash\\name" };
        Section(model, section); await model.RefreshAsync();
        Assert.NotEmpty(model.Rows); Assert.False(model.NeedsRefresh, model.Message.Value);
        if (section is not (AdminSectionKind.RetentionPolicies or AdminSectionKind.Diagnostics or AdminSectionKind.Statistics)) Assert.Contains("quote\\\"slash\\\\name", Assert.Single(server.Snapshot()).Query);
    }

    [AvaloniaFact]
    public async Task Server_statement_errors_redact_new_password_and_never_automatically_replay()
    {
        var state = new AdminState(); var values = Values();
        using var server = new AdminServer(request => request.Query.StartsWith("CREATE USER")
            ? new AdminResponse(System.Text.Json.JsonSerializer.Serialize(new { results = new[] { new { error = "Rejected " + values["password"] + " " + AdminValues.Literal(values["password"]) } } }))
            : state.Route(request));
        using var session = Session(server, 1); using var model = new AdministrationViewModel(session);
        Section(model, AdminSectionKind.Users); await model.RefreshAsync();
        using var pending = model.Prepare(AdminActionKind.Create, values);
        Assert.False(await model.ExecuteConfirmedAsync(pending, true));
        Assert.True(model.NeedsRefresh); Assert.DoesNotContain(values["password"], model.Message.Value);
        Assert.DoesNotContain(AdminValues.Literal(values["password"]), model.Message.Value);
        Assert.Single(server.Snapshot(), request => request.Query.StartsWith("CREATE USER"));
        Assert.False(await model.ExecuteConfirmedAsync(pending, true));
    }

    [AvaloniaFact]
    public async Task Failed_refresh_blocks_old_selected_resources_until_a_successful_refresh()
    {
        var state = new AdminState(); bool fail = false;
        using var server = new AdminServer(request => fail ? new AdminResponse("{}", 503) : state.Route(request));
        using var session = Session(server, 3); using var model = new AdministrationViewModel(session);
        await model.RefreshAsync(); Assert.True(model.CanAction(AdminActionKind.Delete));
        fail = true; await model.RefreshAsync(); Assert.True(model.NeedsRefresh); Assert.False(model.CanAction(AdminActionKind.Delete));
        fail = false; await model.RefreshAsync(); Assert.False(model.NeedsRefresh); Assert.True(model.CanAction(AdminActionKind.Delete));
    }

    [AvaloniaTheory]
    [InlineData("{\"results\":[{\"statement_id\":0}]} ")]
    [InlineData("{\"results\":[{\"series\":[{\"name\":\"databases\",\"columns\":[\"name\"]}]}]}")]
    public async Task Empty_V1_database_lists_allow_creation_of_the_first_database(string response)
    {
        using var server = new AdminServer(_ => new AdminResponse(response)); using var session = Session(server, 1);
        using var model = new AdministrationViewModel(session); await model.RefreshAsync();
        Assert.False(model.NeedsRefresh, model.Message.Value); Assert.Empty(model.Rows); Assert.True(model.CanAction(AdminActionKind.Create));
    }

    [AvaloniaFact]
    public async Task OSS_infinite_retention_uses_an_explicit_zero_rule_instead_of_an_ignored_empty_patch()
    {
        using var server = new AdminServer(new AdminState().Route); using var session = Session(server, 2);
        using var model = new AdministrationViewModel(session); await model.RefreshAsync();
        var values = Values(); values["name"] = "bucket"; values["seconds"] = "86400";
        using (var positive = model.Prepare(AdminActionKind.Edit, values)) Assert.True(await model.ExecuteConfirmedAsync(positive, true), model.Message.Value);
        values["seconds"] = "0";
        using (var infinite = model.Prepare(AdminActionKind.Edit, values)) Assert.True(await model.ExecuteConfirmedAsync(infinite, true), model.Message.Value);
        Assert.Equal(0, ((NativeResource)Assert.Single(model.Rows).Target).RetentionSeconds);
        Assert.Contains("\"everySeconds\":0", server.Snapshot().Last(r => r.Method == "PATCH").Body);
    }

}
internal sealed class RestrictedLegacy(IInfluxSession real, ServerCapabilities capabilities) : IInfluxSession, IV1Administration
{
    public InfluxDbConnection Connection => real.Connection;
    public ServerProfile Profile => real.Profile;
    public ServerCapabilities Capabilities => capabilities;
    public IQueryService Queries => real.Queries;
    public ICatalogService Catalog => real.Catalog;
    public InfluxDbClient LegacyClient => ((IV1Administration)real).LegacyClient;
    public Task<InfluxDbPingResponse> PingAsync() => real.PingAsync();
    public void Dispose() { }
}
