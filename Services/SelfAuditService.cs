using System;
using System.IO;
using System.Linq;
using System.Text.Json;

using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using iFate.Services.Persistence;

namespace iFate.Services;

public sealed class SelfAuditService
{
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly RuntimeDiagnostics diagnostics;
    private readonly ActivityJournal? activityJournal;
    private readonly IPluginLog? pluginLog;
    private readonly MovementIpc movementIpc;
    private readonly Configuration? configuration;

    public SelfAuditService(
        IDalamudPluginInterface pluginInterface,
        RuntimeDiagnostics diagnostics,
        ActivityJournal? activityJournal = null,
        Configuration? configuration = null,
        IPluginLog? pluginLog = null)
    {
        this.pluginInterface = pluginInterface;
        this.diagnostics = diagnostics;
        this.activityJournal = activityJournal;
        this.configuration = configuration;
        this.pluginLog = pluginLog;
        this.movementIpc = new MovementIpc(new DefaultIpcProvider(pluginInterface), new DefaultPluginLogAdapter(pluginLog));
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

            var probeJson = SafeReadProbeJson(probePath);

            var obj = new
            {
                TimestampUtc = DateTime.UtcNow,
                Config = configSnapshot,
                Movement = movement,
                ProbeFilesPresent = probeExists,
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

            try
            {
                this.activityJournal?.Record(ActivityJournalOrigin.System, "SelfAudit", "Run", outPath);
            }
            catch (Exception ex)
            {
                this.pluginLog?.Warning(ex, "SelfAuditService: Failed to record activity journal");
            }
            return outPath;
        }
        catch (Exception ex)
        {
            try
            {
                this.diagnostics.ReportError("SelfAudit", "Audit failed.", ex, mirrorToExternalLog: true);
            }
            catch (Exception dex)
            {
                this.pluginLog?.Warning(dex, "SelfAuditService: Failed to report diagnostic error");
            }
            return string.Empty;
        }
    }

    private object? SafeReadProbeJson(string probeDir)
    {
        try
        {
            if (!Directory.Exists(probeDir)) return null;
            // The original logic checked an empty string `f`, which would always be false.
            // Leaving this as null since there is no concrete probe JSON file defined.
            return null;
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "SelfAuditService: SafeReadProbeJson failed for {Dir}", probeDir);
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
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "SelfAuditService: SafeGetWaypoints failed");
            return new { Count = 0, HasWaypoints = false };
        }
    }


}
