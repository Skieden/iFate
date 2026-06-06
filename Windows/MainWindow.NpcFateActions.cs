using System.Numerics;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double NpcFateActionMoveRetrySeconds = 2.5d;
    private const double NpcFateActionStatusIntervalSeconds = 4d;
    internal const double NpcFateActionTargetLostGraceSeconds = 10d;
    private const float NpcFateActionApproachSnapHorizontalRadius = 4f;
    private const float NpcFateActionApproachSnapVerticalRadius = 10f;
    private const float NpcFateActionRetargetDistanceThreshold = 6f;
    private const float NpcFateActionLooseAssociationRadius = 18f;

    internal bool TryProcessNpcFateActionEngine(FateInteractionState interaction, IFate liveFate, Vector3 playerPosition, bool preferNpcInteraction)
    {
        if (!preferNpcInteraction || !this.configuration.AutoInteractFateTargets)
        {
            this.ResetNpcFateActionState(interaction, stopMovement: true);
            this.ResetSharedCombatMobility(interaction, stopMovement: true);
            return false;
        }

        if (this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat])
        {
            this.ResetNpcFateActionState(interaction, stopMovement: true);
            this.ResetSharedCombatMobility(interaction, stopMovement: true);
            return false;
        }

        if (this.IsAnyFateDialogOpen())
        {
            this.ResetNpcFateActionState(interaction, stopMovement: true, clearTarget: false);
            return false;
        }

        if (this.configuration.NpcFateActionEngine == NpcFateActionEngineKind.Manual)
        {
            this.ResetNpcFateActionState(interaction, stopMovement: true);
            this.ResetSharedCombatMobility(interaction, stopMovement: true);
            return false;
        }

        if (this.configuration.NpcFateActionEngine == NpcFateActionEngineKind.NearbyOnly)
        {
            this.ResetNpcFateActionState(interaction, stopMovement: true);
            this.ResetSharedCombatMobility(interaction, stopMovement: true);
            return this.TryInteractWithNearbyFateTarget(playerPosition, liveFate, preferNpcInteraction: true);
        }

        if (!this.IsPlayerWithinActiveFateBounds(playerPosition, liveFate, interaction.Destination))
        {
            this.ResetNpcFateActionState(interaction, stopMovement: true);
            this.ResetSharedCombatMobility(interaction, stopMovement: true);
            return false;
        }

        var candidate = this.GetNpcFateActionTarget(interaction, liveFate, playerPosition);
        if (candidate is null)
        {
            if (interaction.NpcFateActionMoveActive
                && interaction.LastNpcFateActionTargetUtc != DateTime.MinValue
                && (DateTime.UtcNow - interaction.LastNpcFateActionTargetUtc).TotalSeconds >= NpcFateActionTargetLostGraceSeconds)
            {
                this.LogNpcFateActionStatus(interaction, $"NPC action engine lost its target for {interaction.FateName}; waiting for the next event NPC/object.", warning: false);
                this.ResetNpcFateActionState(interaction, stopMovement: true);
                this.ResetSharedCombatMobility(interaction, stopMovement: true);
            }

            return false;
        }

        interaction.LastNpcFateActionTargetUtc = DateTime.UtcNow;
        interaction.NpcFateActionTargetAddress = candidate.Address;
        interaction.NpcFateActionTargetName = candidate.Name.ToString();
        interaction.NpcFateActionTargetPosition = candidate.Position;

        if (Vector3.Distance(playerPosition, candidate.Position) <= FateConstants.InteractionReachDistance)
        {
            return this.TryOpenObjectInteraction(candidate, interaction);
        }

        if (this.TryMoveToNpcFateActionTarget(interaction, candidate))
        {
            return true;
        }

        return this.TryInteractWithNearbyFateTarget(playerPosition, liveFate, preferNpcInteraction: true);
    }

    private IGameObject? GetNpcFateActionTarget(FateInteractionState interaction, IFate liveFate, Vector3 playerPosition)
    {
        var currentTarget = this.targetManager.Target;
        if (this.IsValidNpcFateActionTarget(currentTarget, liveFate, playerPosition, interaction.Destination))
        {
            return currentTarget;
        }

        return this.objectTable
            .Where(candidate => this.IsValidNpcFateActionTarget(candidate, liveFate, playerPosition, interaction.Destination))
            .Select(candidate => new
            {
                Candidate = candidate!,
                Score = this.ScoreNpcFateActionTarget(interaction, playerPosition, candidate!),
            })
            .OrderBy(entry => entry.Score)
            .ThenBy(entry => entry.Candidate.Name.ToString(), StringComparer.OrdinalIgnoreCase)
            .Select(entry => entry.Candidate)
            .FirstOrDefault();
    }

    private bool IsValidNpcFateActionTarget(IGameObject? candidate, IFate liveFate, Vector3 playerPosition, Vector3 destination)
    {
        if (candidate is null || candidate.Address == IntPtr.Zero || !candidate.IsTargetable)
        {
            return false;
        }

        // Accept either event-style world objects or battle NPCs, but ensure the object is part
        // of the current live FATE (by matching the game's FateId) to avoid selecting unrelated
        // encounter objects.
        // Use interface-type checks for battle NPCs (hot path) and fall back to a defensive
        // kind-name check for event-like objects to preserve behavior.
        var isBattleNpcLike = candidate is IBattleChara;
        var isEventLike = !isBattleNpcLike && candidate.ObjectKind.ToString().Contains("Event", StringComparison.OrdinalIgnoreCase);
        if (!isEventLike && !isBattleNpcLike)
        {
            return false;
        }

        if (candidate is IBattleChara battleChara
            && battleChara.StatusFlags.HasFlag(StatusFlags.Hostile))
        {
            return false;
        }

        // Ensure object is actually associated with this live FATE (if the FATE has a FateId).
        // Some event objects/NPCs do not reliably expose FateId; allow a tight, in-bounds fallback
        // so interaction automation still progresses instead of idling.
        if (liveFate.FateId != 0)
        {
            var fateId = ClientInterop.GetGameObjectFateId(candidate.Address);
            if (fateId != liveFate.FateId)
            {
                var closeToObjective = Vector2.Distance(candidate.Position.ToVector2(), destination.ToVector2()) <= NpcFateActionLooseAssociationRadius;
                if (!isEventLike || !closeToObjective)
                {
                    return false;
                }
            }
        }

        if (!this.IsPlayerWithinActiveFateBounds(candidate.Position, liveFate, destination))
        {
            return false;
        }

        var distanceToPlayer = Vector3.Distance(playerPosition, candidate.Position);
        var maxSearchDistance = Math.Max(24f, liveFate.Radius + FateAutomationSafetyRadiusPadding);
        return distanceToPlayer <= maxSearchDistance;
    }

    private float ScoreNpcFateActionTarget(FateInteractionState interaction, Vector3 playerPosition, IGameObject candidate)
    {
        var playerDistance = Vector3.Distance(playerPosition, candidate.Position);
        var destinationDistance = Vector2.Distance(interaction.Destination.ToVector2(), candidate.Position.ToVector2());
        var score = playerDistance + (0.35f * destinationDistance);
        if (candidate.Address == interaction.NpcFateActionTargetAddress)
        {
            score -= 4f;
        }

        if (this.targetManager.Target?.Address == candidate.Address)
        {
            score -= 2f;
        }

        return score;
    }

    private bool TryMoveToNpcFateActionTarget(FateInteractionState interaction, IGameObject candidate)
    {
        this.TrySetInteractionTarget(candidate);

        if (this.movementIpc.IsPathRunning() || this.movementIpc.IsSimpleMovePathfindInProgress())
        {
            if (interaction.NpcFateActionMoveActive
                && interaction.NpcFateActionTargetPosition != Vector3.Zero
                && Vector3.Distance(interaction.NpcFateActionTargetPosition, candidate.Position) > NpcFateActionRetargetDistanceThreshold)
            {
                this.EnsureStopMovement("MainWindow.NpcFateActions.TryMoveToNpcFateActionTarget (retarget)");
                interaction.NpcFateActionMoveActive = false;
            }
            else
            {
                interaction.NpcFateActionMoveActive = true;
                this.SetRouteActionStatus($"Walking to {candidate.Name} for {interaction.FateName}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                return true;
            }
        }

        if ((DateTime.UtcNow - interaction.LastNpcFateActionMoveAttemptUtc).TotalSeconds < NpcFateActionMoveRetrySeconds)
        {
            return interaction.NpcFateActionMoveActive;
        }

        var approachPoint = this.ResolveNpcFateActionApproachPoint(candidate.Position);
        interaction.LastNpcFateActionMoveAttemptUtc = DateTime.UtcNow;
        if (!this.movementIpc.PathfindAndMoveTo(approachPoint, flying: false))
        {
            this.LogNpcFateActionStatus(interaction, $"NPC action engine could not start a local path to {candidate.Name} for {interaction.FateName}.", warning: true);
            interaction.NpcFateActionMoveActive = false;
            return false;
        }

        interaction.NpcFateActionMoveActive = true;
        interaction.NpcFateActionTargetPosition = approachPoint;
        this.LogNpcFateActionStatus(interaction, $"NPC action engine routed to {candidate.Name} for {interaction.FateName}.", warning: false);
        this.SetRouteActionStatus($"Walking to {candidate.Name} for {interaction.FateName}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true;
    }

    private Vector3 ResolveNpcFateActionApproachPoint(Vector3 targetPosition)
        => this.movementIpc.PointOnFloor(targetPosition, allowUnlandable: false, verticalSearch: NpcFateActionApproachSnapVerticalRadius)
            ?? this.movementIpc.NearestPoint(targetPosition, NpcFateActionApproachSnapHorizontalRadius, NpcFateActionApproachSnapVerticalRadius)
            ?? targetPosition;

    internal void ResetNpcFateActionState(FateInteractionState interaction, bool stopMovement, bool clearTarget = true)
    {
        if (stopMovement && (interaction.NpcFateActionMoveActive || this.movementIpc.IsPathRunning() || this.movementIpc.IsSimpleMovePathfindInProgress()))
        {
            this.EnsureStopMovement("MainWindow.NpcFateActions.ResetNpcFateActionState");
        }

        interaction.NpcFateActionMoveActive = false;
        interaction.LastNpcFateActionMoveAttemptUtc = DateTime.MinValue;
        if (clearTarget)
        {
            this.ClearTrackedFateInteractionTarget(interaction.NpcFateActionTargetAddress);
            interaction.LastNpcFateActionTargetUtc = DateTime.MinValue;
            interaction.NpcFateActionTargetAddress = IntPtr.Zero;
            interaction.NpcFateActionTargetName = string.Empty;
            interaction.NpcFateActionTargetPosition = Vector3.Zero;
        }
    }

    private void OnFateInteractionCleared(FateInteractionState interaction)
    {
        this.FinalizeCombatLearningAttempt(interaction, completed: false, DateTime.UtcNow);
        this.ResetNpcFateActionState(interaction, stopMovement: true);
        this.ResetSharedCombatMobility(interaction, stopMovement: true);
    }

    private void LogNpcFateActionStatus(FateInteractionState interaction, string message, bool warning)
    {
        if (!this.TryLogCombatStatus(interaction.LastNpcFateActionStatusUtc, NpcFateActionStatusIntervalSeconds, message, warning))
        {
            return;
        }

        interaction.LastNpcFateActionStatusUtc = DateTime.UtcNow;
    }
}
