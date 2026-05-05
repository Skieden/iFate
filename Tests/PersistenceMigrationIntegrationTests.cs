using System.Text.Json;
using iFate.Services;
using iFate.Services.Combat;
using iFate.Services.Persistence;
using Xunit;

namespace iFate.Tests;

public sealed class PersistenceMigrationIntegrationTests
{
    [Fact]
    public void LegacyCombatTelemetryArtifacts_MigrateAndAreConsumedFromConfigDirectory()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "iFate-PersistenceMigrationIntegrationTests", Guid.NewGuid().ToString("N"));
        var legacyDir = Path.Combine(tempRoot, "third_party", "Questionable");
        Directory.CreateDirectory(legacyDir);
        Directory.CreateDirectory(tempRoot);

        try
        {
            var legacyTelemetryPath = Path.Combine(legacyDir, "ipc_telemetry.jsonl");
            var legacySummaryPath = Path.Combine(legacyDir, "ipc_telemetry_summary.json");

            string[] telemetryLines =
            [
                JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = "Combat.BossMod.Start",
                    Success = true,
                    TerritoryTypeRowId = 130u,
                    JobId = 19u,
                }),
            ];
            File.WriteAllLines(legacyTelemetryPath, telemetryLines);

            var summary = new[]
            {
                new { Name = "IpcB", Total = 10, Success = 9, SuccessRate = 90.0 },
            };
            File.WriteAllText(legacySummaryPath, JsonSerializer.Serialize(summary));
            var combatTelemetryStore = new CombatTelemetryStore(tempRoot);
            combatTelemetryStore.MigrateFromLegacy();

            Assert.True(File.Exists(combatTelemetryStore.TelemetryPath));
            Assert.True(File.Exists(combatTelemetryStore.SummaryPath));

            var telemetryService = new CombatIpcTelemetryService(tempRoot);
            var stats = telemetryService.GetContextualStats(new CombatTelemetryContext(
                BackendKey: "BossMod",
                TerritoryTypeRowId: 130u,
                JobId: 19u,
                Behavior: FateBehaviorType.GenericCombat,
                FateKey: "130|fate-a",
                Stage: "Start"));
            Assert.Equal(1, stats.Total);
            Assert.Equal(1, stats.Success);

        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }
}