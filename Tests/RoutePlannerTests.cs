using System;
using System.IO;
using System.Text.Json;
using Xunit;

namespace iFate.Tests
{
    public class RoutePlannerTests
    {
        [Fact]
        public void ZonesJson_IfPresent_ParsesAndHasExpectedShape()
        {
            var baseDir = AppContext.BaseDirectory ?? Directory.GetCurrentDirectory();
            var candidates = new[] {
                Path.Combine(baseDir, "Content", "RoutePlanner", "zones.json"),
                Path.Combine(baseDir, "..", "Content", "RoutePlanner", "zones.json"),
                Path.Combine(baseDir, "..", "..", "Content", "RoutePlanner", "zones.json"),
            };

            string? found = null;
            foreach (var c in candidates)
            {
                if (File.Exists(c)) { found = c; break; }
            }

            if (found is null)
            {
                // zones.json not present in this test environment; treat as a no-op
                return;
            }

            var text = File.ReadAllText(found);
            var doc = JsonDocument.Parse(text);
            Assert.NotNull(doc);

            var root = doc.RootElement;
            var ok = false;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("loop", out var loop) && loop.ValueKind == JsonValueKind.Array)
                {
                    ok = loop.GetArrayLength() > 0;
                }

                if (!ok && root.TryGetProperty("zones", out var zones) && zones.ValueKind == JsonValueKind.Array)
                {
                    ok = zones.GetArrayLength() > 0;
                }
            }

            Assert.True(ok, "zones.json should contain a non-empty 'loop' or 'zones' array.");
        }

        [Fact]
        public void ZonesJson_IfPresent_HasFates()
        {
            var baseDir = AppContext.BaseDirectory ?? Directory.GetCurrentDirectory();
            var candidates = new[] {
                Path.Combine(baseDir, "Content", "RoutePlanner", "zones.json"),
                Path.Combine(baseDir, "..", "Content", "RoutePlanner", "zones.json"),
                Path.Combine(baseDir, "..", "..", "Content", "RoutePlanner", "zones.json"),
            };

            string? found = null;
            foreach (var c in candidates)
            {
                if (File.Exists(c)) { found = c; break; }
            }

            if (found is null)
            {
                // no zones.json in test environment; no-op
                return;
            }

            var text = File.ReadAllText(found);
            var doc = JsonDocument.Parse(text);
            Assert.NotNull(doc);

            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                // not an object, nothing to assert
                return;
            }

            if (!root.TryGetProperty("zones", out var zones) || zones.ValueKind != JsonValueKind.Array)
            {
                // no zones array to inspect
                return;
            }

            var hasFates = false;
            foreach (var zone in zones.EnumerateArray())
            {
                if (zone.ValueKind != JsonValueKind.Object) continue;
                if (zone.TryGetProperty("fates", out var fates) && fates.ValueKind == JsonValueKind.Array && fates.GetArrayLength() > 0)
                {
                    hasFates = true;
                    break;
                }
            }

            Assert.True(hasFates, "zones.json should include at least one zone object with a non-empty 'fates' array.");
        }
    }
}
