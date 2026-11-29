using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private unsafe bool TryRecoverStalledCombat(FateInteractionState state, Dalamud.Game.ClientState.Fates.IFate? live)
    {
        var now = DateTime.UtcNow;
        if (now - state.LastCombatProgressDecisionUtc < TimeSpan.FromMilliseconds(250)) return false;
        state.LastCombatProgressDecisionUtc = now;
        var player = this.objectTable.LocalPlayer;
        var target = this.targetManager.Target as Dalamud.Game.ClientState.Objects.Types.IBattleChara;
        // Unknown/invulnerable target phases are not evidence of a broken rotation. Out-of-combat
        // engagement stalls and attackable in-combat targets are tracked separately from movement.
        var suspended = !this.configuration.FarmingRun.AutoRecoverCombat || live is null || live.Progress >= 100
            || !this.clientState.IsLoggedIn || !this.playerState.IsLoaded
            || this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas]
            || this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas51]
            || !state.BossModCombatActive && !state.RotationSolverCombatActive
            || player is null || player.IsDead || this.farmingRun is { IsPaused: true }
            || player.ClassJob.RowId == 0
            || !this.configuration.EnableContinuousFateAutomation || state.BossModCollectionFallback
            || state.Gathering.Phase == TankPullPhase.Gathering || this.collectionDialogue.Active || this.IsAnyFateDialogOpen()
            || !this.IsFateSyncConfirmed(live) || this.IsMountedOrMounting() || this.IsInFlight()
            || this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Casting]
            || state.CombatDodgeCommitted || state.SidestepBlocking
            || target is { IsTargetable: false } || target is { CurrentHp: 0 };
        if (!suspended && live is not null && player is not null)
        {
            var eligible = this.GetCombatRadarTargets(state, live, player.Position);
            if (eligible.Count == 0) suspended = true; // Awaiting a spawn is not a rotation failure.
            if (target is null || !eligible.Any(t => t.GameObjectId == target.GameObjectId)) target = eligible.FirstOrDefault();
        }
        ulong? actionSequence = null;
        if (!suspended)
        {
            var actions = FFXIVClientStructs.FFXIV.Client.Game.ActionManager.Instance();
            if (actions != null) actionSequence = actions->LastHandledActionSequence;
        }
        if (!suspended && this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat] && target is not null && player is not null)
        {
            var distance = System.Numerics.Vector3.Distance(player.Position, target.Position) - player.HitboxRadius - target.HitboxRadius;
            var inReach = distance <= (player.ClassJob.Value.Role is 3 or 4 ? 25f : 3f);
            // Do not infer rotation failure from no damage during an in-range invulnerable phase.
            // Confirmed executed-action sequence changes count as progress even during zero-damage phases.
            // If that scalar is unavailable, retain the conservative provider-specific guard.
            if (inReach && !actionSequence.HasValue) suspended = !state.RotationSolverCombatActive
                || !this.rotationSolverIpc.TryGetActionAge(out var age) || age < TimeSpan.FromSeconds(30);
        }
        var observations = target is null ? Array.Empty<(ulong, uint)>() : [(target.GameObjectId, target.CurrentHp)];
        if (!state.CombatProgress.Observe(now, live?.Progress ?? 0, observations, suspended, actionSequence)) return false;
        return this.RecoverCombatProvider(state, state.BossModCombatActive ? RecoverableCombatProvider.BossMod : RecoverableCombatProvider.RotationSolver,
            "No executed-action, target-health or FATE progress for 30 seconds while the combat handoff remained armed.");
    }
    private CombatEngineKind EffectiveCombatEngine(FateInteractionState state)
        => state.RecoveryEngineOverride ?? this.configuration.CombatEngine;

    private bool RecoverCombatProvider(FateInteractionState state, RecoverableCombatProvider provider, string reason)
    {
        if (!this.configuration.FarmingRun.AutoRecoverCombat || this.configuration.CombatEngine == CombatEngineKind.Manual
            || this.farmingRun is { IsPaused: true }) return false;
        if (!state.CombatRecovery.CanAttempt(DateTime.UtcNow)) return true;
        // Recovery only releases the current handoff. It never reloads a plugin, resumes a paused run or changes saved backend preferences.
        try { this.StopAnyCombatSession(state, null, clearInteraction: false); }
        catch (Exception ex)
        {
            this.pluginLog.Warning(ex, "Combat recovery could not release the failed handoff; pausing.");
            if (this.farmingRun is not null) this.PauseFarmingRun(); else this.StopEverythingFromUi("Combat cleanup failed");
            this.farmingRunStatus = "Combat cleanup failed; paused for review.";
            return true;
        }
        var decision = state.CombatRecovery.Fail(provider, DateTime.UtcNow, reason);
        state.CombatProgress.Reset();
        if (decision.Action == CombatRecoveryAction.SwitchProvider)
        {
            state.RecoveryEngineOverride = provider == RecoverableCombatProvider.BossMod
                ? CombatEngineKind.RotationSolverReborn : CombatEngineKind.BossModReborn;
            state.SuppressBossModForCurrentEncounter = false;
        }
        else if (decision.Action == CombatRecoveryAction.Retry)
        {
            state.RecoveryEngineOverride = provider == RecoverableCombatProvider.BossMod
                ? CombatEngineKind.BossModReborn : CombatEngineKind.RotationSolverReborn;
            if (provider == RecoverableCombatProvider.BossMod) state.SuppressBossModForCurrentEncounter = false;
        }
        if (decision.Action == CombatRecoveryAction.Pause)
        {
            if (this.farmingRun is not null) this.PauseFarmingRun(); else this.StopEverythingFromUi("Combat providers exhausted their recovery attempts");
            this.farmingRunStatus = $"Combat recovery exhausted both providers; paused. {reason}";
        }
        else this.farmingRunStatus = $"Combat recovery: {provider} failed ({decision.Failures}/3); {decision.Action}, waiting until {decision.RetryAt:HH:mm:ss} UTC. {reason}";
        this.SetRouteActionStatus(this.farmingRunStatus, new System.Numerics.Vector4(.95f, .78f, .34f, 1));
        this.pluginLog.Warning("Combat recovery {Action}: provider={Provider}, failures={Failures}, FATE={Fate}, reason={Reason}.",
            decision.Action, provider, decision.Failures, state.FateName, reason);
        return true;
    }

    private bool RecoverCombatActivation(FateInteractionState state, CombatEngineKind engine, string reason)
    {
        if (state.Behavior is not (FateBehaviorType.GenericCombat or FateBehaviorType.BossCombat or FateBehaviorType.DefenseObjective)
            && state.PriorityForlornId == 0 && !this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat]) return false;
        return this.RecoverCombatProvider(state, engine == CombatEngineKind.BossModReborn
            ? RecoverableCombatProvider.BossMod : RecoverableCombatProvider.RotationSolver, reason);
    }
}
