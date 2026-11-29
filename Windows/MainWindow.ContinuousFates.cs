using System.Numerics;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const uint BicolorGemstoneFarmingCap = 1500;
    private static readonly TimeSpan ContinuousFateAttemptCooldown = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan ContinuousFateCompletionCooldown = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan ContinuousFateChainGrace = TimeSpan.FromSeconds(2);
    // Chained FATEs can take several seconds to appear; the game data says which FATEs have one.
    private static readonly TimeSpan ContinuousFateFollowUpGrace = TimeSpan.FromSeconds(15);
    private HashSet<uint>? fatesWithFollowUp;
    private Dictionary<uint, uint>? fateLocations;
    private static readonly Vector4 ContinuousFateArmedColor = new(0.68f, 0.80f, 0.95f, 1f);

    private readonly Dictionary<string, DateTime> continuousFateSkipUntilUtc = new(StringComparer.Ordinal);
    private bool continuousFateSessionArmed;
    private void TryHandleGemstoneCap()
    {
        if (this.YieldFarmingToExternalController() || !this.clientState.IsLoggedIn || this.objectTable.LocalPlayer is null) return;
        if (this.GetBicolorGemstoneCount() < BicolorGemstoneFarmingCap) return;
        if (this.farmingRun is null && this.configuration.EnableContinuousFateAutomation) this.StartFarmingRun();
    }

    private bool TickGemstoneCapTrade()
    {
        var busy = this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat]
            || this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Casting];
        var wallet = this.GetBicolorGemstoneCount();
        if (wallet < BicolorGemstoneFarmingCap && !this.farmingTripAtGemstoneCap) return false;
        var action = GemstoneCapTradePolicy.Decide(wallet,
            this.farmingTripAtGemstoneCap && this.farmingTripNpc is not null, busy, this.HasPendingFarmingTrade());
        if (action == GemstoneCapAction.ContinueFates || this.farmingTripNpc is not null && !this.farmingTripAtGemstoneCap) return false;
        if (action == GemstoneCapAction.ContinueTrip)
        {
            if (!busy) this.TickFarmingTrip();
            return true;
        }
        if (action == GemstoneCapAction.WaitForCombat)
        { this.farmingRunStatus = "1,500 gemstones: no new FATEs; waiting to leave combat before shopping."; return true; }
        if (action == GemstoneCapAction.BlockForSelection)
        {
            this.PauseFarmingRun();
            this.farmingRunStatus = "1,500 gemstones: choose a needed item in the shopping list and enable automatic vendors or save a vendor, then resume.";
            return true;
        }
        var settings = this.configuration.FarmingRun;
        this.farmingTradeSpent = 0; this.farmingTradePurchased = 0; this.farmingVisitedTradeVendors.Clear();
        var vendor = settings.AutomaticVendor ? this.FindAutomaticFarmingVendor() : settings.GemstoneVendor;
        if (vendor is null)
        {
            this.PauseFarmingRun();
            this.farmingRunStatus = "1,500 gemstones: no reachable vendor can fulfil the selected shopping list within its budget/reserve settings.";
            return true;
        }
        this.CancelFarmingTravel(); this.CancelFarmingBreak();
        if (this.activeFateInteraction is { } interaction) this.StopAnyCombatSession(interaction, null, clearInteraction: true);
        _ = this.rotationSolverIpc.TrySetOffMode();
        _ = this.bossModIpc.TryClearActivePreset();
        this.StopMovementInternal(clearRoute: true);
        this.pendingFateChainContinuation = null; this.pendingPostFateMount = null;
        this.BeginFarmingTrip(vendor, false);
        this.farmingTripAtGemstoneCap = true;
        this.farmingRunStatus = $"1,500 gemstones: shopping at {vendor.Name}, then returning to {this.GetZoneName(this.farmingTripReturnZone)} and resuming FATEs.";
        return true;
    }
    private void TryMaintainContinuousFateAutomation()
    {
        if (this.YieldFarmingToExternalController()) return;
        if (!this.ManagedRunAllowsNewFate()) return;
        if ((!this.configuration.EnableContinuousFateAutomation
                && !this.continuousFateSessionArmed)
            || !this.clientState.IsLoggedIn
            || !this.configuration.UseNavigation
            || this.IsAutomationSafetyLockoutActive())
        {
            return;
        }

        if (this.pendingPostFateMount is not null)
        {
            return;
        }

        if (this.MovementAutomation.activeRoute is not null
            || this.MovementAutomation.activeRouteTeleport is not null
            || this.MovementAutomation.activeArrival is not null
            || this.activeFateInteraction is not null)
        {
            return;
        }

        if (this.objectTable.LocalPlayer is null || !this.MovementAutomation.movementIpc.IsVnavmeshReady())
        {
            return;
        }

        var now = DateTime.UtcNow;
        this.PruneContinuousFateCooldowns(now);

        FateViewModel? candidate;
        if (this.pendingFateChainContinuation is { } pending)
        {
            var followUp = this.FindSpawnedFollowUp(pending.FateKey);
            if (followUp is null && (now - pending.CompletedUtc) <= this.ChainGraceFor(pending.FateKey))
            {
                return;
            }

            candidate = followUp is not null && this.EnumerateManagedFarmingCandidates().Any(f => f.Key == followUp.Key)
                ? followUp
                : this.FindNextContinuousFateCandidate(now, pending.FateKey);
            if (candidate is null)
            {
                return;
            }

            this.pendingFateChainContinuation = null;
            this.pluginLog?.Information(
                "Continuous FATE automation moved on from {FateName} after the chained follow-up grace window and selected {NextFate}.",
                pending.FateName,
                candidate.Name);
        }
        else
        {
            candidate = this.FindNextContinuousFateCandidate(now);
            if (candidate is null)
            {
                if (this.farmingRun is not null && this.configuration.FarmingRun.MountWhileWaiting && !this.IsMountedOrMounting() && this.CanMount()) this.TryMountUp();
                const string idleMessage = "Continuous FATE automation is armed; waiting for a detected live FATE that matches the current filters.";
                if (!string.Equals(this.routeActionStatus, idleMessage, StringComparison.Ordinal))
                {
                    this.SetRouteActionStatus(idleMessage, ContinuousFateArmedColor);
                }

                return;
            }
        }

        if (!this.FarmingReactionReady(candidate.Key)) return;
        this.continuousFateSkipUntilUtc[candidate.Key] = now.Add(ContinuousFateAttemptCooldown);
        this.SelectTrackedFate(candidate, ActivityJournalOrigin.Automated, "Continuous farming", "Continuous farming selected a live FATE", copyPin: false);
        this.pluginLog?.Information(
            "Continuous FATE automation selected {FateName}; priority={PriorityScore}, distance={Distance:0.0}, remaining={RemainingSeconds}s, type={FateType}.",
            candidate.Name,
            candidate.PriorityScore,
            candidate.Distance,
            candidate.TimeRemainingSeconds,
            candidate.FateTypeLabel);
        this.StartRouteToFate(candidate, ActivityJournalOrigin.Automated, "Continuous farming armed a route");
        if (!this.IsAutomationTargetArmed(candidate.Key))
        {
            this.pluginLog?.Warning(
                "Continuous FATE automation could not arm {FateName}; it will be retried after a short cooldown.",
                candidate.Name);
        }
    }

    private static uint FateIdFromKey(string key)
    {
        var marker = key.IndexOf(":fate:", StringComparison.Ordinal);
        return marker >= 0 && uint.TryParse(key.AsSpan(marker + 6), out var id) ? id : 0;
    }

    private void EnsureFollowUpIndex()
    {
        if (this.fatesWithFollowUp is not null) return;
        var parents = new HashSet<uint>();
        var locations = new Dictionary<uint, uint>();
        var sheet = this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.Fate>();
        if (sheet is not null)
        {
            foreach (var group in sheet.Where(row => row.Location != 0).GroupBy(row => row.Location))
            {
                var ids = group.Select(row => row.RowId).OrderBy(id => id).ToArray();
                foreach (var id in ids) locations[id] = group.Key;
                for (var i = 0; i < ids.Length - 1; i++) parents.Add(ids[i]);
            }
        }
        this.fateLocations = locations;
        this.fatesWithFollowUp = parents;
    }

    private TimeSpan ChainGraceFor(string parentKey)
    {
        this.EnsureFollowUpIndex();
        return this.fatesWithFollowUp!.Contains(FateIdFromKey(parentKey)) ? ContinuousFateFollowUpGrace : ContinuousFateChainGrace;
    }

    private FateViewModel? FindSpawnedFollowUp(string parentKey)
    {
        this.EnsureFollowUpIndex();
        var parent = FateIdFromKey(parentKey);
        if (parent == 0 || !this.fatesWithFollowUp!.Contains(parent) || !this.fateLocations!.TryGetValue(parent, out var location)) return null;
        return this.automationFates.FirstOrDefault(f => FateIdFromKey(f.Key) is var id && id > parent
            && this.fateLocations.TryGetValue(id, out var other) && other == location);
    }

    private FateViewModel? FindNextContinuousFateCandidate(DateTime now, string? excludedFateKey = null)
    {
        foreach (var fate in this.EnumerateManagedFarmingCandidates())
        {
            if (this.configuration.EnforcePlayerLevelRequirementForFates
                && !this.IsFateEligibleForPlayerLevel(fate, this.GetCurrentPlayerLevel())) continue;
            if (!this.ManagedRunAccepts(fate)) continue;
            if (!string.IsNullOrWhiteSpace(excludedFateKey)
                && string.Equals(fate.Key, excludedFateKey, StringComparison.Ordinal))
            {
                continue;
            }

            if (!FateRuntimePolicy.CanRouteToFate(fate.TimeRemainingSeconds, fate.ProgressPercent, fate.IsWaitingForStart,
                this.configuration.AutoInteractFateTargets && this.configuration.AutoAcceptFateDialogs))
            {
                continue;
            }

            if (this.continuousFateSkipUntilUtc.TryGetValue(fate.Key, out var skipUntilUtc) && now < skipUntilUtc)
            {
                continue;
            }

            return fate;
        }

        return null;
    }

    private string BuildContinuousFateAutomationDetail()
    {
        var now = DateTime.UtcNow;
        this.PruneContinuousFateCooldowns(now);

        if (this.pendingFateChainContinuation is { } pending)
        {
            if (this.FindSpawnedFollowUp(pending.FateKey) is null && (now - pending.CompletedUtc) <= this.ChainGraceFor(pending.FateKey))
            {
                return $"Continuous farming is on. Waiting a moment to see whether {pending.FateName} chains into something else.";
            }
        }

        var nextCandidate = this.FindNextContinuousFateCandidate(now, this.pendingFateChainContinuation?.FateKey);
        if (nextCandidate is not null)
        {
            return $"Continuous farming is on. {nextCandidate.Name} is next under the current filters.";
        }

        return this.automationFates.Count > 0
            ? "Continuous farming is on, but the live FATEs around you are cooling down, wrapping up, or reserved for a chain follow-up."
            : "Continuous farming is on. Waiting for a live FATE that matches the current filters.";
    }

    private void DeferContinuousFateAutomation(string? fateKey, string fateName, TimeSpan duration, string reason)
    {
        if (string.IsNullOrWhiteSpace(fateKey))
        {
            return;
        }

        var skipUntilUtc = DateTime.UtcNow.Add(duration);
        if (this.continuousFateSkipUntilUtc.TryGetValue(fateKey, out var existingSkipUntilUtc) && existingSkipUntilUtc >= skipUntilUtc)
        {
            return;
        }

        this.continuousFateSkipUntilUtc[fateKey] = skipUntilUtc;
        this.pluginLog?.Information(
            "Continuous FATE automation deferred {FateName} for {Seconds:0}s ({Reason}).",
            fateName,
            duration.TotalSeconds,
            reason);
    }

    private bool HasContinuousFateAutomationArmed()
        => this.configuration.EnableContinuousFateAutomation
            || this.pendingFateChainContinuation is not null;

    private void SetContinuousFateAutomationEnabled(bool enabled, string area = "Automation settings")
    {
        var previousValue = this.configuration.EnableContinuousFateAutomation;
        if (enabled)
        {
            if (!this.RequireTextAdvanceForAutomation()) return;
            if (this.GetExternalFarmingOwner() is { Length: > 0 } owner)
            {
                this.YieldFarmingToExternalController();
                this.farmingRunStatus = $"Stop {owner}'s farming run before starting iFate.";
                this.ShowToast(this.farmingRunStatus, 5000);
                return;
            }
            if (!this.configuration.UseNavigation)
            {
                if (this.configuration.EnableContinuousFateAutomation)
                {
                    this.configuration.EnableContinuousFateAutomation = false;
                    this.configuration.Save();
                }

                this.pendingFateChainContinuation = null;
                this.continuousFateSkipUntilUtc.Clear();
                this.RecordSettingChange("Continuous FATE automation", previousValue, false, area);
                this.SetRouteActionStatus("Continuous FATE automation needs navigation enabled first.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                this.UpdateAutomationStageSnapshot();
                return;
            }

            this.configuration.EnableContinuousFateAutomation = true;
            this.continuousFateSessionArmed = true;
            this.configuration.Save();
            this.pendingFateChainContinuation = null;
            this.continuousFateSkipUntilUtc.Clear();
            this.ClearAutomationSafetyLockout();
            this.RecordSettingChange("Continuous FATE automation", previousValue, true, area);
            this.RecordManualActivity("Continuous farming", "Armed continuous farming", this.BuildContinuousFateAutomationDetail());
            this.SetRouteActionStatus("Continuous FATE automation armed; scanning detected live FATEs that match the current filters.", ContinuousFateArmedColor);
            this.UpdateAutomationStageSnapshot();
            return;
        }

        var hadContinuousFateAutomation = this.DisableContinuousFateAutomation();
        if (previousValue != enabled)
        {
            this.RecordSettingChange("Continuous FATE automation", previousValue, false, area);
        }

        if (previousValue || hadContinuousFateAutomation)
        {
            this.RecordManualActivity("Continuous farming", "Disabled continuous farming", this.MovementAutomation.activeRoute is null && this.MovementAutomation.activeArrival is null && this.activeFateInteraction is null
                ? "Current automation chain cleared."
                : "Current route will finish, but continuous follow-up selection is disabled.");
        }

        if (this.MovementAutomation.activeRoute is null && this.MovementAutomation.activeArrival is null && this.activeFateInteraction is null && this.MovementAutomation.activeRouteTeleport is null)
        {
            this.SetRouteActionStatus("Continuous FATE automation disabled.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }

        this.UpdateAutomationStageSnapshot();
    }

    internal bool DisableContinuousFateAutomation()
    {
        var hadContinuousFateAutomation = this.HasContinuousFateAutomationArmed()
            || this.continuousFateSkipUntilUtc.Count > 0;
        this.continuousFateSessionArmed = false;
        this.pendingFateChainContinuation = null;
        this.continuousFateSkipUntilUtc.Clear();
        if (this.configuration.EnableContinuousFateAutomation)
        {
            this.configuration.EnableContinuousFateAutomation = false;
            this.configuration.Save();
        }

        this.continuousFateSessionArmed = false;

        this.pendingFateChainContinuation = null;
        this.continuousFateSkipUntilUtc.Clear();
        this.textAdvance.Release(); this.textAdvanceFateKey = "";

        // Ensure shared state is signaled
        this.UpdateAutomationStageSnapshot();
        return hadContinuousFateAutomation;
    }

    private void StopContinuousFateAutomationFromUi()
    {
        if (!this.DisableContinuousFateAutomation())
        {
            return;
        }

        this.RecordManualActivity("Continuous farming", "Turned off continuous farming (UI)");

        // Execute deep structural cleanup
        this.MovementAutomation.movementIpc.StopPath();
        this.MovementAutomation.movementIpc.CancelAllPathfinds();

        // If we are currently interacting or in combat, force stop via unified handler
        this.StopEverythingFromUi("Turned off continuous farming (UI)");
        this.UpdateAutomationStageSnapshot();
    }

    private bool IsAutomationTargetArmed(string fateKey)
        => string.Equals(this.MovementAutomation.activeRoute?.FateKey, fateKey, StringComparison.Ordinal)
            || string.Equals(this.MovementAutomation.activeArrival?.FateKey, fateKey, StringComparison.Ordinal)
            || string.Equals(this.activeFateInteraction?.FateKey, fateKey, StringComparison.Ordinal);

    private bool HasAnyActiveAutomationSession()
        => this.MovementAutomation.activeRoute is not null
            || this.MovementAutomation.activeRouteTeleport is not null
            || this.MovementAutomation.activeArrival is not null
            || this.activeFateInteraction is not null
            || this.pendingPostFateMount is not null
            || this.pendingFateChainContinuation is not null;

    private bool HasAnyAutomationSessionArmed()
        => this.HasAnyActiveAutomationSession()
            || this.configuration.EnableContinuousFateAutomation;

    private void PruneContinuousFateCooldowns(DateTime now)
    {
        List<string>? expiredKeys = null;
        foreach (var pair in this.continuousFateSkipUntilUtc)
        {
            if (pair.Value > now)
            {
                continue;
            }

            expiredKeys ??= [];
            expiredKeys.Add(pair.Key);
        }

        if (expiredKeys is null)
        {
            return;
        }

        foreach (var expiredKey in expiredKeys)
        {
            this.continuousFateSkipUntilUtc.Remove(expiredKey);
        }
    }
}
