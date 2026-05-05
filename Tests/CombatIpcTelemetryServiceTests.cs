using System.Text.Json;
using iFate.Services;
using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class CombatIpcTelemetryServiceTests
{
    [Fact]
    public void GetContextualStats_FiltersByBackendTerritoryAndJob()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "iFate-CombatIpcTelemetryServiceTests", Guid.NewGuid().ToString("N"));
        var telemetryDir = tempRoot;
        Directory.CreateDirectory(telemetryDir);
        var telemetryPath = Path.Combine(telemetryDir, "combat_telemetry.jsonl");

        try
        {
            var lines = new[]
            {
                JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = "Combat.BossMod.Start",
                    Success = true,
                    TerritoryTypeRowId = 130u,
                    JobId = 19u,
                }),
                JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = "Combat.BossMod.Start",
                    Success = false,
                    TerritoryTypeRowId = 130u,
                    JobId = 19u,
                }),
                JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = "Combat.BossMod.Start",
                    Success = true,
                    TerritoryTypeRowId = 131u,
                    JobId = 19u,
                }),
                JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = "Combat.WrathCombo.Start",
                    Success = true,
                    TerritoryTypeRowId = 130u,
                    JobId = 19u,
                }),
            };
            File.WriteAllLines(telemetryPath, lines);

            var service = new CombatIpcTelemetryService(tempRoot);
            var stats = service.GetContextualStats(new CombatTelemetryContext(
                BackendKey: "BossMod",
                TerritoryTypeRowId: 130u,
                JobId: 19u,
                Behavior: FateBehaviorType.GenericCombat,
                FateKey: "130|fate-a",
                Stage: "Start"));

            Assert.Equal(2, stats.Total);
            Assert.Equal(1, stats.Success);
            Assert.Equal(50.0, stats.SuccessRate, 1);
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
    public void GetContextualStats_ParsesTerritoryAndJobFromArgsPayload()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "iFate-CombatIpcTelemetryServiceTests", Guid.NewGuid().ToString("N"));
        var telemetryDir = tempRoot;
        Directory.CreateDirectory(telemetryDir);
        var telemetryPath = Path.Combine(telemetryDir, "combat_telemetry.jsonl");

        try
        {
            var lines = new[]
            {
                JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = "Combat.WrathCombo.Start",
                    Success = true,
                    Args = new object[]
                    {
                        new
                        {
                            FateKey = "130|fate-a",
                            FateName = "FATE-A",
                            TerritoryTypeRowId = 130u,
                            JobId = 19u,
                            Behavior = "GenericCombat",
                            Stage = "Start",
                        },
                    },
                }),
                JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = "Combat.WrathCombo.Start",
                    Success = false,
                    Args = new object[]
                    {
                        new
                        {
                            FateKey = "130|fate-a",
                            FateName = "FATE-A",
                            TerritoryTypeRowId = 130u,
                            JobId = 19u,
                            Behavior = "GenericCombat",
                            Stage = "Start",
                        },
                    },
                }),
            };
            File.WriteAllLines(telemetryPath, lines);

            var service = new CombatIpcTelemetryService(tempRoot);
            var stats = service.GetContextualStats(new CombatTelemetryContext(
                BackendKey: "WrathCombo",
                TerritoryTypeRowId: 130u,
                JobId: 19u,
                Behavior: FateBehaviorType.GenericCombat,
                FateKey: "130|fate-a",
                Stage: "Start"));

            Assert.Equal(2, stats.Total);
            Assert.Equal(1, stats.Success);
            Assert.Equal(50.0, stats.SuccessRate, 1);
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
    public void GetContextualStats_FiltersByStage()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "iFate-CombatIpcTelemetryServiceTests", Guid.NewGuid().ToString("N"));
        var telemetryDir = tempRoot;
        Directory.CreateDirectory(telemetryDir);
        var telemetryPath = Path.Combine(telemetryDir, "combat_telemetry.jsonl");

        try
        {
            var lines = new[]
            {
                JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = "Combat.BossMod.Start",
                    Success = true,
                    TerritoryTypeRowId = 130u,
                    JobId = 19u,
                }),
                JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = "Combat.BossMod.Stop",
                    Success = false,
                    TerritoryTypeRowId = 130u,
                    JobId = 19u,
                }),
            };
            File.WriteAllLines(telemetryPath, lines);

            var service = new CombatIpcTelemetryService(tempRoot);
            var startStats = service.GetContextualStats(new CombatTelemetryContext(
                BackendKey: "BossMod",
                TerritoryTypeRowId: 130u,
                JobId: 19u,
                Behavior: FateBehaviorType.GenericCombat,
                FateKey: "130|fate-a",
                Stage: "Start"));
            var stopStats = service.GetContextualStats(new CombatTelemetryContext(
                BackendKey: "BossMod",
                TerritoryTypeRowId: 130u,
                JobId: 19u,
                Behavior: FateBehaviorType.GenericCombat,
                FateKey: "130|fate-a",
                Stage: "Stop"));

            Assert.Equal(1, startStats.Total);
            Assert.Equal(100.0, startStats.SuccessRate, 1);
            Assert.Equal(1, stopStats.Total);
            Assert.Equal(0.0, stopStats.SuccessRate, 1);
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
    public void GetContextualStopOutcomeStats_FiltersByOutcomeTag()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "iFate-CombatIpcTelemetryServiceTests", Guid.NewGuid().ToString("N"));
        var telemetryDir = tempRoot;
        Directory.CreateDirectory(telemetryDir);
        var telemetryPath = Path.Combine(telemetryDir, "combat_telemetry.jsonl");

        try
        {
            var lines = new[]
            {
                JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = "Combat.BossMod.Stop",
                    Success = true,
                    Detail = "reason=FATE completed;outcome=fate-complete;clear=False;duration=30-60s",
                    TerritoryTypeRowId = 130u,
                    JobId = 19u,
                }),
                JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = "Combat.BossMod.Stop",
                    Success = true,
                    Detail = "reason=handoff failed;outcome=failure-recovery;clear=False;duration=10-30s",
                    TerritoryTypeRowId = 130u,
                    JobId = 19u,
                }),
            };
            File.WriteAllLines(telemetryPath, lines);

            var service = new CombatIpcTelemetryService(tempRoot);
            var completeStats = service.GetContextualStopOutcomeStats(new CombatTelemetryContext(
                BackendKey: "BossMod",
                TerritoryTypeRowId: 130u,
                JobId: 19u,
                Behavior: FateBehaviorType.GenericCombat,
                FateKey: "130|fate-a",
                Stage: "Stop"), "fate-complete");
            var failureStats = service.GetContextualStopOutcomeStats(new CombatTelemetryContext(
                BackendKey: "BossMod",
                TerritoryTypeRowId: 130u,
                JobId: 19u,
                Behavior: FateBehaviorType.GenericCombat,
                FateKey: "130|fate-a",
                Stage: "Stop"), "failure-recovery");

            Assert.Equal(1, completeStats.Total);
            Assert.Equal(100.0, completeStats.SuccessRate, 1);
            Assert.Equal(1, failureStats.Total);
            Assert.Equal(100.0, failureStats.SuccessRate, 1);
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
    public void GetContextualStopOutcomeStats_TreatsOutcomeFilterCaseInsensitively()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "iFate-CombatIpcTelemetryServiceTests", Guid.NewGuid().ToString("N"));
        var telemetryDir = tempRoot;
        Directory.CreateDirectory(telemetryDir);
        var telemetryPath = Path.Combine(telemetryDir, "combat_telemetry.jsonl");

        try
        {
            var lines = new[]
            {
                JsonSerializer.Serialize(new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = "Combat.WrathCombo.Stop",
                    Success = true,
                    Detail = "reason=ok;outcome=FATE-COMPLETE;clear=False;duration=30-60s",
                    TerritoryTypeRowId = 130u,
                    JobId = 19u,
                }),
            };
            File.WriteAllLines(telemetryPath, lines);

            var service = new CombatIpcTelemetryService(tempRoot);
            var stats = service.GetContextualStopOutcomeStats(new CombatTelemetryContext(
                BackendKey: "WrathCombo",
                TerritoryTypeRowId: 130u,
                JobId: 19u,
                Behavior: FateBehaviorType.GenericCombat,
                FateKey: "130|fate-a",
                Stage: "Stop"), "fate-complete");

            Assert.Equal(1, stats.Total);
            Assert.Equal(100.0, stats.SuccessRate, 1);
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
    public void GetContextualStats_ReadsEncryptedTelemetryLines()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "iFate-CombatIpcTelemetryServiceTests", Guid.NewGuid().ToString("N"));
        var telemetryDir = tempRoot;
        Directory.CreateDirectory(telemetryDir);
        var telemetryPath = Path.Combine(telemetryDir, "combat_telemetry.jsonl");

        try
        {
            var line = JsonSerializer.Serialize(new
            {
                TimestampUtc = DateTime.UtcNow,
                Name = "Combat.BossMod.Start",
                Success = true,
                TerritoryTypeRowId = 130u,
                JobId = 19u,
            });
            var encrypted = TelemetryEncryption.EncryptLine(line);
            Assert.False(string.IsNullOrWhiteSpace(encrypted));
            File.WriteAllText(telemetryPath, encrypted);

            var service = new CombatIpcTelemetryService(tempRoot);
            var stats = service.GetContextualStats(new CombatTelemetryContext(
                BackendKey: "BossMod",
                TerritoryTypeRowId: 130u,
                JobId: 19u,
                Behavior: FateBehaviorType.GenericCombat,
                FateKey: "130|fate-a",
                Stage: "Start"));

            Assert.Equal(1, stats.Total);
            Assert.Equal(1, stats.Success);
            Assert.Equal(100.0, stats.SuccessRate, 1);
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
