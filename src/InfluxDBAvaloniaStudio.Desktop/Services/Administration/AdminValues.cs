using System.Globalization;
using System.Text.RegularExpressions;

namespace InfluxDBAvaloniaStudio.Desktop.Services.Administration;

public sealed class AdminValidationException(string key) : Exception(key)
{
    public string Key { get; } = key;
}
public static class AdminValues
{
    public static string Required(IReadOnlyDictionary<string, string> values, string key)
    {
        var value = values.GetValueOrDefault(key, "");
        if (string.IsNullOrWhiteSpace(value)) throw new AdminValidationException("AdminRequired");
        return value;
    }
    public static string Identifier(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 1024 || name.Any(char.IsControl)) throw new AdminValidationException("AdminNameInvalid");
        return "\"" + name.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
    public static string Literal(string value) => "'" + value.Replace("\\", "\\\\").Replace("'", "\\'") + "'";
    public static string Duration(string value, bool infinite = true)
    {
        if (infinite && (value == "0" || value.Equals("INF", StringComparison.OrdinalIgnoreCase))) return "INF";
        if (!Regex.IsMatch(value, @"^(?:[0-9]+(?:ns|u|µs|ms|s|m|h|d|w))+$")) throw new AdminValidationException("AdminDurationInvalid");
        if (!value.Any(c => c >= '1' && c <= '9'))
        {
            if (infinite) return "INF";
            throw new AdminValidationException("AdminDurationInvalid");
        }
        return value;
    }
    public static long Seconds(string value)
    {
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds < 0 || seconds > 31557600000L)
            throw new AdminValidationException("AdminSecondsInvalid");
        return seconds;
    }
    public static int Replication(string value)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count < 1 || count > 32767) throw new AdminValidationException("AdminReplicationInvalid");
        return count;
    }
    public static bool Boolean(string value)
    {
        if (!bool.TryParse(value, out var result)) throw new AdminValidationException("AdminBooleanInvalid");
        return result;
    }
    public static string[] Lines(string value) => value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    public static string Expressions(string value)
    {
        var lines = Lines(value);
        if (lines.Length == 0 || lines.Any(s => s.Contains(';') || s.Contains("--") || s.Contains("/*"))) throw new AdminValidationException("AdminExpressionInvalid");
        return string.Join(", ", lines);
    }
    public static string CoreRetention(string value)
    {
        if (value != "none" && !Regex.IsMatch(value, "^[1-9][0-9]*(m|h|d|w|mo|y)$")) throw new AdminValidationException("AdminCoreRetentionInvalid");
        return value;
    }
    public static Dictionary<string, string> Fields(string value)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in Lines(value))
        {
            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !new[] { "utf8", "int64", "uint64", "float64", "bool" }.Contains(parts[1]) || !fields.TryAdd(parts[0], parts[1]))
                throw new AdminValidationException("AdminColumnsInvalid");
            Identifier(parts[0]);
        }
        return fields;
    }
    public static void Columns(string[] tags, Dictionary<string, string> fields)
    {
        var names = tags.Concat(fields.Keys).ToArray();
        foreach (var name in names) Identifier(name);
        if (names.Length == 0 || names.Length > 4095 || names.Contains("time") || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            throw new AdminValidationException("AdminColumnsInvalid");
    }
    public static DateTimeOffset Utc(string value)
    {
        if (!Regex.IsMatch(value, @"(?:Z|[+-]\d\d:\d\d)$") || !DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw new AdminValidationException("AdminUtcInvalid");
        return time.ToUniversalTime();
    }
}
