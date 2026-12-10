using System.Globalization;
using CymaticLabs.InfluxDB.Data;
using InfluxDBAvaloniaStudio.Desktop.Services.Administration;
using Newtonsoft.Json;

namespace InfluxDBAvaloniaStudio.Desktop.ViewModels.Administration;

public sealed partial class AdministrationViewModel
{
    private InfluxDbClient Legacy => ((IV1Administration)Session).LegacyClient;
    private static AdminEntry Entry(string name, object value) => new(name, JsonConvert.SerializeObject(value, Formatting.Indented), value);
    private async Task<IReadOnlyList<AdminEntry>> ReadRowsAsync(AdminSectionKind kind, string db, string measurement, string user, string tag, NativeResource? parent)
    {
        if (kind is AdminSectionKind.Buckets) return (await ((IBucketAdministration)Session).ReadBucketsAsync()).Select(r => new AdminEntry(r.Name, r.Identity, r)).ToArray();
        if (kind is AdminSectionKind.CoreDatabases) return (await ((ICoreAdministration)Session).ReadDatabasesAsync()).Select(r => new AdminEntry(r.Name, r.Identity, r)).ToArray();
        if (kind is AdminSectionKind.Dbrp) return parent is null ? [] : (await ((IBucketAdministration)Session).ReadDbrpAsync(parent)).Select(r => new AdminEntry(r.Name, r.Identity, r)).ToArray();
        if (kind is AdminSectionKind.CoreTables) return parent is null ? [] : (await ((ICoreAdministration)Session).ReadTablesAsync(parent)).Select(r => new AdminEntry(r.Name, r.Identity, r)).ToArray();
        if (NeedsDatabase && kind != AdminSectionKind.Privileges) AdminValues.Identifier(db);
        if (NeedsMeasurement) AdminValues.Identifier(measurement);
        if (kind == AdminSectionKind.Privileges) AdminValues.Identifier(user);
        if (kind is AdminSectionKind.Databases or AdminSectionKind.RetentionPolicies or AdminSectionKind.Series or AdminSectionKind.TagKeys or AdminSectionKind.TagValues or AdminSectionKind.FieldKeys or AdminSectionKind.Privileges or AdminSectionKind.Diagnostics or AdminSectionKind.Statistics)
            return await ReadTypedV1Async(kind, db, measurement, user, tag);
        return kind switch
        {
            AdminSectionKind.Measurements => (await Legacy.GetMeasurementNamesAsync(db)).Select(n => Entry(n, n)).ToArray(),
            AdminSectionKind.ContinuousQueries => (await Legacy.GetContinousQueriesAsync(db)).Select(q => Entry(q.Name, q)).ToArray(),
            AdminSectionKind.RunningQueries => (await Legacy.GetRunningQueriesAsync()).Select(q => Entry(q.PID.ToString(CultureInfo.InvariantCulture), q)).ToArray(),
            AdminSectionKind.Users => (await Legacy.GetUsersAsync()).Select(u => Entry(u.Name, u)).ToArray(),
            AdminSectionKind.Backfill => [],
            _ => []
        };
    }

