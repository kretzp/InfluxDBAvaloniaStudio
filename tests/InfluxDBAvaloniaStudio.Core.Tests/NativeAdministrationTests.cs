using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CymaticLabs.InfluxDB.Data;
using Newtonsoft.Json.Linq;
using Xunit;

namespace CymaticLabs.InfluxDB.Studio.Tests
{
    [Trait("Suite", "Unit")]
    public sealed class NativeAdministrationTests
    {
        private const string BucketJson = "{\"id\":\"bucket-id\",\"orgID\":\"org-id\",\"name\":\"bucket\",\"type\":\"user\",\"retentionRules\":[{\"type\":\"expire\",\"everySeconds\":86400,\"shardGroupDurationSeconds\":3600}]}";
        private static T Field<T>(object instance, string name) { return (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance); }
        [Fact]
        public async Task Bucket_patch_uses_exact_ID_org_and_preserves_shard_duration()
        {
            using (var server = new FixtureServer(null, bodyOverride: BucketJson))
            using (var session = InfluxDbClientFactory.CreateSession(V2Tests.Connection("http://127.0.0.1:" + server.Port + "/proxy/")))
            {
                var service = (IBucketAdministration)session;
                var bucket = await service.CreateBucketAsync("bucket", 86400);
                await service.UpdateBucketAsync(bucket, "renamed", 172800);
                Assert.Equal(3, server.Requests.Count);
                Assert.Contains("PATCH /proxy/api/v2/buckets/bucket-id", server.Request());
                Assert.Contains("\"shardGroupDurationSeconds\":3600", server.Request());
                Assert.DoesNotContain("/query", server.Request());
                Assert.DoesNotContain("test-token", server.Request().Split('\n')[0]);
            }
        }
        [Fact]
        public async Task Snapshots_cannot_cross_sessions_or_resource_kinds_and_disposed_services_fail_before_HTTP()
        {
            using (var server = new FixtureServer(null, bodyOverride: BucketJson))
            using (var one = InfluxDbClientFactory.CreateSession(V2Tests.Connection("http://127.0.0.1:" + server.Port)))
            using (var two = InfluxDbClientFactory.CreateSession(V2Tests.Connection("http://127.0.0.1:" + server.Port)))
            {
                var bucket = await ((IBucketAdministration)one).CreateBucketAsync("bucket", 0);
                await Assert.ThrowsAsync<ArgumentException>(() => ((IBucketAdministration)two).DeleteBucketAsync(bucket));
                await Assert.ThrowsAsync<ArgumentException>(() => ((IBucketAdministration)one).DeleteDbrpAsync(bucket));
                one.Dispose();
                await Assert.ThrowsAsync<ObjectDisposedException>(() => ((IBucketAdministration)one).DeleteBucketAsync(bucket));
                Assert.Single(server.Requests);
            }
        }
        [Fact]
        public async Task Cross_org_response_cannot_yield_a_target_for_further_mutations()
        {
            using (var server = new FixtureServer(null, bodyOverride: BucketJson.Replace("org-id", "other-org")))
            using (var session = InfluxDbClientFactory.CreateSession(V2Tests.Connection("http://127.0.0.1:" + server.Port)))
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => ((IBucketAdministration)session).CreateBucketAsync("bucket", 0));
                Assert.Single(server.Requests); // A malformed/cross-org response cannot yield a target for further actions.
            }
        }
        [Fact]
        public async Task System_buckets_and_virtual_mappings_are_immutable_before_HTTP()
        {
            string system = BucketJson.Replace("\"user\"", "\"system\"");
            using (var server = new FixtureServer(null, bodyOverride: "{\"buckets\":[" + system + "]}"))
            using (var session = InfluxDbClientFactory.CreateSession(V2Tests.Connection("http://127.0.0.1:" + server.Port)))
            {
                var service = (IBucketAdministration)session; var bucket = (await service.ReadBucketsAsync()).Single();
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteBucketAsync(bucket));
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateBucketAsync(bucket, "name", 0)); Assert.Single(server.Requests);
            }
        }
        [Fact]
        public async Task Core_mutations_keep_parent_identity_and_never_emit_v1_commands()
        {
            using (var server = new FixtureServer(null, bodyOverride: ""))
            using (var session = InfluxDbClientFactory.CreateSession(V3Tests.Connection("http://127.0.0.1:" + server.Port)))
            using (var another = InfluxDbClientFactory.CreateSession(V3Tests.Connection("http://127.0.0.1:" + server.Port)))
            {
                var service = (ICoreAdministration)session;
                var db = await service.CreateDatabaseAsync("a/b ?", "7d");
                var table = await service.CreateTableAsync(db, "table ?", new string[0], new Dictionary<string, string> { { "value", "float64" } });
                await service.AddColumnsAsync(table, new string[0], new Dictionary<string, string> { { "count", "int64" } });
                await service.UpdateRetentionAsync(db, "2d"); await service.UpdateRetentionAsync(db, "none");
                await Assert.ThrowsAsync<ArgumentException>(() => ((ICoreAdministration)another).DeleteTableAsync(table));
                await service.DeleteTableAsync(table); await service.DeleteDatabaseAsync(db);
                Assert.Equal(7, server.Requests.Count); Assert.Contains("PATCH /api/v3/configure/table", server.Request());
                Assert.Contains("PUT /api/v3/configure/database", server.Request()); Assert.Contains("DELETE /api/v3/configure/database/retention_period?db=", server.Request());
                Assert.Contains("db=a%2Fb%20%3F&table=table%20%3F", server.Request());
                Assert.DoesNotContain("DROP", server.Request()); Assert.DoesNotContain("/query", server.Request());
                Assert.False(session.Capabilities.Supports(InfluxCapability.ManageDatabases));
            }
        }
        [Theory]
        [InlineData("0d")]
        [InlineData("-1d")]
        [InlineData("wrong")]
        public async Task Core_invalid_or_zero_retention_never_sends_a_request(string retention)
        {
            using (var server = new FixtureServer(null))
            using (var session = InfluxDbClientFactory.CreateSession(V3Tests.Connection("http://127.0.0.1:" + server.Port)))
            {
                await Assert.ThrowsAsync<ArgumentException>(() => ((ICoreAdministration)session).CreateDatabaseAsync("db", retention));
                Assert.Empty(server.Requests);
            }
        }
        [Theory]
        [InlineData(401)]
        [InlineData(403)]
        [InlineData(409)]
        [InlineData(500)]
        public async Task Core_native_mutation_authorization_errors_are_not_retried(int status)
        {
            using (var server = new FixtureServer(null, status: status))
            using (var session = InfluxDbClientFactory.CreateSession(V3Tests.Connection("http://127.0.0.1:" + server.Port)))
            {
                var error = await Assert.ThrowsAsync<InfluxApiException>(() => ((ICoreAdministration)session).CreateDatabaseAsync("db", "none"));
                Assert.Equal(status, (int)error.StatusCode); Assert.Single(server.Requests);
            }
        }
        [Fact]
        public async Task Virtual_mapping_mutations_are_rejected_without_HTTP()
        {
            var body = JObject.Parse(BucketJson);
            body["content"] = new JArray(new JObject { ["id"] = "mapping-id", ["orgID"] = "org-id", ["bucketID"] = "bucket-id", ["database"] = "db", ["retention_policy"] = "rp", ["virtual"] = true });
            using (var server = new FixtureServer(null, bodyOverride: body.ToString()))
            using (var session = InfluxDbClientFactory.CreateSession(V2Tests.Connection("http://127.0.0.1:" + server.Port)))
            {
                var service = (IBucketAdministration)session; var bucket = await service.CreateBucketAsync("bucket", 0);
                var mapping = (await service.ReadDbrpAsync(bucket)).Single();
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteDbrpAsync(mapping));
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateDbrpAsync(mapping, "changed", true));
                Assert.Equal(2, server.Requests.Count);
            }
        }
        [Fact]
        public async Task Core_system_database_cannot_be_deleted_or_modified()
        {
            using (var server = new FixtureServer(null, bodyOverride: "[{\"iox::database\":\"_internal\"}]"))
            using (var session = InfluxDbClientFactory.CreateSession(V3Tests.Connection("http://127.0.0.1:" + server.Port)))
            {
                var service = (ICoreAdministration)session; var db = (await service.ReadDatabasesAsync()).Single();
                Assert.True(db.IsProtected);
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteDatabaseAsync(db));
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateRetentionAsync(db, "1d"));
                Assert.Single(server.Requests);
            }
        }
        [Theory]
        [InlineData(0L)]
        [InlineData(172800L)]
        public async Task Bucket_updates_keep_shard_duration_and_send_explicit_retention(long seconds)
        {
            using var server = new FixtureServer(null, bodyOverride: BucketJson);
            using var session = InfluxDbClientFactory.CreateSession(V2Tests.Connection("http://127.0.0.1:" + server.Port));
            var service = (IBucketAdministration)session;
            var bucket = await service.CreateBucketAsync("bucket", 86400);
            await service.UpdateBucketAsync(bucket, "bucket", seconds);
            var patch = server.Requests.Single(request => request.StartsWith("PATCH"));
            Assert.Contains("\"everySeconds\":" + seconds, patch);
            Assert.Contains("\"shardGroupDurationSeconds\":3600", patch);
        }
        [Theory]
        [InlineData(null)]
        [InlineData("none")]
        [InlineData("7d")]
        public async Task Core_create_omits_infinite_retention_but_sends_positive_durations(string retention)
        {
            using var server = new FixtureServer(null);
            using var session = InfluxDbClientFactory.CreateSession(V3Tests.Connection("http://127.0.0.1:" + server.Port));
            await ((ICoreAdministration)session).CreateDatabaseAsync("db", retention);
            var request = Assert.Single(server.Requests);
            if (retention == "7d") Assert.Contains("\"retention_period\":\"7d\"", request);
            else Assert.DoesNotContain("retention_period", request);
        }
    }
}
