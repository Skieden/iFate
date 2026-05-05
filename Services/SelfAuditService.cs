using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using iFate.Services.Persistence;

namespace iFate.Services
{
    public sealed class SelfAuditService : IDisposable
    {
        private readonly IDalamudPluginInterface pluginInterface;
        private readonly RuntimeDiagnostics diagnostics;
        private readonly ActivityJournal? activityJournal;
        private readonly IPluginLog? pluginLog;
        private readonly MovementIpc movementIpc;
        private readonly Configuration? configuration;
        private Timer? periodicTimer;

        public SelfAuditService(IDalamudPluginInterface pluginInterface, RuntimeDiagnostics diagnostics, ActivityJournal? activityJournal = null, Configuration? configuration = null, IPluginLog? pluginLog = null)
        {
            this.pluginInterface = pluginInterface;
            this.diagnostics = diagnostics;
            this.activityJournal = activityJournal;
            this.configuration = configuration;
            this.pluginLog = pluginLog;
            this.movementIpc = new MovementIpc(pluginInterface, pluginLog);
        }

        public void StartPeriodicAudit(TimeSpan interval)
        {
            try
            {
                this.periodicTimer = new Timer(_ => { try { RunAudit(); } catch { } }, null, TimeSpan.Zero, interval);
            }
            catch { }
        }

        public void StopPeriodicAudit()
        {
            try { this.periodicTimer?.Dispose(); this.periodicTimer = null; } catch { }
        }

        public string RunAudit()
        {
            try
            {
                var baseDir = this.pluginInterface.ConfigDirectory?.FullName ?? AppContext.BaseDirectory ?? Environment.CurrentDirectory;
                Directory.CreateDirectory(baseDir);

                var summary = this.diagnostics.GetSummary();
                var entries = this.diagnostics.GetSnapshot().Take(50).ToArray();

                var probePath = Path.GetFullPath(baseDir);
                var probeExists = false;
                var telemetryExists = File.Exists(CombatTelemetryStore.GetTelemetryPath(probePath))
                    || File.Exists(CombatTelemetryStore.GetSummaryPath(probePath));

                var movement = new
                {
                    IsVnavmeshAvailable = this.movementIpc.IsVnavmeshAvailable(),
                    IsVnavmeshReady = this.movementIpc.IsVnavmeshReady(),
                    Waypoints = SafeGetWaypoints()
                };

                var configSnapshot = new
                {
                    CombatEngine = this.configuration?.CombatEngine.ToString() ?? "(unknown)",
                    EnableCombatAvoidance = this.configuration?.EnableCombatAvoidance ?? false,
                    EnableCombatMobility = this.configuration?.EnableCombatMobility ?? false,
                    EnableBossModCombatEngine = this.configuration?.EnableBossModCombatEngine ?? false,
                    BossModCombatPresetName = this.configuration?.BossModCombatPresetName ?? string.Empty
                };

                var telemetrySummary = SafeReadJsonFile(CombatTelemetryStore.GetSummaryPath(probePath));
                var probeJson = SafeReadProbeJson(probePath);

                var obj = new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Config = configSnapshot,
                    Movement = movement,
                    ProbeFilesPresent = probeExists,
                    TelemetryFilesPresent = telemetryExists,
                    TelemetrySummary = telemetrySummary,
                    ProbeJson = probeJson,
                    Diagnostics = new
                    {
                        Summary = summary,
                        Recent = entries
                    }
                };

                var outName = $"self_audit_{DateTime.UtcNow:yyyyMMddTHHmmss}.json";
                var outPath = Path.Combine(baseDir, outName);
                var opts = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(outPath, JsonSerializer.Serialize(obj, opts));

                try { this.activityJournal?.Record(ActivityJournalOrigin.System, "SelfAudit", "Run", outPath); } catch { }
                return outPath;
            }
            catch (Exception ex)
            {
                try { this.diagnostics.ReportError("SelfAudit", "Audit failed.", ex, mirrorToExternalLog: true); } catch { }
                return string.Empty;
            }
        }

        private object? SafeReadJsonFile(string path)
        {
                try
                {
                    if (!File.Exists(path)) return null;
                    var fi = new FileInfo(path);
                    return new
                    {
                        FileName = Path.GetFileName(path),
                        Length = fi.Length,
                        LastModifiedUtc = fi.LastWriteTimeUtc
                    };
                }
                catch
                {
                    return null;
                }
        }

        private object? SafeReadProbeJson(string probeDir)
        {
                try
                {
                    if (!Directory.Exists(probeDir)) return null;
                    var f = string.Empty;
                    if (string.IsNullOrWhiteSpace(f) || !File.Exists(f)) return null;
                    var fi = new FileInfo(f);
                    return new
                    {
                        FileName = Path.GetFileName(f),
                        Length = fi.Length,
                        LastModifiedUtc = fi.LastWriteTimeUtc
                    };
                }
                catch
                {
                    return null;
                }
        }

        private object SafeGetWaypoints()
        {
                try
                {
                    var wps = this.movementIpc.ListWaypoints();
                    if (wps is null) return new { Count = 0, HasWaypoints = false };
                    return new
                    {
                        Count = wps.Count,
                        HasWaypoints = wps.Count > 0
                    };
                }
                catch
                {
                    return new { Count = 0, HasWaypoints = false };
                }
        }

        public void Dispose()
        {
            try { this.periodicTimer?.Dispose(); } catch { }
        }
    }
}