    public AdminForm BuildForm(AdminActionKind action)
    {
        if (!CanAction(action)) throw new AdminValidationException("AdminActionUnavailable");
        var form = new AdminForm("AdminAction" + action);
        if (action is AdminActionKind.Delete or AdminActionKind.GrantAdmin or AdminActionKind.RevokeAdmin) return form;
        if (Kind == AdminSectionKind.Databases) return form.Add("name", "AdminName");
        if (Kind == AdminSectionKind.RetentionPolicies)
        {
            var policy = SelectedEntry?.Target as InfluxDbRetentionPolicy;
            if (action == AdminActionKind.Create) form.Add("name", "AdminName");
            return form.Add("duration", "AdminV1Duration", action == AdminActionKind.Edit ? policy?.Duration ?? "" : "30d")
                .Add("replication", "AdminReplication", action == AdminActionKind.Edit ? policy?.ReplicationCopies.ToString(CultureInfo.InvariantCulture) ?? "1" : "1")
                .Add("default", "AdminMakeDefault", action == AdminActionKind.Edit ? (policy?.Default ?? false).ToString().ToLowerInvariant() : "false");
        }
        if (Kind is AdminSectionKind.ContinuousQueries or AdminSectionKind.Backfill)
        {
            if (Kind == AdminSectionKind.ContinuousQueries) form.Add("name", "AdminName");
            form.Add("source", "AdminSource", Measurement).Add("sourcePolicy", "AdminSourcePolicy")
                .Add("destination", "AdminDestination").Add("destinationPolicy", "AdminDestinationPolicy")
                .Add("expressions", "AdminExpressions", "MEAN(\"value\") AS \"mean_value\"", multiline: true)
                .Add("interval", "AdminInterval", "5m").Add("tags", "AdminTags", multiline: true).Add("fill", "AdminFill", "none");
            if (Kind == AdminSectionKind.ContinuousQueries) form.Add("every", "AdminResampleEvery").Add("for", "AdminResampleFor");
            else form.Add("from", "AdminFromUtc", DateTimeOffset.UtcNow.AddHours(-1).ToString("O"))
                .Add("to", "AdminToUtc", DateTimeOffset.UtcNow.ToString("O")).Add("filters", "AdminFilters", multiline: true);
            return form;
        }
        if (Kind == AdminSectionKind.Users)
        {
            if (action == AdminActionKind.Create) form.Add("name", "AdminName");
            form.Add("password", "AdminUserPassword", secret: true);
            if (action == AdminActionKind.Create) form.Add("admin", "AdminAdministrator", "false");
            return form;
        }
        if (Kind == AdminSectionKind.Privileges) return form.Add("privilege", "AdminPrivilege", "READ");
        var native = SelectedEntry?.Target as NativeResource;
        if (Kind == AdminSectionKind.Buckets) return form.Add("name", "AdminName", action == AdminActionKind.Edit ? native?.Name ?? "" : "")
            .Add("seconds", "AdminRetentionSeconds", action == AdminActionKind.Edit ? native?.RetentionSeconds.ToString(CultureInfo.InvariantCulture) ?? "0" : "0");
        if (Kind == AdminSectionKind.Dbrp)
        {
            if (action == AdminActionKind.Create) form.Add("name", "AdminDatabaseName");
            return form.Add("policy", "AdminPolicy", action == AdminActionKind.Edit ? native?.RetentionPolicy ?? "" : "autogen")
                .Add("default", "AdminDefault", action == AdminActionKind.Edit ? (native?.IsDefault ?? false).ToString().ToLowerInvariant() : "false");
        }
        if (Kind == AdminSectionKind.CoreDatabases)
        {
            if (action == AdminActionKind.Create) form.Add("name", "AdminName");
            return form.Add("retention", "AdminCoreRetention", action == AdminActionKind.Edit ? native?.Retention ?? "" : "none");
        }
        if (Kind == AdminSectionKind.CoreTables)
        {
            if (action == AdminActionKind.Create) form.Add("name", "AdminName");
            return form.Add("tags", "AdminTags", multiline: true).Add("fields", "AdminFields", action == AdminActionKind.Create ? "value=float64" : "", multiline: true);
        }
        return form;
    }
    private PendingAdminMutation PrepareNative(AdminActionKind action, IReadOnlyDictionary<string, string> values)
    {
        var target = SelectedEntry?.Target as NativeResource; var parent = SelectedParent;
        string name = values.GetValueOrDefault("name", target?.Name ?? "");
        if (action == AdminActionKind.Create || Kind == AdminSectionKind.Buckets && action == AdminActionKind.Edit) AdminValues.Identifier(name);
        var identity = action == AdminActionKind.Create ? name + (parent is null ? "" : "\n" + parent.Identity) : target?.Identity ?? "";
        var changes = DescribeValues(action, values);
        if (Kind == AdminSectionKind.Buckets)
        {
            var service = (IBucketAdministration)Session;
            if (action == AdminActionKind.Delete) return Plan(action, identity, Text["AdminDestructive"], () => service.DeleteBucketAsync(target!));
            var seconds = AdminValues.Seconds(AdminValues.Required(values, "seconds"));
            return action == AdminActionKind.Create ? Plan(action, identity, changes, async () => { await service.CreateBucketAsync(name, seconds); })
                : Plan(action, identity, changes, async () => { await service.UpdateBucketAsync(target!, name, seconds); });
        }
        if (Kind == AdminSectionKind.Dbrp)
        {
            var service = (IBucketAdministration)Session;
            if (action == AdminActionKind.Delete) return Plan(action, identity, Text["AdminDestructive"], () => service.DeleteDbrpAsync(target!));
            var policy = AdminValues.Required(values, "policy"); AdminValues.Identifier(policy);
            var isDefault = AdminValues.Boolean(AdminValues.Required(values, "default"));
            return action == AdminActionKind.Create ? Plan(action, identity, changes, async () => { await service.CreateDbrpAsync(parent!, name, policy, isDefault); })
                : Plan(action, identity, changes, async () => { await service.UpdateDbrpAsync(target!, policy, isDefault); });
        }
        var core = (ICoreAdministration)Session;
        if (Kind == AdminSectionKind.CoreDatabases)
        {
            if (action == AdminActionKind.Delete) return Plan(action, identity, Text["AdminDestructive"], () => core.DeleteDatabaseAsync(target!));
            var retention = AdminValues.CoreRetention(AdminValues.Required(values, "retention"));
            return action == AdminActionKind.Create ? Plan(action, identity, changes, async () => { await core.CreateDatabaseAsync(name, retention); })
                : Plan(action, identity, changes, async () => { await core.UpdateRetentionAsync(target!, retention); });
        }
        if (action == AdminActionKind.Delete) return Plan(action, identity, Text["AdminDestructive"], () => core.DeleteTableAsync(target!));
        var tags = AdminValues.Lines(values.GetValueOrDefault("tags", "")); var fields = AdminValues.Fields(values.GetValueOrDefault("fields", ""));
        AdminValues.Columns(tags, fields);
        return action == AdminActionKind.Create ? Plan(action, identity, changes, async () => { await core.CreateTableAsync(parent!, name, tags, fields); })
            : Plan(action, identity, changes, () => core.AddColumnsAsync(target!, tags, fields));
    }
}
