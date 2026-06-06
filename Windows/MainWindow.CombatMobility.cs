using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double CombatMobilityRetrySeconds = 1d;
    private const double CombatMobilityStatusIntervalSeconds = 4d;
    private const float CombatMobilityMaximumDesiredRange = 18f;
    private const float CombatMobilityMinimumAvoidRange = 8f;
    private const float CombatMobilityPathRefreshDistance = 3f;
    private const float CombatMobilityThreatRadius = 6.5f;
    private const int CombatMobilityThreatThreshold = 2;
    private const float CombatMobilityFateBoundsPadding = 1.5f;
    private const float CombatMobilityOutOfBoundsPenalty = 150f;

    internal void ProcessSharedCombatMobility(FateInteractionState interaction, IFate? liveFate, CombatEngineKind engine, float? desiredRangeOverride = null, CombatRadarSnapshot? radar = null)
    {
        if (!this.configuration.EnableCombatMobility || liveFate is null)
        {
            this.ResetSharedCombatMobility(interaction, stopMovement: true);
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null || this.condition[ConditionFlag.Casting])
        {
            this.ResetSharedCombatMobility(interaction, stopMovement: true);
            return;
        }

        if (!this.IsCombatEnginePositionEligible(interaction, liveFate, localPlayer.Position))
        {
            this.ResetSharedCombatMobility(interaction, stopMovement: true);
            return;
        }

        radar ??= this.BuildCombatRadarSnapshot(interaction, liveFate, localPlayer.Position);
        interaction.CombatRadarSummary = radar.Summary;

        var nearbyTargets = radar.Contacts
            .Select(contact => contact.Target)
            .Where(candidate => candidate.CurrentHp > 0 && candidate.IsTargetable)
            .ToArray();
        if (nearbyTargets.Length == 0)
        {
            this.ResetSharedCombatMobility(interaction, stopMovement: true);
            this.LogSharedCombatMobilityStatus(
                interaction,
                $"{this.GetCombatEngineDisplayName(engine)} is waiting for {interaction.FateName}; no reachable live FATE mob is available.",
                warning: false);
            return;
        }

        var focusTarget = radar.Focus?.Target
            ?? this.ResolveSharedCombatMobilityTarget(interaction, liveFate, localPlayer.Position, radar)
            ?? nearbyTargets[0];
        var focusTargetName = focusTarget.Name.ToString();

        if ((DateTime.UtcNow - interaction.LastCombatMobilityRetargetUtc).TotalSeconds >= NativeCombatService.NativeCombatRetargetCooldownSeconds)
        {
            _ = this.NativeCombat.TrySetNativeCombatTarget(focusTarget);
            interaction.LastCombatMobilityRetargetUtc = DateTime.UtcNow;
        }

        var desiredRange = this.ResolveSharedCombatMobilityRange(desiredRangeOverride);

        // NEW: Try new avoidance system first if enabled
        Vector3? newSystemTargetPoint = null;
        if (this.ShouldUseNewAvoidanceSystem())
        {
            var isMelee = desiredRange < 10f;
            newSystemTargetPoint = this.FindOptimalPosition(
                liveFate,
                interaction.Destination,
                localPlayer.Position,
                focusTarget.Position,
                nearbyTargets,
                desiredRange,
                isMelee);
        }

        // LEGACY: Fall back to old hazard resolution if new system not available or disabled
        var hazard = (newSystemTargetPoint == null && this.configuration.EnableCombatAvoidance)
            ? this.ResolveSharedCombatHazard(localPlayer, nearbyTargets)
            : null;
        var survival = this.EvaluateSharedCombatSurvival(interaction, localPlayer, nearbyTargets, hazard, desiredRange);
        var effectiveDesiredRange = survival.DesiredRange;
        var shouldDodgeHazard = hazard is not null;
        var activeHazard = hazard.GetValueOrDefault();
        var packSize = radar.PrimaryCluster?.Contacts.Count ?? 0;
        var isTankRoundup = !survival.ShouldEmergencyRetreat && !shouldDodgeHazard && this.ShouldUseTankCombatRoundup(interaction, packSize);
        var focusAnchorPosition = radar.Focus is not null
            ? this.ResolveCombatRadarApproachAnchor(interaction, radar, effectiveDesiredRange)
            : focusTarget.Position;

        // Determine target point: new system > legacy hazard dodge > spacing > approach
        Vector3 targetPoint;
        bool usingNewSystem = false;
        bool shouldUseSpacing = false;

        if (newSystemTargetPoint.HasValue)
        {
            targetPoint = newSystemTargetPoint.Value;
            usingNewSystem = true;
        }
        else
        {
            shouldUseSpacing = survival.ShouldEmergencyRetreat
                || (!shouldDodgeHazard
                    && this.configuration.EnableCombatAvoidance
                    && this.ShouldUseSharedCombatAvoidance(localPlayer.Position, focusAnchorPosition, nearbyTargets, effectiveDesiredRange));
            targetPoint = shouldDodgeHazard
                ? this.ResolveCombatHazardAvoidancePoint(liveFate, interaction.Destination, localPlayer.Position, focusAnchorPosition, activeHazard, effectiveDesiredRange)
                : shouldUseSpacing
                    ? this.ResolveSharedCombatAvoidancePoint(liveFate, interaction.Destination, localPlayer.Position, focusAnchorPosition, nearbyTargets, effectiveDesiredRange)
                    : this.NativeCombat.ResolveNativeCombatApproachPoint(localPlayer.Position, focusAnchorPosition, effectiveDesiredRange);
        }

        var alreadyPositioned = usingNewSystem
            ? Vector3.DistanceSquared(localPlayer.Position, targetPoint) < CombatMobilityPathRefreshDistance * CombatMobilityPathRefreshDistance
            : shouldDodgeHazard
                ? !this.IsPlayerInsideCombatHazard(localPlayer.Position, activeHazard)
                : shouldUseSpacing
                    ? this.IsSharedCombatAvoidanceSatisfied(localPlayer.Position, focusAnchorPosition, nearbyTargets, effectiveDesiredRange)
                : this.NativeCombat.IsTargetWithinNativeCombatRange(localPlayer.Position, focusAnchorPosition, effectiveDesiredRange);
        var directive = survival.ShouldEmergencyRetreat
            ? shouldDodgeHazard
                ? $"Emergency retreat at {survival.HpRatio * 100f:F0}% HP while dodging {activeHazard.ActionLabel} from {activeHazard.SourceName}"
                : $"Emergency retreat at {survival.HpRatio * 100f:F0}% HP around {focusTargetName}"
            : isTankRoundup
                ? $"Round up a {packSize}-mob pack around {focusTargetName}"
            : usingNewSystem
                ? $"Avoidance repositioning around {focusTargetName} (new system)"
            : BuildCombatMobilityDirective(hazard, shouldUseSpacing, focusTargetName);

        if (this.IsCombatMovementPathActive()
            && (!string.Equals(interaction.CombatMobilityDirective, directive, StringComparison.Ordinal)
                || this.HasCombatMovementDestinationChanged(interaction.CombatMobilityDestination, targetPoint, CombatMobilityPathRefreshDistance)))
        {
            this.EnsureStopMovement("MainWindow.CombatMobility");

            interaction.CombatMobilityMoveActive = false;
            interaction.LastCombatMobilityMoveAttemptUtc = DateTime.MinValue;
            interaction.CombatMobilityDestination = Vector3.Zero;
        }

        interaction.CombatMobilityTargetAddress = focusTarget.Address;
        interaction.CombatMobilityTargetName = focusTargetName;
        interaction.CombatMobilityDirective = directive;

        if (alreadyPositioned)
        {
            if (this.IsCombatMovementPathActive())
            {
                this.EnsureStopMovement("MainWindow.CombatMobility");
            }

            interaction.CombatMobilityMoveActive = false;
            interaction.CombatMobilityDestination = Vector3.Zero;
            interaction.CombatMobilityDirective = string.Empty;
            return;
        }

        if (this.IsCombatMovementPathActive())
        {
            interaction.CombatMobilityMoveActive = true;
            return;
        }

        if ((DateTime.UtcNow - interaction.LastCombatMobilityMoveAttemptUtc).TotalSeconds < CombatMobilityRetrySeconds)
        {
            return;
        }

        interaction.LastCombatMobilityMoveAttemptUtc = DateTime.UtcNow;
        if (!this.MovementAutomation.movementIpc.PathfindAndMoveTo(targetPoint, flying: false))
        {
            interaction.CombatMobilityMoveActive = false;
            interaction.CombatMobilityDestination = Vector3.Zero;
            this.LogSharedCombatMobilityStatus(
                interaction,
                $"{this.GetCombatEngineDisplayName(engine)} could not start a combat {(shouldDodgeHazard ? "hazard dodge" : shouldUseSpacing ? "spacing" : "approach")} path for {interaction.FateName}.",
                warning: true);
            return;
        }

        interaction.CombatMobilityMoveActive = true;
        interaction.CombatMobilityDestination = targetPoint;

        // Determine status message based on which system is being used
        string statusMessage;
        if (usingNewSystem)
        {
            statusMessage = $"{this.GetCombatEngineDisplayName(engine)} is repositioning via new avoidance system at {interaction.FateName} around {focusTargetName}.";
        }
        else if (shouldDodgeHazard)
        {
            statusMessage = $"{this.GetCombatEngineDisplayName(engine)} is dodging {activeHazard.ActionLabel} from {activeHazard.SourceName} at {interaction.FateName}.";
        }
        else if (isTankRoundup)
        {
            statusMessage = $"{this.GetCombatEngineDisplayName(engine)} is rounding up a {packSize}-mob pack at {interaction.FateName} around {focusTargetName}.";
        }
        else if (shouldUseSpacing)
        {
            statusMessage = $"{this.GetCombatEngineDisplayName(engine)} is repositioning at {interaction.FateName} to restore safer ranged spacing around {focusTargetName}.";
        }
        else
        {
            statusMessage = $"{this.GetCombatEngineDisplayName(engine)} is moving into range for {interaction.FateName} via {focusTargetName}.";
        }

        this.LogSharedCombatMobilityStatus(interaction, statusMessage, warning: false);
    }

    internal void ResetSharedCombatMobility(FateInteractionState interaction, bool stopMovement)
    {
        if (stopMovement && (interaction.CombatMobilityMoveActive || this.MovementAutomation.movementIpc.IsPathRunning() || this.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress()))
        {
            this.EnsureStopMovement("MainWindow.CombatMobility (ResetShared)");
        }

        interaction.CombatMobilityMoveActive = false;
        interaction.LastCombatMobilityMoveAttemptUtc = DateTime.MinValue;
        interaction.LastCombatMobilityStatusUtc = DateTime.MinValue;
        interaction.LastCombatMobilityRetargetUtc = DateTime.MinValue;
        interaction.CombatMobilityTargetAddress = IntPtr.Zero;
        interaction.CombatMobilityTargetName = string.Empty;
        interaction.CombatMobilityDestination = Vector3.Zero;
        interaction.CombatMobilityDirective = string.Empty;
        interaction.CombatRadarSummary = string.Empty;
    }

    private IBattleChara? ResolveSharedCombatMobilityTarget(FateInteractionState interaction, IFate liveFate, Vector3 playerPosition, CombatRadarSnapshot? radar = null)
    {
        var currentTarget = this.GetCurrentFateBattleTarget(liveFate);
        if (currentTarget is not null && currentTarget.CurrentHp > 0)
        {
            return currentTarget;
        }

        return this.NativeCombat.BuildNativeCombatTargetCandidates(interaction, liveFate, playerPosition, radar)
            .OrderByDescending(entry => entry.Score)
            .Select(entry => entry.Target)
            .FirstOrDefault();
    }

    private float ResolveSharedCombatMobilityRange(float? desiredRangeOverride = null)
    {
        if (desiredRangeOverride is { } explicitRange)
        {
            return Math.Clamp(explicitRange, NativeCombatService.NativeCombatMeleeRange, CombatMobilityMaximumDesiredRange);
        }

        var profile = this.NativeCombat.GetCurrentNativeCombatProfile();
        if (profile is not null)
        {
            return Math.Clamp(profile.PreferredRange, NativeCombatService.NativeCombatMeleeRange, CombatMobilityMaximumDesiredRange);
        }

        var jobId = this.objectTable.LocalPlayer?.ClassJob.RowId ?? 0;
        return jobId switch
        {
            5u or 23u or 31u or 38u or 6u or 24u or 28u or 33u or 40u or 7u or 25u or 26u or 27u or 35u or 36u or 42u => CombatMobilityMaximumDesiredRange,
            _ => NativeCombatService.NativeCombatMeleeRange,
        };
    }

    internal bool IsCombatMovementPathActive()
        => this.MovementAutomation.movementIpc.IsPathRunning() || this.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress();

    internal bool HasCombatMovementDestinationChanged(Vector3 previousDestination, Vector3 nextDestination, float refreshDistance)
        => Vector3.DistanceSquared(previousDestination, nextDestination) > refreshDistance * refreshDistance;

    private bool ShouldUseSharedCombatAvoidance(Vector3 playerPosition, Vector3 focusTargetPosition, IReadOnlyList<IBattleChara> nearbyTargets, float desiredRange)
    {
        // NEW: Check if melee avoidance is enabled
        var isMelee = desiredRange < 10f;
        if (isMelee && !this.configuration.AvoidanceEnableMelee)
        {
            return false;
        }

        // OLD: Hard disable for melee removed - now configurable
        // if (desiredRange < 10f) { return false; }

        var distanceToFocus = Vector3.Distance(playerPosition, focusTargetPosition);
        var closeThreats = nearbyTargets.Count(candidate => Vector2.Distance(candidate.Position.ToVector2(), playerPosition.ToVector2()) <= CombatMobilityThreatRadius);
        return closeThreats >= CombatMobilityThreatThreshold
            || distanceToFocus < MathF.Max(5f, desiredRange * 0.55f);
    }

    private bool IsSharedCombatAvoidanceSatisfied(Vector3 playerPosition, Vector3 focusTargetPosition, IReadOnlyList<IBattleChara> nearbyTargets, float desiredRange)
    {
        var standoffRange = Math.Clamp(desiredRange, CombatMobilityMinimumAvoidRange, CombatMobilityMaximumDesiredRange);
        var closeThreats = nearbyTargets.Count(candidate => Vector2.Distance(candidate.Position.ToVector2(), playerPosition.ToVector2()) <= CombatMobilityThreatRadius);
        return Vector3.Distance(playerPosition, focusTargetPosition) >= standoffRange - 1.5f
            && closeThreats < CombatMobilityThreatThreshold;
    }

    private Vector3 ResolveSharedCombatAvoidancePoint(IFate liveFate, Vector3 destination, Vector3 playerPosition, Vector3 focusTargetPosition, IReadOnlyList<IBattleChara> nearbyTargets, float desiredRange)
    {
        var closeThreats = nearbyTargets
            .Where(candidate => Vector2.Distance(candidate.Position.ToVector2(), playerPosition.ToVector2()) <= CombatMobilityThreatRadius * 1.5f)
            .ToArray();
        var threatCentroid = closeThreats.Length == 0
            ? focusTargetPosition.ToVector2()
            : new Vector2(
                (float)closeThreats.Average(candidate => candidate.Position.X),
                (float)closeThreats.Average(candidate => candidate.Position.Z));

        var retreatDirection = focusTargetPosition.ToVector2() - threatCentroid;
        if (retreatDirection.LengthSquared() <= 0.01f)
        {
            retreatDirection = playerPosition.ToVector2() - focusTargetPosition.ToVector2();
        }

        if (retreatDirection.LengthSquared() <= 0.01f)
        {
            retreatDirection = Vector2.UnitX;
        }

        retreatDirection = Vector2.Normalize(retreatDirection);
        var retreatRange = Math.Clamp(desiredRange, CombatMobilityMinimumAvoidRange, CombatMobilityMaximumDesiredRange);
        var rawPoint = new Vector3(
            focusTargetPosition.X + (retreatDirection.X * retreatRange),
            focusTargetPosition.Y,
            focusTargetPosition.Z + (retreatDirection.Y * retreatRange));
        return this.ResolvePreferredCombatMobilityPoint(liveFate, destination, rawPoint);
    }

    private Vector3 ResolvePreferredCombatMobilityPoint(IFate liveFate, Vector3 destination, Vector3 rawPoint)
    {
        var constrainedPoint = this.ConstrainCombatMobilityPointToActiveFateBounds(rawPoint, liveFate, destination);
        var snappedPoint = this.ResolveCombatMobilityFloorPoint(constrainedPoint);
        if (this.IsPlayerWithinActiveFateBounds(snappedPoint, liveFate, destination))
        {
            return snappedPoint;
        }

        var reclampedPoint = this.ConstrainCombatMobilityPointToActiveFateBounds(snappedPoint, liveFate, destination);
        return this.ResolveCombatMobilityFloorPoint(reclampedPoint);
    }

    private Vector3 ResolveCombatMobilityFloorPoint(Vector3 point)
        => this.MovementAutomation.movementIpc.PointOnFloor(point, allowUnlandable: false, verticalSearch: NativeCombatService.NativeCombatApproachVerticalRadius)
            ?? this.MovementAutomation.movementIpc.NearestPoint(point, NativeCombatService.NativeCombatApproachHorizontalRadius, NativeCombatService.NativeCombatApproachVerticalRadius)
            ?? point;

    private IEnumerable<Vector3> ExpandCombatMobilityCandidatesToFateBounds(IFate liveFate, Vector3 destination, IEnumerable<Vector3> rawCandidates)
    {
        foreach (var rawCandidate in rawCandidates)
        {
            yield return rawCandidate;

            var boundedCandidate = this.ConstrainCombatMobilityPointToActiveFateBounds(rawCandidate, liveFate, destination);
            if (Vector2.Distance(ToWorldVector2(rawCandidate), ToWorldVector2(boundedCandidate)) <= 0.05f)
            {
                continue;
            }

            yield return boundedCandidate;
        }
    }

    private Vector3 ConstrainCombatMobilityPointToActiveFateBounds(Vector3 point, IFate liveFate, Vector3 destination)
    {
        if (this.IsPlayerWithinActiveFateBounds(point, liveFate, destination))
        {
            return point;
        }

        var safetyRadius = Math.Max(FateConstants.InteractionDestinationTolerance, liveFate.Radius + FateAutomationSafetyRadiusPadding);
        var interiorRadius = MathF.Max(1f, safetyRadius - CombatMobilityFateBoundsPadding);
        var centerCandidate = ProjectPointInsideCircle(point, liveFate.Position, interiorRadius);
        var destinationCandidate = ProjectPointInsideCircle(point, destination, interiorRadius);
        return Vector2.Distance(ToWorldVector2(point), ToWorldVector2(centerCandidate)) <= Vector2.Distance(ToWorldVector2(point), ToWorldVector2(destinationCandidate))
            ? centerCandidate
            : destinationCandidate;
    }

    private float GetCombatMobilityOutOfBoundsPenalty(Vector3 point, IFate liveFate, Vector3 destination)
        => this.IsPlayerWithinActiveFateBounds(point, liveFate, destination)
            ? 0f
            : CombatMobilityOutOfBoundsPenalty;

    private static Vector3 ProjectPointInsideCircle(Vector3 point, Vector3 center, float radius)
    {
        var offset = ToWorldVector2(point) - ToWorldVector2(center);
        if (offset.LengthSquared() <= radius * radius)
        {
            return point;
        }

        if (offset.LengthSquared() <= 0.01f)
        {
            return new Vector3(center.X + radius, point.Y, center.Z);
        }

        var direction = Vector2.Normalize(offset);
        return new Vector3(center.X + (direction.X * radius), point.Y, center.Z + (direction.Y * radius));
    }

    private void LogSharedCombatMobilityStatus(FateInteractionState interaction, string message, bool warning)
    {
        if (!this.TryLogCombatStatus(interaction.LastCombatMobilityStatusUtc, CombatMobilityStatusIntervalSeconds, message, warning))
        {
            return;
        }

        interaction.LastCombatMobilityStatusUtc = DateTime.UtcNow;
    }
}
