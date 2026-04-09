using System;
using System.IO;
using Xunit;
using iFate.Services;

namespace iFate.Tests
{
    public class IpcPreferenceServiceTests
    {
        [Fact]
        public void OrdersCandidates_ByProbeAndTelemetry()
        {
            var tmp = Path.Combine(Path.GetTempPath(), "ifate_ipc_pref_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            var probeDir = Path.Combine(tmp, "third_party", "Questionable");
            Directory.CreateDirectory(probeDir);

            var priorities = new[] {
                new { Name = "IpcA", Score = 90 },
                new { Name = "IpcB", Score = 50 },
                new { Name = "IpcC", Score = 10 }
            };
            File.WriteAllText(Path.Combine(probeDir, "ipc_priorities.json"), System.Text.Json.JsonSerializer.Serialize(priorities));

            var telemetry = new[] {
                new { Name = "IpcC", Total = 10, Success = 9, SuccessRate = 90.0 },
                new { Name = "IpcB", Total = 10, Success = 8, SuccessRate = 80.0 }
            };
            File.WriteAllText(Path.Combine(probeDir, "ipc_telemetry_summary.json"), System.Text.Json.JsonSerializer.Serialize(telemetry));

            var svc = new IpcPreferenceService(tmp);
            var candidates = new[] { "IpcA", "IpcB", "IpcC", "IpcD" };
            var ordered = svc.GetPreferredNames(candidates);

            // Expected ordering given combine weights (60% probe, 40% telemetry): B, A, C, D
            Assert.Equal("IpcB", ordered[0]);
            Assert.Equal("IpcA", ordered[1]);
            Assert.Equal("IpcC", ordered[2]);
            Assert.Equal("IpcD", ordered[3]);

            try { Directory.Delete(tmp, true); } catch { }
        }
    }
}
