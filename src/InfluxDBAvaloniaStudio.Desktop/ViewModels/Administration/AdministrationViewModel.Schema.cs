using System.Globalization;
using CymaticLabs.InfluxDB.Data;
using InfluxDBAvaloniaStudio.Desktop.Services.Administration;

namespace InfluxDBAvaloniaStudio.Desktop.ViewModels.Administration;

public sealed partial class AdministrationViewModel
{
    private async Task<IReadOnlyList<AdminEntry>> ReadTypedV1Async(AdminSectionKind kind, string db, string measurement, string user, string tag)
    {
        var query = kind switch
        {
            AdminSectionKind.Databases => "SHOW DATABASES",
            AdminSectionKind.RetentionPolicies => "SHOW RETENTION POLICIES ON " + AdminValues.Identifier(db),
            AdminSectionKind.Series => "SHOW SERIES FROM " + AdminValues.Identifier(measurement),
            AdminSectionKind.TagKeys => "SHOW TAG KEYS FROM " + AdminValues.Identifier(measurement),
            AdminSectionKind.TagValues => "SHOW TAG VALUES FROM " + AdminValues.Identifier(measurement) + " WITH KEY = " + AdminValues.Identifier(tag),
            AdminSectionKind.FieldKeys => "SHOW FIELD KEYS FROM " + AdminValues.Identifier(measurement),
            AdminSectionKind.Diagnostics => "SHOW DIAGNOSTICS",
            AdminSectionKind.Statistics => "SHOW STATS",
            AdminSectionKind.Privileges => "SHOW GRANTS FOR " + AdminValues.Identifier(user),
            _ => throw new AdminValidationException("AdminActionUnavailable")
        };
        using var result = await Session.Queries.ExecuteAsync(QueryRequest.ForV1Administration(query, ReadCapability(kind), kind is AdminSectionKind.Databases or AdminSectionKind.Privileges or AdminSectionKind.Diagnostics or AdminSectionKind.Statistics ? null : db));
        var entries = new List<AdminEntry>();
        foreach (var table in result.Tables)
        {
            foreach (var row in table.ReadRows())
            {
                var values = table.Columns.Select((column, i) => (column.Name, Value: row[i])).ToDictionary(p => p.Name, p => p.Value);
                string Get(string name) => values.GetValueOrDefault(name)?.Format() ?? "";
                if (kind == AdminSectionKind.RetentionPolicies)
                {
                    var policy = new InfluxDbRetentionPolicy
                    {
                        Database = db,
                        Name = Get("name"),
                        Duration = Get("duration"),
                        ShardGroupDuration = Get("shardGroupDuration"),
                        ReplicationCopies = int.TryParse(Get("replicaN"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var copies) ? copies : 1,
                        Default = bool.TryParse(Get("default"), out var isDefault) && isDefault
                    };
                    entries.Add(Entry(policy.Name, policy));
                }
                else
                {
                    var name = kind switch
                    {
                        AdminSectionKind.Databases => Get("name"),
                        AdminSectionKind.Series => Get("key"),
                        AdminSectionKind.TagKeys => Get("tagKey"),
                        AdminSectionKind.TagValues => Get("key") + " = " + Get("value"),
                        AdminSectionKind.FieldKeys => Get("fieldKey"),
                        AdminSectionKind.Diagnostics or AdminSectionKind.Statistics => table.Name + " #" + (entries.Count + 1).ToString(CultureInfo.InvariantCulture),
                        _ => Get("database")
                    };
                    entries.Add(Entry(name, new { table.Tags, Values = values.ToDictionary(p => p.Key, p => p.Value.Value) }));
                }
                if (entries.Count > 10000) return entries;
            }
        }
        return entries;
    }
}
