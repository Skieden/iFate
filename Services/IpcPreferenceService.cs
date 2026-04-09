using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace iFate.Services
{
    public sealed class IpcPreferenceService
    {
        private readonly string baseDir;

        public IpcPreferenceService(string? baseDirectory = null)
        {
            this.baseDir = baseDirectory ?? AppContext.BaseDirectory ?? Environment.CurrentDirectory;
        }

        public string[] GetPreferredNames(IEnumerable<string> candidates)
        {
            var list = candidates?.ToArray() ?? Array.Empty<string>();
            try
            {
                var probeDir = Path.Combine(this.baseDir, "third_party", "Questionable");
                var prioritiesPath = Path.Combine(probeDir, "ipc_priorities.json");
                var telemetryPath = Path.Combine(probeDir, "ipc_telemetry_summary.json");
                var prefsPath = Path.Combine(this.baseDir, "ipc_preferences.json");

                // default weights
                double probeWeight = 60.0;
                double telemetryWeight = 40.0;
                bool dynamicEnabled = true;

                if (File.Exists(prefsPath))
                {
                    try
                    {
                        var txt = File.ReadAllText(prefsPath);
                        var el = JsonSerializer.Deserialize<JsonElement>(txt);
                        if (el.ValueKind == JsonValueKind.Object)
                        {
                            if (el.TryGetProperty("ProbeWeight", out var pw) && pw.TryGetDouble(out var pd)) probeWeight = pd;
                            if (el.TryGetProperty("TelemetryWeight", out var tw) && tw.TryGetDouble(out var td)) telemetryWeight = td;
                            if (el.TryGetProperty("EnableDynamic", out var ed) && ed.ValueKind == JsonValueKind.False) dynamicEnabled = false;
                        }
                    }
                    catch { }
                }

                // If dynamic selection is disabled, return the candidates in provided order
                if (!dynamicEnabled)
                {
                    return list;
                }

                var probeScores = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                if (File.Exists(prioritiesPath))
                {
                    try
                    {
                        var text = File.ReadAllText(prioritiesPath);
                        var docs = JsonSerializer.Deserialize<JsonElement[]>(text);
                        if (docs is not null)
                        {
                            foreach (var el in docs)
                            {
                                if (!el.TryGetProperty("Name", out var nameEl)) continue;
                                var name = nameEl.GetString();
                                var score = 50;
                                if (el.TryGetProperty("Score", out var scoreEl) && scoreEl.TryGetInt32(out var s)) score = s;
                                if (!string.IsNullOrEmpty(name)) probeScores[name] = score;
                            }
                        }
                    }
                    catch { }
                }

                var telemetryScores = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                if (File.Exists(telemetryPath))
                {
                    try
                    {
                        var text = File.ReadAllText(telemetryPath);
                        var docs = JsonSerializer.Deserialize<JsonElement[]>(text);
                        if (docs is not null)
                        {
                            foreach (var el in docs)
                            {
                                if (!el.TryGetProperty("Name", out var nameEl)) continue;
                                var name = nameEl.GetString();
                                double rate = 0.0;
                                if (el.TryGetProperty("SuccessRate", out var sr) && sr.TryGetDouble(out var d)) rate = d;
                                if (!string.IsNullOrEmpty(name)) telemetryScores[name] = rate;
                            }
                        }
                    }
                    catch { }
                }

                // Combine scores using configured weights (probeWeight + telemetryWeight = 100 ideally)
                var scored = list.Select(name =>
                {
                    var probe = probeScores.TryGetValue(name, out var p) ? p : 0;
                    var telem = telemetryScores.TryGetValue(name, out var t) ? t : 0.0;
                    var final = (probeWeight / 100.0) * probe + (telemetryWeight / 100.0) * telem;
                    return new { Name = name, Score = final };
                })
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.Name)
                .ToArray();

                return scored;
            }
            catch
            {
                return list;
            }
        }
    }
}
