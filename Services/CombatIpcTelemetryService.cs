using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using iFate.Services.Combat;
using iFate.Services.Persistence;

namespace iFate.Services
{
    internal sealed class CombatIpcTelemetryService
    {
        private readonly Dictionary<string, CombatTelemetryStats> contextualCache = new(StringComparer.Ordinal);
        private DateTime contextualCacheUtc = DateTime.MinValue;
        private readonly string telemetryPath;

        public CombatIpcTelemetryService(string? baseDir = null)
        {
            var dir = ResolveTelemetryDir(baseDir);
            this.telemetryPath = CombatTelemetryStore.GetTelemetryPath(dir);
        }

        private static string ResolveTelemetryDir(string? baseDir)
        {
            try
            {
                var baseDirectory = baseDir ?? AppContext.BaseDirectory ?? Environment.CurrentDirectory;
                if (!string.IsNullOrWhiteSpace(baseDir))
                {
                    Directory.CreateDirectory(baseDirectory);
                    return baseDirectory;
                }

                var legacyPath = CombatTelemetryStore.TryGetLegacyTelemetryPath(baseDirectory);
                if (!string.IsNullOrWhiteSpace(legacyPath))
                {
                    var legacyDir = Path.GetDirectoryName(legacyPath);
                    if (!string.IsNullOrWhiteSpace(legacyDir))
                    {
                        Directory.CreateDirectory(legacyDir);
                        return legacyDir;
                    }
                }

                Directory.CreateDirectory(baseDirectory);
                return baseDirectory;
            }
            catch
            {
                try
                {
                    var fallback = baseDir ?? Environment.CurrentDirectory;
                    Directory.CreateDirectory(fallback);
                    return fallback;
                }
                catch
                {
                    return Environment.CurrentDirectory;
                }
            }
        }

        // Read and aggregate telemetry lines. Lightweight, tolerant parsing.
        private IEnumerable<TelemetryLine> ReadTelemetryLines()
        {
            var results = new List<TelemetryLine>();
            if (!File.Exists(this.telemetryPath)) return results;
            string[] lines;
            try { lines = File.ReadAllLines(this.telemetryPath); } catch { return results; }

            foreach (var l in lines)
            {
                if (string.IsNullOrWhiteSpace(l)) continue;
                try
                {
                    var payload = l;
                    if (TelemetryEncryption.TryDecryptLine(l, out var decrypted)
                        && !string.IsNullOrWhiteSpace(decrypted))
                    {
                        payload = decrypted;
                    }

                    var el = JsonSerializer.Deserialize<JsonElement>(payload);
                    if (!el.TryGetProperty("Name", out var nameEl)) continue;
                    var name = nameEl.GetString() ?? string.Empty;
                    var success = false;
                    if (el.TryGetProperty("Success", out var successEl) && successEl.ValueKind == JsonValueKind.True) success = true;
                    var detail = el.TryGetProperty("Detail", out var detailEl) ? detailEl.GetString() ?? string.Empty : string.Empty;
                    var territoryTypeRowId = ReadTerritoryTypeRowId(el);
                    var jobId = ReadJobId(el);
                    results.Add(new TelemetryLine(name, success, territoryTypeRowId, jobId, detail));
                }
                catch { continue; }
            }

            return results;
        }

        // Returns total invocations and successes for entries where Name contains key (case-insensitive)
        public (int total, int success) GetStatsForKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return (0, 0);
            var total = 0;
            var success = 0;
            foreach (var line in ReadTelemetryLines())
            {
                if (line.Name?.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    total++;
                    if (line.Success) success++;
                }
            }

            return (total, success);
        }

        // Success rate in percent (0-100). If no samples, returns -1.
        public double GetSuccessRateForKey(string key)
        {
            var (t, s) = GetStatsForKey(key);
            if (t == 0) return -1.0;
            return 100.0 * s / t;
        }

