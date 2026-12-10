using System;
using System.Threading.Tasks;
using CymaticLabs.InfluxDB.Data;
using Xunit;

namespace CymaticLabs.InfluxDB.Studio.Tests
{
    public sealed class V1AdministrationTransportTests
    {
        [Fact]
        public async Task Server_level_commands_work_without_an_existing_database()
        {
            using var server = new FixtureServer("success.json");
            using var session = SessionTests.Restricted(server, InfluxCapability.QueryInfluxQL, InfluxCapability.ManageDatabases);
            using var result = await session.ExecuteAsync(QueryRequest.ForV1Administration("CREATE DATABASE \"first\"", InfluxCapability.ManageDatabases));
            var request = Assert.Single(server.Requests);
            Assert.Contains("q=CREATE", request);
            Assert.DoesNotContain("&db=", request);
        }

        [Fact]
        public async Task Administration_requires_both_query_and_operation_capabilities_before_network()
        {
            using var server = new FixtureServer("success.json");
            foreach (var capability in new[] { InfluxCapability.QueryInfluxQL, InfluxCapability.ManageDatabases })
            {
                using var session = SessionTests.Restricted(server, capability);
                await Assert.ThrowsAsync<CapabilityNotSupportedException>(() => session.ExecuteAsync(
                    QueryRequest.ForV1Administration("CREATE DATABASE \"first\"", InfluxCapability.ManageDatabases)));
            }
            Assert.Empty(server.Requests);
            Assert.Throws<ArgumentOutOfRangeException>(() => QueryRequest.ForV1Administration("query", InfluxCapability.QuerySql));
        }

        [Fact]
        public async Task Ordinary_queries_still_require_a_database()
        {
            using var server = new FixtureServer("success.json");
            using var session = SessionTests.Restricted(server, InfluxCapability.QueryInfluxQL);
            await Assert.ThrowsAsync<ArgumentException>(() => session.ExecuteAsync(new QueryRequest(null, "SELECT * FROM measurement")));
            Assert.Empty(server.Requests);
        }
    }
}
