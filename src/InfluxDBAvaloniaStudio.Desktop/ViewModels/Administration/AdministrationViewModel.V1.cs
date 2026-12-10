using System.Globalization;
using CymaticLabs.InfluxDB.Data;
using InfluxDBAvaloniaStudio.Desktop.Services.Administration;

namespace InfluxDBAvaloniaStudio.Desktop.ViewModels.Administration;

public sealed partial class AdministrationViewModel
{
    private PendingAdminMutation PrepareV1(AdminActionKind action, IReadOnlyDictionary<string, string> values)
    {
        var db = Database; var measurement = Measurement; var user = Username; var selected = SelectedEntry;
        var name = action == AdminActionKind.Create ? values.GetValueOrDefault("name", "") : selected?.Name ?? "";
        string target = name; string query; string? resource = null; string[] secrets = [];
        switch (Kind)
        {
            case AdminSectionKind.Databases:
                query = (action == AdminActionKind.Create ? "CREATE" : "DROP") + " DATABASE " + AdminValues.Identifier(name); break;
            case AdminSectionKind.RetentionPolicies:
                target = db + " / " + name;
                query = (action == AdminActionKind.Create ? "CREATE" : action == AdminActionKind.Edit ? "ALTER" : "DROP") + " RETENTION POLICY " + AdminValues.Identifier(name) + " ON " + AdminValues.Identifier(db);
                if (action != AdminActionKind.Delete) query += " DURATION " + AdminValues.Duration(AdminValues.Required(values, "duration"))
                    + " REPLICATION " + AdminValues.Replication(AdminValues.Required(values, "replication")).ToString(CultureInfo.InvariantCulture)
                    + (AdminValues.Boolean(AdminValues.Required(values, "default")) ? " DEFAULT" : "");
                break;
            case AdminSectionKind.Measurements:
                resource = db; target = db + " / " + name; query = "DROP MEASUREMENT " + AdminValues.Identifier(name); break;
            case AdminSectionKind.Series:
                resource = db; target = db + " / " + measurement + "\n" + Text["AdminAllSeries"];
                query = "DROP SERIES FROM " + AdminValues.Identifier(measurement); break;
            case AdminSectionKind.RunningQueries:
                var running = (InfluxDbRunningQuery)selected!.Target;
                if (running.PID <= 0) throw new AdminValidationException("AdminRequired");
                target = running.PID.ToString(CultureInfo.InvariantCulture) + " / " + running.Database + "\n" + ErrorText.Safe(new Exception(running.Query), Session.Connection.Password, Session.Connection.Token);
                query = "KILL QUERY " + running.PID.ToString(CultureInfo.InvariantCulture); break;
            case AdminSectionKind.ContinuousQueries when action == AdminActionKind.Delete:
                target = db + " / " + name; query = "DROP CONTINUOUS QUERY " + AdminValues.Identifier(name) + " ON " + AdminValues.Identifier(db); break;
            case AdminSectionKind.ContinuousQueries:
            case AdminSectionKind.Backfill:
                resource = db; target = db; query = BuildDownsampling(values, Kind == AdminSectionKind.Backfill, db); break;
            case AdminSectionKind.Users:
                target = name;
                if (action == AdminActionKind.Delete) { query = "DROP USER " + AdminValues.Identifier(name); break; }
                if (action is AdminActionKind.GrantAdmin or AdminActionKind.RevokeAdmin)
                { query = (action == AdminActionKind.GrantAdmin ? "GRANT ALL PRIVILEGES TO " : "REVOKE ALL PRIVILEGES FROM ") + AdminValues.Identifier(name); break; }
                var password = AdminValues.Required(values, "password");
                if (password.Length > 16384) throw new AdminValidationException("AdminRequired");
                secrets = [password, AdminValues.Literal(password)];
                query = action == AdminActionKind.Create ? "CREATE USER " + AdminValues.Identifier(name) + " WITH PASSWORD " + AdminValues.Literal(password)
                    : "SET PASSWORD FOR " + AdminValues.Identifier(name) + " = " + AdminValues.Literal(password);
                if (action == AdminActionKind.Create && AdminValues.Boolean(AdminValues.Required(values, "admin")))
                {
                    if (!Session.Capabilities.Supports(InfluxCapability.ManagePrivileges)) throw new AdminValidationException("AdminActionUnavailable");
                    query += " WITH ALL PRIVILEGES";
                }
                break;
            case AdminSectionKind.Privileges:
                var privilege = AdminValues.Required(values, "privilege").ToUpperInvariant();
                if (!new[] { "READ", "WRITE", "ALL" }.Contains(privilege)) throw new AdminValidationException("AdminPrivilegeInvalid");
                target = user + " / " + db;
                query = (action == AdminActionKind.Grant ? "GRANT " : "REVOKE ") + privilege + " ON " + AdminValues.Identifier(db)
                    + (action == AdminActionKind.Grant ? " TO " : " FROM ") + AdminValues.Identifier(user); break;
            default: throw new AdminValidationException("AdminActionUnavailable");
        }
        // Never render password statements in a confirmation or error without masking both raw and escaped forms.
        var preview = secrets.Length > 0 ? DescribeValues(action, values) : query;
        var capability = WriteCapability(action);
        return Plan(action, target, preview, async () =>
        {
            using var result = await Session.Queries.ExecuteAsync(QueryRequest.ForV1Administration(query, capability, resource));
        }, secrets);
    }
    private static string BuildDownsampling(IReadOnlyDictionary<string, string> values, bool backfill, string database)
    {
        var expression = AdminValues.Expressions(AdminValues.Required(values, "expressions"));
        var source = Qualified(values, "sourcePolicy", "source"); var destination = Qualified(values, "destinationPolicy", "destination");
        var interval = AdminValues.Duration(AdminValues.Required(values, "interval"), false);
        var tags = AdminValues.Lines(values.GetValueOrDefault("tags", "")).Select(AdminValues.Identifier).ToArray();
        var fill = AdminValues.Required(values, "fill").ToLowerInvariant();
        if (!new[] { "none", "null", "previous" }.Contains(fill)) throw new AdminValidationException("AdminFillInvalid");
        string select = "SELECT " + expression + " INTO " + destination + " FROM " + source;
        if (backfill)
        {
            var from = AdminValues.Utc(AdminValues.Required(values, "from")); var to = AdminValues.Utc(AdminValues.Required(values, "to"));
            if (to <= from) throw new AdminValidationException("AdminUtcInvalid");
            select += " WHERE time >= " + AdminValues.Literal(from.ToString("O", CultureInfo.InvariantCulture)) + " AND time < " + AdminValues.Literal(to.ToString("O", CultureInfo.InvariantCulture));
            foreach (var filter in AdminValues.Lines(values.GetValueOrDefault("filters", ""))) select += " AND (" + AdminValues.Expressions(filter) + ")";
        }
        select += " GROUP BY time(" + interval + ")" + (tags.Length == 0 ? "" : ", " + string.Join(", ", tags)) + " fill(" + fill + ")";
        if (backfill) return select;
        var resample = "";
        if (!string.IsNullOrEmpty(values.GetValueOrDefault("every"))) resample += " EVERY " + AdminValues.Duration(values["every"], false);
        if (!string.IsNullOrEmpty(values.GetValueOrDefault("for"))) resample += " FOR " + AdminValues.Duration(values["for"], false);
        return "CREATE CONTINUOUS QUERY " + AdminValues.Identifier(AdminValues.Required(values, "name")) + " ON " + AdminValues.Identifier(database)
            + (resample.Length == 0 ? "" : " RESAMPLE" + resample) + " BEGIN " + select + " END";
    }
    private static string Qualified(IReadOnlyDictionary<string, string> values, string policy, string name)
    {
        var identifier = AdminValues.Identifier(AdminValues.Required(values, name));
        return string.IsNullOrWhiteSpace(values.GetValueOrDefault(policy)) ? identifier : AdminValues.Identifier(values[policy]) + "." + identifier;
    }
}
