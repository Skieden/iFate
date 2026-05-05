using iFate.Services.Persistence;
using Xunit;

namespace iFate.Tests;

public sealed class CombatTelemetryStoreTests
{
    [Fact]
    public void MigrateFromLegacy_CopiesLegacyTelemetryAndSummary_WhenTargetFilesAreMissing()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "iFate-CombatTelemetryStoreTests", Guid.NewGuid().ToString("N"));
        var legacyDir = Path.Combine(tempRoot, "third_party", "Questionable");
        Directory.CreateDirectory(legacyDir);
        Directory.CreateDirectory(tempRoot);

        try
        {
            var legacyTelemetry = Path.Combine(legacyDir, "ipc_telemetry.jsonl");
            var legacySummary = Path.Combine(legacyDir, "ipc_telemetry_summary.json");
            File.WriteAllText(legacyTelemetry, "{\"Name\":\"Combat.BossMod.Start\",\"Success\":true}");
            File.WriteAllText(legacySummary, "[{\"Name\":\"Combat.BossMod.Start\",\"Total\":1}]");

            var store = new CombatTelemetryStore(tempRoot);
            store.MigrateFromLegacy();

            Assert.True(File.Exists(store.TelemetryPath));
            Assert.True(File.Exists(store.SummaryPath));
            Assert.Contains("Combat.BossMod.Start", File.ReadAllText(store.TelemetryPath));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void MigrateFromLegacy_DoesNotOverwriteExistingNewTelemetry()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "iFate-CombatTelemetryStoreTests", Guid.NewGuid().ToString("N"));
        var legacyDir = Path.Combine(tempRoot, "third_party", "Questionable");
        Directory.CreateDirectory(legacyDir);
        Directory.CreateDirectory(tempRoot);

        try
        {
            var legacyTelemetry = Path.Combine(legacyDir, "ipc_telemetry.jsonl");
            File.WriteAllText(legacyTelemetry, "{\"Name\":\"Legacy.Entry\",\"Success\":true}");

            var store = new CombatTelemetryStore(tempRoot);
            File.WriteAllText(store.TelemetryPath, "{\"Name\":\"New.Entry\",\"Success\":true}");

            store.MigrateFromLegacy();

            var content = File.ReadAllText(store.TelemetryPath);
            Assert.Contains("New.Entry", content);
            Assert.DoesNotContain("Legacy.Entry", content);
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