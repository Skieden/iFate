using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Dalamud.Data;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using iFate;
using iFate.Content;
using iFate.Services;
using iFate.Services.Combat;
using iFate.Services.Combat.Backends;
using iFate.Services.Persistence;
using Lumina.Excel.Sheets;
using static iFate.Windows.FateDisplayHelpers;
using Telepo = FFXIVClientStructs.FFXIV.Client.Game.UI.Telepo;

namespace iFate.Windows;

public sealed partial class MainWindow : Window, IDisposable
{
    private void ApplyAllPendingCompletions(
        bool trackCampaign,
        ActivityJournalOrigin origin = ActivityJournalOrigin.Manual,
        bool allowOnlineLookup = true)
    {
        if (this.configuration.DisableApplyFeature)
        {
            this.LogApplyDisabledOnce(origin);
            return;
        }
        try
        {
            var pending = this.configuration.FateCompletions.Where(c => !c.Applied).ToList();
            if (pending.Count == 0) return;

            using var activityScope = this.PushActivityContext(origin, "Completions");

            var mapping = new Dictionary<string, (FateZoneContentEntry Entry, int Count, int Previous)>(StringComparer.OrdinalIgnoreCase);
            List<FateCompletionRecord> appliedRecords = [];

            foreach (var rec in pending)
            {
                try
                {
                    var mapped = this.MapCompletionToEntry(rec);
                    if (mapped is not null)
                    {
                        var state = this.EnsureProgressState(mapped);
                        if (!mapping.TryGetValue(mapped.ProgressKey, out var cur))
                        {
                            mapping[mapped.ProgressKey] = (mapped, 1, state.Current);
                        }
                        else
                        {
                            mapping[mapped.ProgressKey] = (cur.Entry, cur.Count + 1, cur.Previous);
                        }

                        appliedRecords.Add(rec);
                    }
                }
                catch (Exception ex)
                {
                    this.ReportRuntimeWarning("Bulk apply", $"Failed to prepare detected completion {rec.Key} for bulk apply.", ex);
                }
            }

            if (mapping.Count == 0)
            {
                this.LogPendingCompletionMappingDiagnostics(pending);

                if (allowOnlineLookup)
                {
                    // Use locally known completion identity; never scrape search pages to guess progress.
                    try
                    {
                        this.pluginLog?.Information("Checking local game identity for pending completions.");
                        foreach (var p in pending)
                        {
                            try
                            {
                                var online = this.TryMapCompletionFromGameIdentity(p);
                                if (online is not null)
                                {
                                    var state = this.EnsureProgressState(online);
                                    if (!mapping.TryGetValue(online.ProgressKey, out var cur))
                                    {
                                        mapping[online.ProgressKey] = (online, 1, state.Current);
                                    }
                                    else
                                    {
                                        mapping[online.ProgressKey] = (cur.Entry, cur.Count + 1, cur.Previous);
                                    }

                                    appliedRecords.Add(p);
                                    this.pluginLog?.Information("Identity-mapped {Key} -> {ProgressKey}", p.Key, online.ProgressKey);
                                }
                            }
                            catch (Exception ex)
                            {
                                this.pluginLog?.Warning(ex, "Game identity mapping failed for {Key}", p.Key);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        this.pluginLog?.Warning(ex, "Game identity mapping attempt failed.");
                    }
                }
                else
                {
                    this.pluginLog?.Debug("Skipping secondary identity lookup for automated pending completion processing.");
                }

                if (mapping.Count == 0)
                {
                    this.RecordPendingCompletionMappingWait(origin, pending, trackCampaign);
                    this.ShowToast("No ready completions could be mapped. Open pending completions to map manually.", 3500, new Vector4(0.92f, 0.42f, 0.42f, 1f));
                    return;
                }
            }

            this.ClearPendingCompletionMappingWait();
            this.RecordActivity(
                origin,
                "Completions",
                "Applying ready completions",
                $"Pending={pending.Count}, trackCampaign={trackCampaign}. CampaignTargets={mapping.Count}.");

            var states = mapping.ToDictionary(pair => pair.Key,
                pair => this.configuration.FateProgress.Single(state => state.ProgressKey == pair.Key), StringComparer.OrdinalIgnoreCase);
            var updates = mapping.Select(pair => (State: states[pair.Key], Count: pair.Value.Count,
                InventoryBacked: FateContentCatalog.TryGetInventoryItemId(pair.Key, out _)
                    || this.configuration.ProgressKeyToItemId.TryGetValue(pair.Key, out var itemId) && itemId != 0)).ToArray();
            CompletionCreditBatch.Commit(updates, appliedRecords, trackCampaign, DateTime.UtcNow, this.configuration.Save);
            this.lastBulkApplySnapshot = mapping.Select(k => (k.Value.Entry, k.Value.Previous)).ToList();
            this.lastBulkAppliedCompletionRecords = appliedRecords.ToList();
            this.lastBulkApplyUtc = DateTime.UtcNow;

            this.RecordActivity(
                origin,
                "Completions",
                "Bulk-applied ready completions",
                $"Applied {appliedRecords.Count} completion(s) across {mapping.Count} campaign target(s). TrackCampaign={trackCampaign}.");
            this.pluginLog?.Information(
                "Bulk-applied {Count} ready completions across {CampaignTargets} campaign target(s)",
                appliedRecords.Count,
                mapping.Count);
            this.ShowToast($"Applied {appliedRecords.Count} ready completion(s)", 3500);
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "ApplyAllPendingCompletions threw");
        }
    }

    private void LogApplyDisabledOnce(ActivityJournalOrigin origin)
    {
        var now = DateTime.UtcNow;
        if ((now - this.lastApplyDisabledLogUtc).TotalSeconds < 30d)
        {
            return;
        }

        this.lastApplyDisabledLogUtc = now;
        this.RecordActivity(
            origin,
            "Completions",
            "Apply blocked",
            "Apply feature is disabled by configuration; pending completions will remain queued.");
        this.pluginLog?.Information("Completion apply skipped because DisableApplyFeature==true.");
    }

    private void LogPendingCompletionMappingDiagnostics(IReadOnlyList<FateCompletionRecord> pending)
    {
        var now = DateTime.UtcNow;
        if (!this.configuration.EnableDebugDetails
            || (now - this.lastPendingCompletionDiagnosticsUtc) < PendingCompletionDiagnosticsCooldown)
        {
            return;
        }

        this.lastPendingCompletionDiagnosticsUtc = now;

        try
        {
            this.pluginLog?.Debug("Bulk apply mapping produced no targets. PendingCount={Count}", pending.Count);
            foreach (var p in pending.Take(8))
            {
                this.pluginLog?.Debug("Pending completion: Key={Key}, Name='{Name}', Territory={Territory}", p.Key, p.Name, p.TerritoryTypeRowId);
            }

            foreach (var p in pending.Take(8))
            {
                var recTokens = new HashSet<string>(this.TokenizeFateName(p.Name ?? string.Empty), StringComparer.OrdinalIgnoreCase);
                var scored = FateContentCatalog.AllEntries()
                    .Select(e =>
                    {
                        var titleTokens = new HashSet<string>(this.TokenizeFateName(e.Title ?? string.Empty), StringComparer.OrdinalIgnoreCase);
                        var zoneTokens = new HashSet<string>(this.TokenizeFateName(e.ZoneName ?? string.Empty), StringComparer.OrdinalIgnoreCase);
                        var keyTokens = new HashSet<string>(this.TokenizeFateName(((e.ProgressKey ?? string.Empty) + " " + (e.CampaignKey ?? string.Empty)).Trim()), StringComparer.OrdinalIgnoreCase);
                        var score = recTokens.Intersect(titleTokens).Count() * 4
                                    + recTokens.Intersect(zoneTokens).Count() * 2
                                    + recTokens.Intersect(keyTokens).Count();
                        return (Entry: e, Score: score);
                    })
                    .OrderByDescending(x => x.Score)
                    .Take(3)
                    .ToList();

                this.pluginLog?.Debug("Pending {Key} top candidates: {Candidates}", p.Key, string.Join(", ", scored.Select(s => $"{s.Entry.Title}({s.Score})")));
            }
        }
        catch (Exception ex)
        {
            this.pluginLog?.Debug(ex, "Pending mapping diagnostics failed.");
        }
    }

    private void RecordPendingCompletionMappingWait(ActivityJournalOrigin origin, IReadOnlyList<FateCompletionRecord> pending, bool trackCampaign)
    {
        var fingerprint = string.Join('|', pending
            .OrderBy(record => record.Key, StringComparer.Ordinal)
            .Take(8)
            .Select(record => record.Key));
        var now = DateTime.UtcNow;
        if (string.Equals(this.lastPendingCompletionWaitFingerprint, fingerprint, StringComparison.Ordinal)
            && (now - this.lastPendingCompletionWaitUtc) <= TimeSpan.FromSeconds(30))
        {
            return;
        }

        this.lastPendingCompletionWaitFingerprint = fingerprint;
        this.lastPendingCompletionWaitUtc = now;
        var sample = string.Join(", ", pending.Take(3).Select(record => record.Name));
        this.RecordActivity(
            origin,
            "Completions",
            "Pending completions waiting for mapping",
            $"Pending={pending.Count}, trackCampaign={trackCampaign}. Sample={sample}.");
    }

    // Resolve only known territory identity. Ambiguous records remain pending for
    // manual mapping instead of guessing progress from unrelated search-page text.
    private FateZoneContentEntry? TryMapCompletionFromGameIdentity(FateCompletionRecord rec)
    {
        var territory = CompletionIdentityPolicy.ResolveTerritory(rec.TerritoryTypeRowId, rec.Key);
        if (territory == 0) return null;
        var entries = this.GetZoneContentEntries(territory);
        if (entries.Count == 1) return entries[0];
        var tracked = entries.Where(e => this.configuration.FateProgress.Any(p => p.IsTracked && p.ProgressKey == e.ProgressKey)).ToArray();
        return tracked.Length == 1 ? tracked[0] : null;
    }

    private void ClearPendingCompletionMappingWait()
    {
        this.lastPendingCompletionWaitFingerprint = null;
        this.lastPendingCompletionWaitUtc = DateTime.MinValue;
    }
}
