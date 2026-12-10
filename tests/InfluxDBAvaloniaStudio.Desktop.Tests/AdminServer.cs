using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace InfluxDBAvaloniaStudio.Desktop.Tests;

internal sealed record AdminRequest(string Method, Uri Uri, string Body)
{
    public string Query => Uri.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2 && p[0] == "q")
        .Select(p => Decode(p[1])).FirstOrDefault() ?? Body.Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2 && p[0] == "q").Select(p => Decode(p[1])).FirstOrDefault() ?? MultipartQuery();
    private string MultipartQuery()
    {
        var match = System.Text.RegularExpressions.Regex.Match(Body, @"name=\""?q\""?\r\n\r\n(.*?)\r\n--", System.Text.RegularExpressions.RegexOptions.Singleline);
        return match.Success ? match.Groups[1].Value : "";
    }
    private static string Decode(string text) => Uri.UnescapeDataString(text.Replace("+", " "));
}
internal sealed record AdminResponse(string Body, int Status = 200, int Delay = 0);
internal sealed class AdminServer : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly Task worker;
    private readonly Func<AdminRequest, AdminResponse> route;
    public List<AdminRequest> Requests { get; } = [];
    public string Endpoint { get; }
    public AdminServer(Func<AdminRequest, AdminResponse> route)
    {
        this.route = route; listener.Start(); Endpoint = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
        worker = Task.Run(Serve);
    }
    public AdminRequest[] Snapshot() { lock (Requests) return Requests.ToArray(); }
    private async Task Serve()
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                using var socket = await listener.AcceptTcpClientAsync(stop.Token); using var stream = socket.GetStream();
                var header = new StringBuilder();
                while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
                {
                    var next = stream.ReadByte(); if (next < 0 || header.Length > 65536) throw new IOException(); header.Append((char)next);
                }
                var lines = header.ToString().Split("\r\n"); var first = lines[0].Split(' ');
                int length = lines.Where(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)).Select(l => int.Parse(l.Split(':')[1])).FirstOrDefault();
                if (header.ToString().Contains("Expect: 100-continue", StringComparison.OrdinalIgnoreCase)) await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n"), stop.Token);
                var bytes = new byte[length]; await stream.ReadExactlyAsync(bytes, stop.Token);
                var request = new AdminRequest(first[0], new Uri(Endpoint + first[1]), Encoding.UTF8.GetString(bytes)); lock (Requests) Requests.Add(request);
                var response = route(request); if (response.Delay > 0) await Task.Delay(response.Delay, stop.Token);
                var payload = Encoding.UTF8.GetBytes(response.Body);
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {response.Status} Fixture\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n"), stop.Token);
                await stream.WriteAsync(payload, stop.Token);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
    }
    public void Dispose() { stop.Cancel(); listener.Stop(); if (!worker.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException(); stop.Dispose(); }
}
internal sealed class AdminState
{
    public bool SystemBucket { get; set; }
    public bool VirtualMapping { get; set; }
    public bool AdminUser { get; set; }
    public int MutationStatus { get; set; } = 200;
    public int MutationDelay { get; set; }
    private readonly List<JsonObject> buckets = [];
    private readonly List<JsonObject> mappings = [];
    private readonly Dictionary<string, string> databases = new() { ["db"] = "30d", ["_internal"] = "none" };
    private readonly Dictionary<string, HashSet<string>> tables = new() { ["db"] = ["weather"], ["_internal"] = ["system_table"] };
    public AdminState()
    {
        buckets.Add(new JsonObject { ["id"] = "bucket-id", ["orgID"] = "org-id", ["name"] = "bucket", ["type"] = "user", ["retentionRules"] = new JsonArray() });
        mappings.Add(new JsonObject { ["id"] = "mapping-id", ["orgID"] = "org-id", ["bucketID"] = "bucket-id", ["database"] = "alias", ["retention_policy"] = "autogen", ["default"] = false, ["virtual"] = false });
    }
    private static string Json(object value) => System.Text.Json.JsonSerializer.Serialize(value);
    public AdminResponse Route(AdminRequest request)
    {
        var path = request.Uri.AbsolutePath; bool mutation = request.Method != "GET" && path != "/api/v3/query_sql" && path != "/query";
        if (path == "/query")
        {
            var query = request.Query;
            if (!query.StartsWith("SHOW", StringComparison.OrdinalIgnoreCase)) return new("{\"results\":[{}]}", MutationStatus, MutationDelay);
            if (query.StartsWith("SHOW DIAGNOSTICS")) return Series("build", ["Version", "Commit"], [new object[] { "1.8.10", "fixture" }]);
            if (query.StartsWith("SHOW STATS")) return Series("runtime", ["Alloc", "NumGoroutine"], [new object[] { 1024, 17 }]);
            if (query.StartsWith("SHOW DATABASES")) return Series("databases", ["name"], [new object[] { "db" }]);
            if (query.StartsWith("SHOW RETENTION")) return Series("policies", ["name", "duration", "shardGroupDuration", "replicaN", "default"], [new object[] { "autogen", "168h0m0s", "24h0m0s", 1, true }]);
            if (query.StartsWith("SHOW MEASUREMENTS")) return Series("measurements", ["name"], [new object[] { "weather" }]);
            if (query.StartsWith("SHOW SERIES")) return Series("series", ["key"], [new object[] { "weather,room=kitchen" }]);
            if (query.StartsWith("SHOW TAG KEYS")) return Series("weather", ["tagKey"], [new object[] { "room" }]);
            if (query.StartsWith("SHOW TAG VALUES")) return Series("weather", ["key", "value"], [new object[] { "room", "kitchen" }]);
            if (query.StartsWith("SHOW FIELD KEYS")) return Series("weather", ["fieldKey", "fieldType"], [new object[] { "value", "float" }]);
            if (query.StartsWith("SHOW CONTINUOUS")) return Series("db", ["name", "query"], [new object[] { "cq", "CREATE CONTINUOUS QUERY cq ON db BEGIN SELECT mean(value) INTO archive FROM weather GROUP BY time(5m) END" }]);
            if (query.StartsWith("SHOW QUERIES")) return Series("queries", ["qid", "query", "database", "duration"], [new object[] { 17, "SELECT * FROM weather", "db", "1s" }]);
            if (query.StartsWith("SHOW USERS")) return Series("users", ["user", "admin"], [new object[] { "reader", AdminUser }]);
            if (query.StartsWith("SHOW GRANTS")) return Series("grants", ["database", "privilege"], [new object[] { "db", "READ" }]);
            return new("{\"results\":[{}]}");
        }
        if (mutation && MutationStatus != 200) return new("{\"error\":\"fixture rejection\"}", MutationStatus, MutationDelay);
        if (path.StartsWith("/api/v2/buckets"))
        {
            if (buckets.Count > 0) buckets[0]["type"] = SystemBucket ? "system" : "user";
            if (request.Method == "GET") return new(path.EndsWith("/buckets") ? Json(new { buckets }) : buckets.First(b => (string?)b["id"] == path.Split('/').Last()).ToJsonString());
            var body = request.Body.Length == 0 ? new JsonObject() : JsonNode.Parse(request.Body)!.AsObject();
            if (request.Method == "POST") { body["id"] = "created-bucket"; body["type"] = "user"; buckets.Add(body); }
            else if (request.Method == "PATCH") { var current = buckets.First(b => (string?)b["id"] == path.Split('/').Last()); foreach (var pair in body.ToArray()) { if (pair.Key == "retentionRules" && pair.Value is JsonArray { Count: 0 }) continue; current[pair.Key] = pair.Value?.DeepClone(); } body = current; }
            else buckets.RemoveAll(b => (string?)b["id"] == path.Split('/').Last());
            return new(body.ToJsonString(), Delay: MutationDelay);
        }
        if (path.StartsWith("/api/v2/dbrps"))
        {
            if (mappings.Count > 0) mappings[0]["virtual"] = VirtualMapping;
            if (request.Method == "GET") return new(path.EndsWith("/dbrps") ? Json(new { content = mappings }) : Json(new { content = mappings.First(m => (string?)m["id"] == path.Split('/').Last()) }));
            var body = request.Body.Length == 0 ? new JsonObject() : JsonNode.Parse(request.Body)!.AsObject();
            if (request.Method == "POST") { body["id"] = "created-mapping"; body["virtual"] = false; mappings.Add(body); }
            else if (request.Method == "PATCH") { var current = mappings.First(m => (string?)m["id"] == path.Split('/').Last()); foreach (var pair in body.ToArray()) current[pair.Key] = pair.Value?.DeepClone(); body = current; }
            else mappings.RemoveAll(m => (string?)m["id"] == path.Split('/').Last());
            return new(Json(new { content = body }), Delay: MutationDelay);
        }
        if (path == "/api/v3/query_sql")
        {
            var db = (string)JsonNode.Parse(request.Body)!["db"]!;
            return new(Json(tables.GetValueOrDefault(db, []).Select(t => new { table_name = t })));
        }
        if (path == "/api/v3/configure/database" && request.Method == "GET") return new(Json(databases.Select(d => new Dictionary<string, object> { ["iox::database"] = d.Key, ["retention_period"] = d.Value })));
        if (path.StartsWith("/api/v3/configure/database"))
        {
            var body = request.Body.Length == 0 ? null : JsonNode.Parse(request.Body);
            var db = body is null ? QueryParameter(request.Uri, "db") : (string)body["db"]!;
            if (request.Method == "DELETE" && path.EndsWith("retention_period")) databases[db] = "none";
            else if (request.Method == "DELETE") databases.Remove(db);
            else databases[db] = (string?)body!["retention_period"] ?? "none";
            return new("{}", Delay: MutationDelay);
        }
        if (path == "/api/v3/configure/table")
        {
            var body = request.Body.Length == 0 ? null : JsonNode.Parse(request.Body);
            var db = body is null ? QueryParameter(request.Uri, "db") : (string)body["db"]!;
            var table = body is null ? QueryParameter(request.Uri, "table") : (string)body["table"]!;
            if (!tables.ContainsKey(db)) tables[db] = [];
            if (request.Method == "POST") tables[db].Add(table); else if (request.Method == "DELETE") tables[db].Remove(table);
            return new("{}", Delay: MutationDelay);
        }
        return new("{}", 404);
    }
    private static string QueryParameter(Uri uri, string key) => uri.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2 && p[0] == key).Select(p => Uri.UnescapeDataString(p[1])).Single();
    private static AdminResponse Series(string name, string[] columns, object[][] values) => new(Json(new { results = new[] { new { series = new[] { new { name, columns, values } } } } }));
}