        public CombatTelemetryStats GetContextualStats(CombatTelemetryContext context)
        {
            var normalized = NormalizeContext(context);
            if ((DateTime.UtcNow - this.contextualCacheUtc).TotalSeconds > 5d)
            {
                this.contextualCache.Clear();
                this.contextualCacheUtc = DateTime.UtcNow;
            }

            if (this.contextualCache.TryGetValue(normalized, out var cached))
            {
                return cached;
            }

            var total = 0;
            var success = 0;
            foreach (var line in ReadTelemetryLines())
            {
                if (!line.Name.Contains(context.BackendKey, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(context.Stage)
                    && !line.Name.EndsWith($".{context.Stage}", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (context.TerritoryTypeRowId != 0 && line.TerritoryTypeRowId != 0 && line.TerritoryTypeRowId != context.TerritoryTypeRowId)
                {
                    continue;
                }

                if (context.JobId != 0 && line.JobId != 0 && line.JobId != context.JobId)
                {
                    continue;
                }

                total++;
                if (line.Success)
                {
                    success++;
                }
            }

            var successRate = total == 0 ? -1.0 : (100.0 * success / total);
            var computed = new CombatTelemetryStats(total, success, successRate);
            this.contextualCache[normalized] = computed;
            return computed;
        }

        public CombatTelemetryStats GetContextualStopOutcomeStats(CombatTelemetryContext context, string outcome)
        {
            var normalized = NormalizeOutcomeContext(context, outcome);
            if ((DateTime.UtcNow - this.contextualCacheUtc).TotalSeconds > 5d)
            {
                this.contextualCache.Clear();
                this.contextualCacheUtc = DateTime.UtcNow;
            }

            if (this.contextualCache.TryGetValue(normalized, out var cached))
            {
                return cached;
            }

            var total = 0;
            var success = 0;
            foreach (var line in ReadTelemetryLines())
            {
                if (!line.Name.Contains(context.BackendKey, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(context.Stage)
                    && !line.Name.EndsWith($".{context.Stage}", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (context.TerritoryTypeRowId != 0 && line.TerritoryTypeRowId != 0 && line.TerritoryTypeRowId != context.TerritoryTypeRowId)
                {
                    continue;
                }

                if (context.JobId != 0 && line.JobId != 0 && line.JobId != context.JobId)
                {
                    continue;
                }

                if (!line.Detail.Contains($"outcome={outcome}", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                total++;
                if (line.Success)
                {
                    success++;
                }
            }

            var successRate = total == 0 ? -1.0 : (100.0 * success / total);
            var computed = new CombatTelemetryStats(total, success, successRate);
            this.contextualCache[normalized] = computed;
            return computed;
        }

        private static uint ReadTerritoryTypeRowId(JsonElement el)
        {
            if (el.TryGetProperty("TerritoryTypeRowId", out var direct) && TryReadUInt(direct, out var directValue))
            {
                return directValue;
            }

            if (el.TryGetProperty("Args", out var argsEl) && argsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var arg in argsEl.EnumerateArray())
                {
                    if (arg.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    if (arg.TryGetProperty("TerritoryTypeRowId", out var nested) && TryReadUInt(nested, out var nestedValue))
                    {
                        return nestedValue;
                    }
                }
            }

            return 0;
        }

        private static uint ReadJobId(JsonElement el)
        {
            if (el.TryGetProperty("JobId", out var direct) && TryReadUInt(direct, out var directValue))
            {
                return directValue;
            }

            if (el.TryGetProperty("Args", out var argsEl) && argsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var arg in argsEl.EnumerateArray())
                {
                    if (arg.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    if (arg.TryGetProperty("JobId", out var nested) && TryReadUInt(nested, out var nestedValue))
                    {
                        return nestedValue;
                    }
                }
            }

            return 0;
        }

        private static bool TryReadUInt(JsonElement element, out uint value)
        {
            if (element.ValueKind == JsonValueKind.Number && element.TryGetUInt32(out var numericValue))
            {
                value = numericValue;
                return true;
            }

            if (element.ValueKind == JsonValueKind.String
                && uint.TryParse(element.GetString(), out var parsedValue))
            {
                value = parsedValue;
                return true;
            }

            value = 0;
            return false;
        }

        private static string NormalizeContext(CombatTelemetryContext context)
            => string.Join(
                "|",
                context.BackendKey.Trim().ToLowerInvariant(),
                context.TerritoryTypeRowId.ToString(),
                context.JobId.ToString(),
                ((int)context.Behavior).ToString(),
                context.FateKey.Trim().ToLowerInvariant(),
                context.Stage.Trim().ToLowerInvariant());

        private static string NormalizeOutcomeContext(CombatTelemetryContext context, string outcome)
            => string.Join(
                "|",
                "outcome",
                context.BackendKey.Trim().ToLowerInvariant(),
                context.TerritoryTypeRowId.ToString(),
                context.JobId.ToString(),
                ((int)context.Behavior).ToString(),
                context.FateKey.Trim().ToLowerInvariant(),
                context.Stage.Trim().ToLowerInvariant(),
                outcome.Trim().ToLowerInvariant());

        private sealed record TelemetryLine(
            string Name,
            bool Success,
            uint TerritoryTypeRowId,
            uint JobId,
            string Detail);
    }
}
