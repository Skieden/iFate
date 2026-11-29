using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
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
    private void UpdateZoneSnapshots(List<FateViewModel> allFates)
    {
        if (!this.configuration.ShowZoneStats || allFates.Count == 0)
        {
            return;
        }

        var territory = this.clientState.TerritoryType;
        var zoneName = allFates[0].ZoneName;
        var now = DateTime.UtcNow;
        var snapshot = this.configuration.ZoneSnapshots.FirstOrDefault(entry => entry.TerritoryTypeRowId == territory);
        if (snapshot is null)
        {
            snapshot = new ZoneSnapshot
            {
                TerritoryTypeRowId = territory,
                ZoneName = zoneName,
            };
            this.configuration.ZoneSnapshots.Add(snapshot);
        }

        if ((now - snapshot.LastUpdateUtc).TotalSeconds < 60)
        {
            return;
        }

        snapshot.ZoneName = zoneName;
        snapshot.ObservationCount += 1;
        snapshot.TotalLiveFatesObserved += allFates.Count;
        snapshot.BonusObservations += allFates.Count(fate => fate.HasBonus);
        snapshot.BossObservations += allFates.Count(fate => fate.IsLikelyBoss);
        snapshot.FarmPriorityObservations += allFates.Count(fate => fate.IsFarmPriority);
        snapshot.HighUrgencyObservations += allFates.Count(fate => fate.UrgencyLabel is "Hot" or "Last call");
        snapshot.LastUpdateUtc = now;

        this.configuration.ZoneSnapshots = this.configuration.ZoneSnapshots
            .OrderByDescending(entry => entry.LastUpdateUtc)
            .Take(20)
            .ToList();

        if ((now - this.lastHistoryPersistUtc).TotalSeconds >= 15)
        {
            this.configuration.Save();
            this.lastHistoryPersistUtc = now;
        }
    }
    private FateProgressState EnsureProgressState(FateZoneContentEntry entry)
    {
        var state = this.configuration.FateProgress.FirstOrDefault(progress => progress.ProgressKey == entry.ProgressKey);
        if (state is not null)
        {
            if (state.Target != entry.TargetCount || state.CampaignKey != entry.CampaignKey || state.Label != entry.Title)
            {
                state.Target = entry.TargetCount;
                state.CampaignKey = entry.CampaignKey;
                state.Label = entry.Title;
            }

            // Keep progress in sync with player's inventory when a mapping exists.
            try
            {
                this.SyncProgressFromInventory(entry, state);
            }
            catch (Exception ex)
            {
                this.pluginLog?.Warning(ex, "SyncProgressFromInventory threw for {ProgressKey}", entry.ProgressKey);
            }

            return state;
        }

        state = new FateProgressState
        {
            ProgressKey = entry.ProgressKey,
            CampaignKey = entry.CampaignKey,
            Label = entry.Title,
            Current = 0,
            Target = entry.TargetCount,
            UpdatedUtc = DateTime.UtcNow,
        };
        this.configuration.FateProgress.Add(state);
        try
        {
            this.SyncProgressFromInventory(entry, state);
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "SyncProgressFromInventory threw for new {ProgressKey}", entry.ProgressKey);
        }

        this.configuration.Save();
        return state;
    }

    private void SyncProgressFromInventory(FateZoneContentEntry entry, FateProgressState state)
    {
        if (entry is null || state is null) return;

        try
        {
            var configuration = this.configuration;
            if (configuration is null)
            {
                return;
            }

            uint itemId = 0u;
            var hasConfiguredItemId = configuration.ProgressKeyToItemId is not null
                && configuration.ProgressKeyToItemId.TryGetValue(entry.ProgressKey ?? string.Empty, out itemId)
                && itemId != 0u;
            if (!hasConfiguredItemId && !FateContentCatalog.TryGetInventoryItemId(entry.ProgressKey, out itemId))
            {
                return;
            }

            var count = ClientInterop.GetInventoryItemCount(itemId);
            var newCurrent = Math.Clamp((int)count, 0, entry.TargetCount);
            if (newCurrent != state.Current)
            {
                var previous = state.Current;
                state.Current = newCurrent;
                state.UpdatedUtc = DateTime.UtcNow;
                configuration.Save();
                this.RecordActivity(
                    ActivityJournalOrigin.Manual,
                    "Progress",
                    "Synced progress from inventory",
                    $"{entry.ProgressKey}: {previous} -> {newCurrent} (via item {itemId})",
                    fateName: entry.Title);
                if (this.pluginLog is not null)
                {
                    this.pluginLog.Information(
                        "Synced progress for {ProgressKey} from inventory: {Prev} -> {New} (item {ItemId})",
                        [entry.ProgressKey ?? string.Empty, previous, newCurrent, itemId]);
                }
            }
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "Failed inventory sync for {ProgressKey}", entry.ProgressKey);
        }
    }

    private CampaignProgress GetCampaignProgress(FateCampaignSummary campaign)
    {
        var entries = FateContentCatalog.ForCampaign(campaign.CampaignKey)
            .GroupBy(entry => entry.ProgressKey)
            .Select(group => group.First())
            .ToList();

        var target = entries.Sum(entry => entry.TargetCount);
        if (target <= 0)
        {
            target = campaign.TargetCount;
        }

        var current = 0;
        foreach (var entry in entries)
        {
            var state = this.EnsureProgressState(entry);
            current += Math.Clamp(state.Current, 0, state.Target);
        }

        current = Math.Clamp(current, 0, target);
        var label = target > 0
            ? $"{current}/{target} complete across {entries.Count} tracked objective(s)."
            : "No tracked objectives yet.";

        return new CampaignProgress(current, target, label);
    }

    private void AdjustProgress(FateZoneContentEntry entry, int delta)
    {
        var state = this.EnsureProgressState(entry);
        this.SetProgress(entry, state.Current + delta);
    }

    private void SetProgress(FateZoneContentEntry entry, int value)
    {
        var state = this.EnsureProgressState(entry);
        var previous = state.Current;
        var clamped = Math.Clamp(value, 0, state.Target);
        if (clamped == previous)
        {
            return;
        }

        state.Current = clamped;
        state.Target = entry.TargetCount;
        state.CampaignKey = entry.CampaignKey;
        state.Label = entry.Title;
        state.UpdatedUtc = DateTime.UtcNow;
        this.configuration.Save();
        this.RecordActivity(
            this.currentActivityContext?.Origin ?? ActivityJournalOrigin.Manual,
            this.currentActivityContext?.Area ?? "Progress",
            "Updated tracked progress",
            $"{entry.ProgressKey}: {previous} -> {clamped} of {state.Target}.",
            fateName: entry.Title);
    }

    private void ResetCampaignProgress(string campaignKey)
    {
        var changed = false;
        foreach (var state in this.configuration.FateProgress.Where(progress => progress.CampaignKey == campaignKey))
        {
            if (state.Current == 0)
            {
                continue;
            }

            state.Current = 0;
            state.UpdatedUtc = DateTime.UtcNow;
            changed = true;
        }

        if (changed)
        {
            this.configuration.Save();
        }
    }

    private float GetProgressRatio(int current, int target)
    {
        if (target <= 0)
        {
            return 0f;
        }

        return Math.Clamp((float)current / target, 0f, 1f);
    }
}
