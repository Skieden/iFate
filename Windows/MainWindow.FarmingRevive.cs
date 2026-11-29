using Dalamud.Game.ClientState.Conditions;
using iFate.Services;
namespace iFate.Windows;
public sealed partial class MainWindow
{
    private DateTime? farmingKoSince;
    private DateTime farmingReviveCommandAt;
    private DateTime? farmingRevivedAt;
    private uint farmingReviveZone;
    private string? farmingReviveFate;
    private ulong farmingReviveCharacter;

    private bool TickFarmingRevive()
    {
        var player = this.objectTable.LocalPlayer;
        if (player is null) return false;
        var enabled = this.configuration.FarmingRun.ReviveAndReturn
            && this.configuration.EnableContinuousFateAutomation
            && this.farmingRun is not { IsPaused: true }
            && !this.condition[ConditionFlag.BoundByDuty]
            && !this.IsAutomationSafetyLockoutActive()
            && this.GetExternalFarmingOwner().Length == 0;
        if (!enabled || (this.farmingKoSince is not null && this.farmingReviveCharacter != this.playerState.ContentId))
        { this.ClearFarmingRevive(); return false; }
        var now = DateTime.UtcNow;
        var dead = player.IsDead || this.condition[ConditionFlag.Unconscious];
        if (dead)
        {
            if (this.farmingKoSince is null)
            {
                this.farmingKoSince = now; this.farmingReviveCharacter = this.playerState.ContentId;
                this.farmingReviveZone = this.clientState.TerritoryType;
                this.farmingReviveFate = this.activeFateInteraction?.FateKey ?? this.MovementAutomation.activeRoute?.FateKey;
                this.farmingReviveCommandAt = DateTime.MinValue;
                this.MovementAutomation.ForceStopAllCombatEngines();
                this.StopMovementInternal(clearRoute: true);
                this.pendingFateChainContinuation = null;
                this.pluginLog?.Information("Death recovery started: zone={Zone}, party={Party}", this.farmingReviveZone, this.partyList.Length > 0);
            }
            this.farmingRevivedAt = null;
            var action = FarmingRevivePolicy.Decide(this.partyList.Length > 0,
                (now - this.farmingKoSince.Value).TotalSeconds, (now - this.farmingReviveCommandAt).TotalSeconds);
            this.farmingRunStatus = this.partyList.Length > 0 && now - this.farmingKoSince < TimeSpan.FromSeconds(30)
                ? "KO: waiting for raise (up to 30 seconds)." : "KO: returning to home point.";
            if (action == FarmingReviveAction.Timeout)
            { this.StopFailedFarmingRevive("Revive timed out; automation paused."); return true; }
            if (action is FarmingReviveAction.AcceptRaise or FarmingReviveAction.ReturnHome)
            {
                this.farmingReviveCommandAt = now;
                if (!ClientInterop.TryRevive(action == FarmingReviveAction.AcceptRaise))
                    this.pluginLog?.Warning("Death recovery command could not be dispatched: {Action}", action);
            }
            return true;
        }
        if (this.farmingKoSince is null) return false;
        this.farmingRevivedAt ??= now;
        if (now - this.farmingRevivedAt < TimeSpan.FromSeconds(1)) return true;
        if (now - this.farmingRevivedAt > TimeSpan.FromMinutes(3))
        { this.StopFailedFarmingRevive("Could not return to farming zone; automation paused."); return true; }
        if (this.clientState.TerritoryType != this.farmingReviveZone)
        {
            this.farmingRunStatus = "Revived: returning to farming zone.";
            if (this.condition[ConditionFlag.Casting] || now - this.farmingReviveCommandAt < TimeSpan.FromSeconds(20)) return true;
            var hint = this.EnumerateAetheryteHints(this.farmingReviveZone).OrderBy(h => h.GilCost).FirstOrDefault();
            this.farmingReviveCommandAt = now;
            if (hint is null) { this.StopFailedFarmingRevive("No unlocked aetheryte for recovery zone; automation paused."); return true; }
            _ = this.TryTeleportToAetheryte(hint);
            return true;
        }
        this.RefreshFates();
        var fate = this.cachedAllFates.FirstOrDefault(f => f.Key == this.farmingReviveFate && f.TerritoryTypeRowId == this.farmingReviveZone);
        var live = fate is null ? null : this.GetLiveFateByKey(fate.Key);
        this.ClearFarmingRevive();
        this.farmingLastProgressUtc = now;
        this.farmingActionAfter = now;
        if (fate is not null && live is not null && live.Progress < 100
            && !this.configuration.FarmingRun.BlacklistedFates.Contains(live.FateId)
            && this.ManagedRunAllowsNewFate())
        { this.StartRouteToFate(fate); this.farmingRunStatus = "Revived: returning to FATE."; }
        else this.farmingRunStatus = "Revived: resuming FATE selection.";
        return true;
    }

    private void ClearFarmingRevive()
    { this.farmingKoSince = null; this.farmingRevivedAt = null; this.farmingReviveFate = null; }

    private void StopFailedFarmingRevive(string reason)
    {
        this.PauseFarmingRun();
        this.SetContinuousFateAutomationEnabled(false, "Death recovery");
        this.ClearFarmingRevive(); this.farmingRunStatus = reason;
        this.pluginLog?.Warning("{Reason}", reason);
    }
}
