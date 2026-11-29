using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly ForwardProgressWatchdog progressWatchdog = new(TimeSpan.FromMinutes(5), 3, TimeSpan.FromMinutes(30));
    private DateTime lastProgressWatchdogUtc;

    private void TickProgressWatchdog()
    {
        var now = DateTime.UtcNow;
        if (now - this.lastProgressWatchdogUtc < TimeSpan.FromSeconds(1)) return;
        this.lastProgressWatchdogUtc = now;
        var player = this.objectTable.LocalPlayer;
        if (player is null) return;

        var armed = this.farmingRun is { IsPaused: false } || this.configuration.EnableContinuousFateAutomation;
        var interaction = this.activeFateInteraction;
        // Legitimate waits: nothing to do in the zone, a scheduled break, or an owned NPC conversation.
        var idleWaiting = !this.HasAnyActiveAutomationSession() && !this.condition[ConditionFlag.InCombat]
            && this.FindNextContinuousFateCandidate(now) is null;
        var exempt = !armed || idleWaiting || this.farmingBreak.Active || this.IsAnyFateDialogOpen()
            || this.teleportHandoff.IsPending || this.condition[ConditionFlag.Casting];
        var progress = interaction is null ? -1 : this.GetLiveFateByKey(interaction.FateKey)?.Progress ?? -1;
        var hp = this.targetManager.Target is IBattleChara target ? target.CurrentHp : 0u;
        var completed = this.farmingRun?.CompletedFates ?? 0;
        if (!this.progressWatchdog.Observe(now, exempt, this.clientState.TerritoryType, player.Position,
            completed, interaction?.FateKey ?? "", progress, hp)) return;

        var minutes = this.progressWatchdog.Limit.TotalMinutes;
        if (!this.progressWatchdog.TryRecover(now))
        {
            if (this.farmingRun is not null) this.PauseFarmingRun(); else this.StopEverythingFromUi("No forward progress after repeated recoveries");
            this.farmingRunStatus = $"No forward progress for {minutes:0} minutes after 3 recoveries in 30 minutes; paused for review.";
            this.pluginLog.Warning(this.farmingRunStatus);
            this.ShowToast(this.farmingRunStatus, 8000);
            return;
        }

        var stuckKey = interaction?.FateKey ?? this.MovementAutomation.activeRoute?.FateKey ?? this.MovementAutomation.activeArrival?.FateKey;
        var stuckName = interaction?.FateName ?? this.MovementAutomation.activeRoute?.FateName ?? "current target";
        this.MovementAutomation.ForceStopAllCombatEngines();
        this.StopMovementInternal(clearRoute: true);
        this.pendingFateChainContinuation = null;
        this.pendingPostFateMount = null;
        this.DeferContinuousFateAutomation(stuckKey, stuckName, TimeSpan.FromMinutes(5), "no forward progress");
        this.farmingRunStatus = $"No forward progress for {minutes:0} minutes at {stuckName}; recovered and moving on.";
        this.SetRouteActionStatus(this.farmingRunStatus, new System.Numerics.Vector4(.95f, .78f, .34f, 1));
        this.pluginLog.Warning("Forward-progress watchdog recovered a stalled run at {Fate}.", stuckName);
    }
}
