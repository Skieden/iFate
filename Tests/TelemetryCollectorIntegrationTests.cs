using System;
using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TelemetryCollector;
using Xunit;

namespace iFate.Tests
{
    public class TelemetryCollectorIntegrationTests
    {
        [Fact]
        public void PresenceStore_UpsertSighting_PersistsSightingEvent()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "iFateTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var options = Options.Create(new PresenceCollectorOptions { DataDirectory = tempDir, ActiveThresholdSeconds = 120 });
                using var loggerFactory = LoggerFactory.Create(builder => { });
                var logger = loggerFactory.CreateLogger<PresenceStore>();
                var store = new PresenceStore(options, logger);

                var request = new SightingRequest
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

                store.UpsertSighting(request);

                var sightingsFile = Path.Combine(tempDir, "sightings-events.jsonl");
                Assert.True(File.Exists(sightingsFile), "Sighting events file should exist.");

                var lines = File.ReadAllLines(sightingsFile);
                Assert.True(lines.Length >= 1, "Sighting events file must contain at least one line.");

                var last = lines[^1];
                var evt = JsonSerializer.Deserialize<SightingCollectorEvent>(last);
                Assert.NotNull(evt);
                Assert.Equal("sighting", evt.Kind);
                Assert.Equal(request.ClientId, evt.ClientId);
                Assert.Equal(request.FateName, evt.FateName);
                Assert.Equal(request.TerritoryTypeRowId, evt.TerritoryTypeRowId);
                Assert.Equal(request.MapId, evt.MapId);
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }
    }
}
