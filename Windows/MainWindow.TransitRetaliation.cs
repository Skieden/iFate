using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private FateInteractionState? transitRetaliation;
    private DateTime nextTransitRetaliationDecision;

    internal void StopTransitRetaliation()
    {
        if (this.transitRetaliation is not { } state) return;
        this.transitRetaliation = null;
        var usedRotationSolver = state.RotationSolverCombatActive;
        this.StopAnyCombatSession(state, null, clearInteraction: false);
        if (usedRotationSolver) _ = this.rotationSolverIpc.TrySetOffMode();
        this.ResetSharedCombatMobility(state, stopMovement: true);
        this.pluginLog.Information("Transit retaliation released; normal FATE routing may resume.");
    }

    private bool TickTransitRetaliation()
    {
        var player = this.objectTable.LocalPlayer;
        if (!this.configuration.EnableContinuousFateAutomation || player is null || player.IsDead
            || this.configuration.CombatEngine is not (CombatEngineKind.BossModReborn or CombatEngineKind.RotationSolverReborn or CombatEngineKind.AdaptiveHybrid)
            || this.IsAutomationSafetyLockoutActive() || this.IsMountedOrMounting()
            || this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51])
        { this.StopTransitRetaliation(); return false; }
        // Live encounters retain their ordinary Forlorn/retaliation radar and sync rules.
        if (this.activeFateInteraction is { } active && this.GetLiveFateByKey(active.FateKey) is { Progress: < 100 })
        { this.StopTransitRetaliation(); return false; }
        if (DateTime.UtcNow < this.nextTransitRetaliationDecision) return this.transitRetaliation is not null;
        this.nextTransitRetaliationDecision = DateTime.UtcNow.AddMilliseconds(250);
        var enemies = this.objectTable.OfType<IBattleChara>().Where(c => c.Address != IntPtr.Zero
            && c.IsTargetable && c.CurrentHp > 0 && IsBattleNpcObject(c) && IsHostileBattleNpcObject(c)
            && !this.IsKnownFriendlyBattleNpc(c)).ToArray();
        var attacking = enemies.Where(c => c.TargetObjectId == player.GameObjectId || c.CastTargetObjectId == player.GameObjectId).ToArray();
        if (this.transitRetaliation is null)
        {
            if (!this.condition[ConditionFlag.InCombat] || attacking.Length == 0) return false;
            this.StopMovementInternal(clearRoute: true);
            this.ClearPendingPostFateMount();
            this.transitRetaliation = new FateInteractionState
            {
                FateKey = "retaliation", FateName = "Surviving attackers", TerritoryTypeRowId = this.clientState.TerritoryType,
                Destination = player.Position, Keywords = [], ArmedUtc = DateTime.UtcNow,
                Behavior = FateBehaviorType.BossCombat, LevelSyncCompleted = true,
            };
            this.pluginLog.Information("Transit retaliation started; {Count} attacker(s) interrupt mounting and routing.", attacking.Length);
        }
        var state = this.transitRetaliation;
        if (state.TerritoryTypeRowId != this.clientState.TerritoryType)
        { this.StopTransitRetaliation(); return false; }
        var id = state.Retaliation.Select(enemies.Select(c => c.GameObjectId).ToArray(),
            attacking.Select(c => c.GameObjectId), this.targetManager.Target?.GameObjectId ?? 0);
        var target = enemies.FirstOrDefault(c => c.GameObjectId == id);
        if (target is null) { this.StopTransitRetaliation(); return false; }
        if (this.targetManager.Target?.GameObjectId != id) _ = this.NativeCombat.TrySetNativeCombatTarget(target);
        state.LockedCombatTargetId = id;
        // Reuse the supported provider start/release paths without pretending a completed FATE is live.
        if (DateTime.UtcNow >= state.LastConfiguredCombatEngineAttemptUtc.AddSeconds(2))
        {
            state.LastConfiguredCombatEngineAttemptUtc = DateTime.UtcNow;
            if (this.configuration.CombatEngine is CombatEngineKind.BossModReborn or CombatEngineKind.AdaptiveHybrid)
            {
                if (!state.BossModCombatActive && !state.RotationSolverCombatActive) _ = this.TryStartBossModCombatSession(state, null);
                else if (state.BossModCombatActive && this.bossModIpc.TryIsAutorotationActive(out var activeRotation) && !activeRotation)
                    _ = this.bossModIpc.TrySetActivePreset(state.BossModDesiredPresetName);
                if (this.configuration.CombatEngine == CombatEngineKind.AdaptiveHybrid && !state.BossModCombatActive)
                {
                    if (!state.RotationSolverCombatActive) _ = this.TryStartRotationSolverCombatSession(state, null);
                    else if (this.rotationSolverIpc.IsRotationReadyForJob(player.ClassJob.RowId, out _)) _ = this.rotationSolverIpc.TrySetAutoMode();
                    else _ = this.rotationSolverIpc.TrySetOffMode();
                }
            }
            else if (this.configuration.CombatEngine == CombatEngineKind.RotationSolverReborn)
            {
                if (!state.RotationSolverCombatActive) _ = this.TryStartRotationSolverCombatSession(state, null);
                else if (this.rotationSolverIpc.IsRotationReadyForJob(player.ClassJob.RowId, out _)) _ = this.rotationSolverIpc.TrySetAutoMode();
                else _ = this.rotationSolverIpc.TrySetOffMode();
            }
        }
        if (this.TryProcessCombatSidestep(state, null, target.Position)) return true;
        var range = this.ResolveSharedCombatMobilityRange();
        if (CombatHoldPolicy.HoldPosition(Vector3.Distance(player.Position, target.Position), range, target.HitboxRadius, state.HoldingFightPosition))
        {
            if (state.CombatMobilityMoveActive) this.EnsureStopMovement("Retaliation in attack range");
            state.CombatMobilityMoveActive = false;
            state.HoldingFightPosition = true;
        }
        else if (this.configuration.EnableCombatMobility && !this.condition[ConditionFlag.Casting]
            && !this.IsCombatMovementPathActive() && this.movementIpc.IsVnavmeshReady()
            && DateTime.UtcNow >= state.LastCombatMobilityMoveAttemptUtc.AddSeconds(1))
        {
            state.HoldingFightPosition = false;
            state.LastCombatMobilityMoveAttemptUtc = DateTime.UtcNow;
            var point = this.NativeCombat.ResolveNativeCombatApproachPoint(player.Position, target.Position, range + target.HitboxRadius);
            if (FateRuntimePolicy.IsFinite(point)) state.CombatMobilityMoveActive = this.movementIpc.PathfindAndMoveTo(point, flying: false);
        }
        state.CombatMobilityDirective = $"Retaliating against {target.Name}; clear attackers before mounting or routing";
        this.SetRouteActionStatus(state.CombatMobilityDirective, new Vector4(.95f, .82f, .42f, 1));
        return true;
    }
}
