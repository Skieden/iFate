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
    private void TryAutoTrackVisibleFates()
    {
        using var scope = this.ProfileRuntimeFunction(6d, reportWarning: false);

        if (!this.configuration.AutoTrackFateCampaigns) return;
        if (this.visibleFates.Count == 0) return;

        var changed = false;
        foreach (var fate in this.visibleFates)
        {
            var entries = this.GetZoneContentEntries(fate);
            foreach (var entry in entries)
            {
                try
                {
                    var state = this.EnsureProgressState(entry);
                    if (!state.IsTracked && state.Current < state.Target)
                    {
                        state.IsTracked = true;
                        state.UpdatedUtc = DateTime.UtcNow;
                        changed = true;
                        this.RecordAutomatedActivity("Tracking", "Auto-tracked visible campaign progress", $"{entry.ProgressKey} in {entry.ZoneName}.");
                        this.pluginLog?.Information("Auto-tracking fate progress {ProgressKey} for zone {Zone}", entry.ProgressKey, entry.ZoneName);
                    }
                }
                catch (Exception ex)
                {
                    this.ReportRuntimeWarning("Auto-track", $"Auto-tracking failed for {entry.ProgressKey}.", ex);
                }
            }
        }

        if (changed) this.configuration.Save();
    }

    private void TryProcessPendingFateCompletions()
    {
        using var scope = this.ProfileRuntimeFunction(6d, reportWarning: false);

        if (this.configuration.DisableApplyFeature)
        {
            this.LogApplyDisabledOnce(ActivityJournalOrigin.Automated);
            return;
        }

        var pending = this.configuration.FateCompletions.Where(c => !c.Applied).ToList();
        if (pending.Count == 0) return;

        // Only auto-apply ready completions when the setting is enabled. Otherwise leave
        // them as pending so the user can map or credit them manually from the UI.
        if (this.configuration.AutoApplyMappedCompletions)
        {
            this.ApplyAllPendingCompletions(
                this.configuration.AutoTrackOnApply,
                ActivityJournalOrigin.Automated,
                allowOnlineLookup: false);
        }
    }

    private FateZoneContentEntry? MapCompletionToEntry(FateCompletionRecord rec)
    {
        // A zone can serve several relics and Shared FATE ranks. Similar names or
        // catalog ordering cannot establish which goal a completion should credit.
        return this.TryMapCompletionFromGameIdentity(rec);
    }
    private void TrackCampaignForEntry(FateZoneContentEntry entry, ActivityJournalOrigin origin = ActivityJournalOrigin.Manual)
    {
        try
        {
            var state = this.EnsureProgressState(entry);
            if (!state.IsTracked)
            {
                state.IsTracked = true;
                state.UpdatedUtc = DateTime.UtcNow;
                this.configuration.Save();
                this.RecordActivity(origin, "Tracking", "Tracked campaign progress", $"{entry.ProgressKey} in {entry.ZoneName}.");
                this.pluginLog?.Information("Tracking campaign {CampaignKey} for {ProgressKey}", entry.CampaignKey, entry.ProgressKey);
            }
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "TrackCampaignForEntry threw for {ProgressKey}", entry.ProgressKey);
        }
    }

    private void ApplyDetectedCompletionToEntry(FateCompletionRecord rec, FateZoneContentEntry entry, bool trackCampaign)
    {
        try
        {
            using var activityScope = this.PushActivityContext(ActivityJournalOrigin.Automated, "Completions", rec.Key, rec.Name);
            var state = this.EnsureProgressState(entry);
            var inventoryBacked = FateContentCatalog.TryGetInventoryItemId(entry.ProgressKey, out _)
                || this.configuration.ProgressKeyToItemId.TryGetValue(entry.ProgressKey, out var itemId) && itemId != 0;
            CompletionCreditBatch.Commit([(state, 1, inventoryBacked)], [rec], trackCampaign, DateTime.UtcNow, this.configuration.Save);
            this.RecordAutomatedActivity(
                "Completions",
                "Applied detected completion",
                $"Mapped {rec.Key} to {entry.ProgressKey} (track={trackCampaign}).",
                rec.Key,
                rec.Name);
            this.pluginLog?.Information(
                "Applied detected completion {Key} to {ProgressKey} (track={Track})",
                rec.Key,
                entry.ProgressKey,
                trackCampaign);
            this.ShowToast(
                $"Applied completion to {entry.Title}",
                2200);
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "ApplyDetectedCompletionToEntry threw for {Key}", rec.Key);
        }
    }

    private void HandleDetectedFateCompletion(FateCompletionRecord rec)
    {
        this.maintenanceDue = true;
        this.farmingRanks?.Invalidate(rec.TerritoryTypeRowId);
        this.farmingReactionKey = "";
        if (this.farmingRun is null) this.displayLegacySession?.RecordCompletion(rec.Key, rec.CompletedUtc, rec.TerritoryTypeRowId);
        if (!this.DeferFarmingCollectionCredit(rec)) this.farmingRun?.RecordCompletion(rec.Key, rec.CompletedUtc, rec.TerritoryTypeRowId);
        if (this.farmingRun is { } run && this.configuration.FarmingRun.FateLimit > 0
            && run.CompletedFates >= this.configuration.FarmingRun.FateLimit) run.StopAfterCurrent = true;
        if (this.configuration.EnableContinuousFateAutomation)
        {
            this.continuousFateSessionArmed = true;
        }

        if (this.activeFateInteraction is { } interaction && string.Equals(interaction.FateKey, rec.Key, StringComparison.Ordinal))
        {
            var duration = (rec.CompletedUtc - interaction.ArmedUtc).TotalSeconds;
            this.RecordSuccessfulCombatLearning(interaction, rec, duration);
        }

        var affectsActiveAutomation = string.Equals(this.MovementAutomation.activeRoute?.FateKey, rec.Key, StringComparison.Ordinal)
            || string.Equals(this.MovementAutomation.activeArrival?.FateKey, rec.Key, StringComparison.Ordinal)
            || string.Equals(this.activeFateInteraction?.FateKey, rec.Key, StringComparison.Ordinal);
        if (!affectsActiveAutomation)
        {
            return;
        }

        this.pendingFateChainContinuation = this.TryCreatePendingFateChainState(rec, out var pendingChain)
            ? pendingChain
            : null;
        this.DeferContinuousFateAutomation(rec.Key, rec.Name, ContinuousFateCompletionCooldown, "recent completion");
        this.StopMovementInternal(clearRoute: true);
        var armedPostFateMount = this.ArmPostFateMount(rec);
        if (armedPostFateMount)
        {
            this.TryProcessPostFateMount();
        }
        else if (this.pendingFateChainContinuation is not null)
        {
            this.SetRouteActionStatus($"{rec.Name} just finished, so I'm staying on foot while I watch for a chain follow-up.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }
        else if (this.configuration.EnableContinuousFateAutomation)
        {
            this.SetRouteActionStatus($"{rec.Name} just finished, so I'll pick the next FATE on foot.", ContinuousFateArmedColor);
        }
        else
        {
            this.SetRouteActionStatus($"{rec.Name} just finished, and I'm staying on foot for the next move.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }

        if (this.pendingFateChainContinuation is not null)
        {
            this.pluginLog?.Information(
                armedPostFateMount
                    ? "Stopped active automation because {FateName} completed; mounting before any follow-up action and watching up to {WindowSeconds:0}s for a chained follow-up near {Position}."
                    : "Stopped active automation because {FateName} completed; force walking is enabled, so follow-up automation will stay on foot while watching up to {WindowSeconds:0}s for a chained follow-up near {Position}.",
                rec.Name,
                FateChainContinuationWindowSeconds,
                this.pendingFateChainContinuation.Position);
            return;
        }

        this.pluginLog?.Information(
            armedPostFateMount
                ? "Stopped active automation because {FateName} completed; mounting before any follow-up action."
                : "Stopped active automation because {FateName} completed; force walking is enabled, so follow-up automation will continue on foot.",
            rec.Name);
    }

    private bool ArmPostFateMount(FateCompletionRecord rec)
    {
        if (this.configuration.ForceWalking || this.MovementAutomation.suppressAutoMountForCurrentRoute) return false;
        this.pendingPostFateMount = new PostFateMountState(rec.Key, rec.Name, DateTime.UtcNow, DateTime.MinValue);
        this.RecordAutomatedActivity("Routing", "Post-fate mount armed", $"Mounting up after {rec.Name} before deciding what comes next.", rec.Key, rec.Name);
        this.SetRouteActionStatus($"{rec.Name} just finished, so I'm mounting up before the next move.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true;
    }

    private void TryProcessPostFateMount()
    {
        var pending = this.pendingPostFateMount;
        if (pending is null || !this.clientState.IsLoggedIn || this.objectTable.LocalPlayer is null)
        {
            return;
        }

        if (this.IsMounted())
        {
            this.pendingPostFateMount = null;
            this.RecordAutomatedActivity("Routing", "Completed post-fate mount", $"Mounted after {pending.FateName} and ready for the next step.", pending.FateKey, pending.FateName);
            if (this.MovementAutomation.activeRoute is not null)
            {
                this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm back on the way to {this.MovementAutomation.activeRoute.FateName}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            }
            else if (this.pendingFateChainContinuation is not null)
            {
                this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm mounted while I watch for a chain follow-up.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            }
            else if (this.configuration.EnableContinuousFateAutomation)
            {
                this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm mounted for the next FATE that shows up.", ContinuousFateArmedColor);
            }
            else
            {
                this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm mounted while I wait for the next call.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            }

            return;
        }

        if (this.IsMountedOrMounting())
        {
            this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm finishing the post-fate mount.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - pending.ArmedUtc) >= PostFateMountTimeout)
        {
            this.pendingPostFateMount = null;
            this.RecordAutomatedActivity("Routing", "Post-fate mount skipped", $"Mount stayed unavailable for {PostFateMountTimeout.TotalSeconds:0}s after {pending.FateName}; releasing the next action gate.", pending.FateKey, pending.FateName);
            this.pluginLog?.Information(
                "Post-fate mount timed out for {FateName} after {TimeoutSeconds:0}s; releasing next action gate.",
                pending.FateName,
                PostFateMountTimeout.TotalSeconds);
            this.SetRouteActionStatus($"{pending.FateName} just finished, but mount is still unavailable; moving on without the post-fate mount.", new Vector4(0.84f, 0.76f, 0.50f, 1f));

            return;
        }

        if (!this.CanMount())
        {
            this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm waiting for the mount to become available.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        if ((now - pending.LastAttemptUtc) < PostFateMountRetryInterval)
        {
            return;
        }

        this.pendingPostFateMount = pending with { LastAttemptUtc = now };
        if (!this.TryMountUp())
        {
            this.SetRouteActionStatus($"{pending.FateName} just finished, and I'm trying the mount again.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        this.SetRouteActionStatus($"{pending.FateName} just finished, so I'm mounting up before the next move.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    internal void ClearPendingPostFateMount()
    {
        this.pendingPostFateMount = null;
    }

    private void TryContinuePendingFateChain()
    {
        if (!this.ManagedRunAllowsNewFate()) { this.pendingFateChainContinuation = null; return; }
        if (this.pendingPostFateMount is not null)
        {
            return;
        }

        var pending = this.pendingFateChainContinuation;
        if (pending is null)
        {
            return;
        }

        if (this.MovementAutomation.activeRoute is not null || this.MovementAutomation.activeRouteTeleport is not null || this.MovementAutomation.activeArrival is not null || this.activeFateInteraction is not null)
        {
            this.pendingFateChainContinuation = null;
            return;
        }

        var elapsedSeconds = (DateTime.UtcNow - pending.CompletedUtc).TotalSeconds;
        if (elapsedSeconds > FateChainContinuationWindowSeconds)
        {
            this.pendingFateChainContinuation = null;
            this.pluginLog?.Information(
                "Chain watch expired for {FateName}; no fresh follow-up appeared within {WindowSeconds:0}s.",
                pending.FateName,
                FateChainContinuationWindowSeconds);
            return;
        }

        var successor = this.FindPendingChainSuccessor(pending);
        if (successor is null)
        {
            return;
        }

        this.pendingFateChainContinuation = null;
        this.ResumeAutomationForChainedFate(pending, successor);
    }

    private FateViewModel? FindPendingChainSuccessor(PendingFateChainState pending)
    {
        var freshSpawnThreshold = pending.CompletedUtc.AddMilliseconds(-250);
        return this.cachedAllFates
            .Where(fate => fate.TerritoryTypeRowId == pending.TerritoryTypeRowId
                && !string.Equals(fate.Key, pending.FateKey, StringComparison.Ordinal))
            .Select(fate => new
            {
                Fate = fate,
                Distance = Vector2.Distance(fate.Position.ToVector2(), pending.Position.ToVector2()),
                FirstSeenUtc = this.liveFateFirstSeenUtc.TryGetValue(fate.Key, out var firstSeenUtc)
                    ? firstSeenUtc
                    : DateTime.MinValue,
            })
            .Where(entry => entry.Distance <= FateChainContinuationRadius && entry.FirstSeenUtc >= freshSpawnThreshold)
            .OrderBy(entry => entry.Distance)
            .ThenByDescending(entry => entry.Fate.PriorityScore)
            .Select(entry => entry.Fate)
            .FirstOrDefault();
    }

    private void ResumeAutomationForChainedFate(PendingFateChainState pending, FateViewModel successor)
    {
        this.SelectTrackedFate(successor, ActivityJournalOrigin.Automated, "Chain follow-up", "Selected chained follow-up FATE", copyPin: false);

        var localPlayer = this.objectTable.LocalPlayer;
        var liveSuccessorFate = this.GetLiveFateByKey(successor.Key);
        var successorDestination = liveSuccessorFate is not null
            ? this.ResolveLiveFateRouteDestination(liveSuccessorFate)
            : successor.Position;
        var arrivalThreshold = this.ResolveFateArrivalThreshold(liveSuccessorFate);
        var immediateResume = localPlayer is not null
            && this.clientState.TerritoryType == successor.TerritoryTypeRowId
            && Vector2.Distance(localPlayer.Position.ToVector2(), successorDestination.ToVector2()) <= arrivalThreshold
            && Math.Abs(localPlayer.Position.Y - successorDestination.Y) <= 30f;
        var chainDistance = Vector2.Distance(successor.Position.ToVector2(), pending.Position.ToVector2());

        this.pluginLog?.Information(
            "Detected chained FATE continuation {PreviousFate} -> {NextFate}; distance={Distance:0.0}, immediateResume={ImmediateResume}, type={FateType}",
            pending.FateName,
            successor.Name,
            chainDistance,
            immediateResume,
            successor.FateTypeLabel);

        if (immediateResume)
        {
            this.ClearAutomationSafetyLockout();
            this.MovementAutomation.activeArrival = new MovementAutomationService.ActiveArrivalState(successor.Key, successor.Name, successor.TerritoryTypeRowId, successorDestination, DateTime.UtcNow);
            this.ProcessArrivalFinalization();
            return;
        }

        this.StartRouteToFate(successor, ActivityJournalOrigin.Automated, "Chained follow-up armed a route");
    }

    private bool TryCreatePendingFateChainState(FateCompletionRecord rec, out PendingFateChainState pendingState)
    {
        if (!this.TryGetTrackedFatePosition(rec.Key, out var territoryTypeRowId, out var position))
        {
            pendingState = null!;
            return false;
        }

        pendingState = new PendingFateChainState(
            rec.Key,
            rec.Name,
            territoryTypeRowId,
            position,
            rec.CompletedUtc);
        return true;
    }

    private bool TryGetTrackedFatePosition(string fateKey, out uint territoryTypeRowId, out Vector3 position)
    {
        if (this.lastSeenFates.TryGetValue(fateKey, out var lastSeen))
        {
            territoryTypeRowId = lastSeen.TerritoryTypeRowId;
            position = lastSeen.Position;
            return true;
        }

        if (this.activeFateInteraction is { } interaction && string.Equals(interaction.FateKey, fateKey, StringComparison.Ordinal))
        {
            territoryTypeRowId = interaction.TerritoryTypeRowId;
            position = interaction.Destination;
            return true;
        }

        if (this.MovementAutomation.activeArrival is { } arrival && string.Equals(arrival.FateKey, fateKey, StringComparison.Ordinal))
        {
            territoryTypeRowId = arrival.TerritoryTypeRowId;
            position = arrival.Destination;
            return true;
        }

        if (this.MovementAutomation.activeRoute is { } route && string.Equals(route.FateKey, fateKey, StringComparison.Ordinal))
        {
            territoryTypeRowId = route.TerritoryTypeRowId;
            position = route.Destination;
            return true;
        }

        territoryTypeRowId = 0;
        position = Vector3.Zero;
        return false;
    }
}
