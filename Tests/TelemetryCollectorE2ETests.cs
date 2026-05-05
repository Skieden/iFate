using System;
using System.IO;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TelemetryCollector;
using Xunit;

namespace iFate.Tests
{
    public class TelemetryCollectorE2ETests
    {
        [Fact]
        public async Task PostSightingsEndpoint_WritesSightingEvent()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "iFateE2ETests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
                builder.WebHost.UseTestServer();
                builder.Services.Configure<PresenceCollectorOptions>(opts =>
                {
                    opts.DataDirectory = tempDir;
                    opts.SharedSecret = "test-secret";
                    opts.ActiveThresholdSeconds = 120;
                });
                builder.Services.AddSingleton<PresenceStore>();

                var app = builder.Build();

                app.MapPost("/api/sightings", (SightingRequest request, PresenceStore store, HttpContext httpContext, IOptions<PresenceCollectorOptions> options) =>
                {
                    var shared = options.Value.SharedSecret?.Trim();
                    if (!string.IsNullOrWhiteSpace(shared))
                    {
                        var presented = httpContext.Request.Headers["X-iFate-Shared-Secret"].ToString();
                        if (!string.Equals(presented, shared, StringComparison.Ordinal))
                        {
                            return Results.Unauthorized();
                        }
                    }

                    store.UpsertSighting(request);
                    return Results.Text("{\"ok\":true}", "application/json");
                });

                await app.StartAsync();
                var client = app.GetTestClient();

                var req = new SightingRequest
                {
                    TimestampUtc = DateTime.UtcNow,
                    ClientId = "test-client",
                    Source = "Sonar",
                    Sender = "Sonar",
                    FateName = "Test FATE",
                    FateKey = "testfate",
                    TerritoryTypeRowId = 42,
                    ZoneName = "TestZone",
                    MapId = 5,
                    MapX = 12.3f,
                    MapY = 45.6f,
                    DetailLabel = "detail",
                    StateLabel = "Preparation",
                    ProgressPercent = 12.5f,
                    TimeRemainingSeconds = 300,
                };

                client.DefaultRequestHeaders.Add("X-iFate-Shared-Secret", "test-secret");
                var res = await client.PostAsJsonAsync("/api/sightings", req);
                res.EnsureSuccessStatusCode();

                var sightingsFile = Path.Combine(tempDir, "sightings-events.jsonl");
                Assert.True(File.Exists(sightingsFile));

                var lines = File.ReadAllLines(sightingsFile);
                Assert.NotEmpty(lines);

                var evt = JsonSerializer.Deserialize<SightingCollectorEvent>(lines[^1]);
                Assert.NotNull(evt);
                Assert.Equal("sighting", evt.Kind);
                Assert.Equal(req.ClientId, evt.ClientId);
                Assert.Equal(req.FateName, evt.FateName);
                Assert.Equal(req.TerritoryTypeRowId, evt.TerritoryTypeRowId);
                Assert.Equal(req.MapId, evt.MapId);
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }
    }
}
