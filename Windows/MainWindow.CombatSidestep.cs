using System.Numerics;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    // Runs on the existing combat decision path; no background timer or native hook.
    private bool TryProcessCombatSidestep(FateInteractionState state, IFate? fate, Vector3 target)
    {
        if (DateTime.UtcNow - state.LastSidestepDecisionUtc < TimeSpan.FromMilliseconds(100)) return state.SidestepBlocking;
        state.LastSidestepDecisionUtc = DateTime.UtcNow;
        return state.SidestepBlocking = this.ProcessCombatSidestep(state, fate, target);
    }

    private bool ProcessCombatSidestep(FateInteractionState state, IFate? fate, Vector3 target)
    {
        var player = this.objectTable.LocalPlayer;
        if (player is null || !this.configuration.EnableCombatMobility) return false;
        var sources = this.objectTable.OfType<IBattleChara>().Where(c => c.Address != IntPtr.Zero
            && c.CurrentHp > 0 && c.IsCasting && IsBattleNpcObject(c) && IsHostileBattleNpcObject(c)
            && !this.IsKnownFriendlyBattleNpc(c)).ToArray();
        var hazard = this.ResolveSharedCombatHazard(player, sources);
        if (this.activeCombatHazards.Count == 0)
        {
            if (state.CombatDodgeCommitted && state.CombatMobilityMoveActive) this.EnsureStopMovement("Dodge cast finished");
            state.CombatDodgeCommitted = false;
            state.DodgeClearance.Reset();
            return false;
        }
        if (state.CombatDodgeCommitted)
        {
            var margin = state.CombatDodgeClearance + player.HitboxRadius;
            var safe = this.activeCombatHazards.All(h => this.CombatHazardEdgeDistance(state.CombatDodgeDestination, h) >= margin - .1f);
            if (safe)
            {
                var arrived = Vector2.Distance(ToWorldVector2(player.Position), ToWorldVector2(state.CombatDodgeDestination)) < .6f
                    && this.activeCombatHazards.All(h => this.CombatHazardEdgeDistance(player.Position, h) >= margin - .1f);
                if (arrived)
                {
                    if (state.CombatMobilityMoveActive) this.EnsureStopMovement("Sidestep reached safe clearance");
                    state.CombatMobilityMoveActive = false;
                    state.CombatMobilityDirective = $"Holding sidestep {state.CombatDodgeClearance:0.0}m beyond attack edge";
                    return true;
                }
                if (state.CombatMobilityMoveActive && this.IsCombatMovementPathActive()
                    && (this.movementIpc.IsSimpleMovePathfindInProgress()
                        || state.CombatPursuitProgress.ShouldContinue(true, state.CombatDodgeDestination, player.Position, DateTime.UtcNow))) return true;
                hazard ??= this.activeCombatHazards.OrderBy(h => h.RemainingSeconds).First();
            }
            if (state.CombatMobilityMoveActive) this.EnsureStopMovement("Replan unsafe or stalled sidestep");
            state.CombatMobilityMoveActive = false;
            state.CombatDodgeCommitted = false;
        }
        if (hazard is not { } attack) return false;
        var clearance = state.DodgeClearance.ForCast(attack.SourceId, attack.ActionId, attack.CastElapsed, Random.Shared.NextSingle);
        var point = this.ResolveLateralDodgePoint(fate, player.Position, target, attack, clearance);
        if (state.CombatMobilityMoveActive) this.EnsureStopMovement("Sidestep takes priority over pursuit");
        state.CombatMobilityMoveActive = false;
        if (point is not { } safePoint || !this.movementIpc.IsVnavmeshReady())
        {
            state.CombatMobilityDirective = point is null ? "No safe navigable lateral dodge point" : "Sidestep waiting for navigation readiness";
            this.SetRouteActionStatus(state.CombatMobilityDirective, new Vector4(.95f, .82f, .42f, 1));
            return true;
        }
        state.CombatDodgeDestination = safePoint;
        state.CombatDodgeClearance = clearance;
        state.CombatDodgeCommitted = this.movementIpc.PathfindAndMoveTo(safePoint, flying: false);
        state.CombatMobilityMoveActive = state.CombatDodgeCommitted;
        state.CombatMobilityDestination = safePoint;
        if (state.CombatDodgeCommitted) state.CombatPursuitProgress.Started(safePoint, player.Position, DateTime.UtcNow);
        state.CombatMobilityDirective = $"Sidestepping {attack.ActionLabel}; {clearance:0.0}m beyond attack edge";
        this.SetRouteActionStatus(state.CombatMobilityDirective, new Vector4(.95f, .82f, .42f, 1));
        this.LogSharedCombatMobilityStatus(state, state.CombatMobilityDirective, warning: false);
        return true;
    }
}
