using System.Numerics;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;
using iFate.Services.Combat;
using CharacterStruct = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const float CombatHazardMinimumEffectRange = .1f;
    private const float CombatHazardRectangleMinimumWidth = .1f;
    private const float CombatHazardSafetyBuffer = 1.25f;
    private const float CombatHazardMaximumLeadSeconds = 3.5f;
    private const float CombatHazardMinimumCommitRatio = 0.18f;
    private readonly List<CombatHazardSnapshot> activeCombatHazards = [];
    private DateTime lastCombatHazardScanUtc = DateTime.MinValue;

    private CombatHazardSnapshot? ResolveSharedCombatHazard(IGameObject localPlayer, IReadOnlyList<IBattleChara> nearbyTargets)
    {
        this.activeCombatHazards.Clear();
        this.lastCombatHazardScanUtc = DateTime.UtcNow;
        CombatHazardSnapshot? best = null;
        var bestScore = float.NegativeInfinity;

        foreach (var candidate in nearbyTargets)
        {
            var hazard = this.TryBuildCombatHazardSnapshot(candidate, localPlayer);
            if (hazard is not { } resolved)
            {
                continue;
            }
            this.activeCombatHazards.Add(resolved);

            var overlap = this.GetCombatHazardOverlap(localPlayer.Position, resolved);
            if (overlap <= 0f)
            {
                continue;
            }

            var urgency = (overlap * 10f) + MathF.Max(0f, CombatHazardMaximumLeadSeconds - resolved.RemainingSeconds);
            if (urgency <= bestScore)
            {
                continue;
            }

            best = resolved;
            bestScore = urgency;
        }

        return best;
    }

    private unsafe CombatHazardSnapshot? TryBuildCombatHazardSnapshot(IBattleChara source, IGameObject localPlayer)
    {
        if (!source.IsCasting || source.CastActionId == 0 || source.Address == IntPtr.Zero)
        {
            return null;
        }

        var actionRow = this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(source.CastActionId);
        if (!actionRow.HasValue)
        {
            return null;
        }

        var action = actionRow.Value;
        var effectRange = MathF.Max(0f, action.EffectRange);
        var width = MathF.Max(0f, action.XAxisModifier);
        if (!ShouldConsiderCombatHazard(action, source, localPlayer, effectRange, width))
        {
            return null;
        }

        var totalCastTime = MathF.Max(0.01f, source.TotalCastTime);
        var remainingSeconds = MathF.Max(0.01f, totalCastTime - source.CurrentCastTime);
        var commitRatio = source.CurrentCastTime / totalCastTime;
        if (remainingSeconds > CombatHazardMaximumLeadSeconds && commitRatio < CombatHazardMinimumCommitRatio)
        {
            return null;
        }

        var targetObject = source.CastTargetObjectId != 0
            ? this.objectTable.SearchById(source.CastTargetObjectId)
            : null;
        var hasTargetLocation = this.TryGetCharacterCastTargetLocation(source.Address, out var targetLocation);
        var actionLabel = this.GetNativeCombatActionLabel(source.CastActionId);
        var sourceName = source.Name.ToString();

        if ((action.CastType is 4 or 8 or 12) && this.TryResolveRectangularCombatHazard(
            source,
            targetObject,
            targetLocation,
            hasTargetLocation,
            effectRange,
            width,
            actionLabel,
            sourceName,
            remainingSeconds,
            out var lineHazard))
        {
            return lineHazard with { SourceId = source.GameObjectId, ActionId = source.CastActionId, CastElapsed = source.CurrentCastTime };
        }

        if (this.TryResolveCircularCombatHazard(
            source,
            localPlayer,
            targetObject,
            targetLocation,
            hasTargetLocation,
            effectRange,
            actionLabel,
            sourceName,
            remainingSeconds,
            out var circleHazard))
        {
            return circleHazard with { SourceId = source.GameObjectId, ActionId = source.CastActionId, CastElapsed = source.CurrentCastTime };
        }

        return null;
    }

    private bool TryResolveRectangularCombatHazard(
        IBattleChara source,
        IGameObject? targetObject,
        Vector3 targetLocation,
        bool hasTargetLocation,
        float effectRange,
        float width,
        string actionLabel,
        string sourceName,
        float remainingSeconds,
        out CombatHazardSnapshot hazard)
    {
        hazard = default;
        if (width <= 0)
        {
            return false;
        }

        var sourcePoint = ToWorldVector2(source.Position);
        var aimPoint = ToWorldVector2(targetObject?.Position ?? targetLocation);
        var aimVector = aimPoint - sourcePoint;
        var aimDistance = aimVector.Length();
        if (aimDistance < .01f) aimVector = new Vector2(MathF.Sin(source.Rotation), MathF.Cos(source.Rotation));
        // Installed BossMod AIHintsBuilder uses EffectRange + hitbox and XAxisModifier / 2.
        var length = MathF.Max(effectRange + source.HitboxRadius, .1f);

        hazard = new CombatHazardSnapshot(
            CombatHazardShape.Capsule,
            sourceName,
            actionLabel,
            source.Position,
            source.Position,
            Vector2.Normalize(aimVector),
            length,
            width * .5f,
            remainingSeconds);
        return true;
    }

    private bool TryResolveCircularCombatHazard(
        IBattleChara source,
        IGameObject localPlayer,
        IGameObject? targetObject,
        Vector3 targetLocation,
        bool hasTargetLocation,
        float effectRange,
        string actionLabel,
        string sourceName,
        float remainingSeconds,
        out CombatHazardSnapshot hazard)
    {
        hazard = default;
        if (effectRange < CombatHazardMinimumEffectRange)
        {
            return false;
        }

        var center = hasTargetLocation
            ? targetLocation
            : targetObject?.Position
                ?? (source.CastTargetObjectId == localPlayer.GameObjectId ? localPlayer.Position : source.Position);

        var radius = effectRange;
        if (Vector2.Distance(ToWorldVector2(center), ToWorldVector2(source.Position)) <= 1f)
        {
            radius += source.HitboxRadius;
        }

        hazard = new CombatHazardSnapshot(
            CombatHazardShape.Circle,
            sourceName,
            actionLabel,
            source.Position,
            center,
            Vector2.Zero,
            0f,
            radius,
            remainingSeconds);
        return true;
    }

    private bool TryGetCharacterCastTargetLocation(IntPtr characterAddress, out Vector3 targetLocation)
    {
        if (!ClientInterop.TryGetCharacterCastTargetLocation(characterAddress, out var loc))
        {
            targetLocation = default;
            return false;
        }

        targetLocation = loc;
        return HasMeaningfulCombatHazardLocation(targetLocation);
    }

    private bool IsPlayerInsideCombatHazard(Vector3 playerPosition, CombatHazardSnapshot hazard)
        => this.GetCombatHazardOverlap(playerPosition, hazard) > 0f;

    private float CombatHazardEdgeDistance(Vector3 point, CombatHazardSnapshot hazard)
        => new DodgeArea(ToWorldVector2(hazard.AnchorPosition),
            hazard.Shape == CombatHazardShape.Capsule ? ToWorldVector2(hazard.AnchorPosition) + hazard.Direction * hazard.Length : ToWorldVector2(hazard.AnchorPosition),
            hazard.Radius).EdgeDistance(ToWorldVector2(point));

    private Vector3? ResolveLateralDodgePoint(IFate? fate, Vector3 player, Vector3 target, CombatHazardSnapshot hazard, float clearance)
    {
        clearance += this.objectTable.LocalPlayer?.HitboxRadius ?? 0;
        var areas = this.activeCombatHazards.Select(h => new DodgeArea(ToWorldVector2(h.AnchorPosition),
            h.Shape == CombatHazardShape.Capsule ? ToWorldVector2(h.AnchorPosition) + h.Direction * h.Length : ToWorldVector2(h.AnchorPosition), h.Radius)).ToArray();
        var forward = hazard.Shape == CombatHazardShape.Capsule ? hazard.Direction : ToWorldVector2(target) - ToWorldVector2(player);
        foreach (var point in SidestepPolicy.Candidates(ToWorldVector2(player), forward, areas, clearance))
        {
            var proposed = new Vector3(point.X, player.Y, point.Y);
            if (fate is not null && Vector2.Distance(point, ToWorldVector2(fate.Position)) >= fate.Radius - .5f) continue;
            var floor = this.movementIpc.PointOnFloor(proposed, allowUnlandable: false, verticalSearch: 1);
            if (floor is not { } candidate || !FateRuntimePolicy.IsFinite(candidate)
                || areas.Any(a => a.EdgeDistance(ToWorldVector2(candidate)) < clearance - .1f)) continue;
            return candidate;
        }
        return null;
    }

    private float GetCombatHazardOverlap(Vector3 playerPosition, CombatHazardSnapshot hazard)
    {
        var playerPoint = ToWorldVector2(playerPosition);
        return hazard.Shape switch
        {
            CombatHazardShape.Circle => (hazard.Radius + CombatHazardSafetyBuffer) - Vector2.Distance(playerPoint, ToWorldVector2(hazard.AnchorPosition)),
            CombatHazardShape.Capsule => (hazard.Radius + CombatHazardSafetyBuffer) - Vector2.Distance(playerPoint, ClosestPointOnSegment(playerPoint, ToWorldVector2(hazard.AnchorPosition), ToWorldVector2(hazard.AnchorPosition) + (hazard.Direction * hazard.Length))),
            _ => float.NegativeInfinity,
        };
    }

    private Vector3 ResolveCombatHazardAvoidancePoint(IFate liveFate, Vector3 destination, Vector3 playerPosition, Vector3 focusTargetPosition, CombatHazardSnapshot hazard, float desiredRange)
    {
        var rawPoint = hazard.Shape == CombatHazardShape.Circle
            ? this.ResolveCircularCombatHazardAvoidancePoint(liveFate, destination, playerPosition, focusTargetPosition, hazard, desiredRange)
            : this.ResolveLinearCombatHazardAvoidancePoint(liveFate, destination, playerPosition, focusTargetPosition, hazard, desiredRange);

        return this.IsPlayerWithinActiveFateBounds(rawPoint, liveFate, destination)
            ? this.ResolvePreferredCombatMobilityPoint(liveFate, destination, rawPoint)
            : this.ResolveCombatMobilityFloorPoint(rawPoint);
    }

    private Vector3 ResolveCircularCombatHazardAvoidancePoint(IFate liveFate, Vector3 destination, Vector3 playerPosition, Vector3 focusTargetPosition, CombatHazardSnapshot hazard, float desiredRange)
    {
        var playerPoint = ToWorldVector2(playerPosition);
        var centerPoint = ToWorldVector2(hazard.AnchorPosition);
        var sourceAxis = playerPoint - ToWorldVector2(hazard.SourcePosition);
        if (sourceAxis.LengthSquared() <= 0.01f)
        {
            sourceAxis = ToWorldVector2(focusTargetPosition) - centerPoint;
        }

        if (sourceAxis.LengthSquared() <= 0.01f)
        {
            sourceAxis = Vector2.UnitX;
        }

        sourceAxis = Vector2.Normalize(sourceAxis);
        var lateral = new Vector2(-sourceAxis.Y, sourceAxis.X);
        var radial = playerPoint - centerPoint;
        var directions = radial.LengthSquared() > 0.25f
            ? new[] { Vector2.Normalize(radial), lateral, -lateral, -sourceAxis }
            : new[] { lateral, -lateral, -sourceAxis, sourceAxis };
        var safeDistance = hazard.Radius + CombatHazardSafetyBuffer + 0.5f;
        var bestPoint = playerPosition;
        var bestScore = float.PositiveInfinity;

        var rawCandidates = directions.Select(direction => new Vector3(
            centerPoint.X + (direction.X * safeDistance),
            playerPosition.Y,
            centerPoint.Y + (direction.Y * safeDistance)));

        foreach (var candidate in this.ExpandCombatMobilityCandidatesToFateBounds(liveFate, destination, rawCandidates))
        {
            var score = this.ScoreCombatHazardCandidate(candidate, playerPosition, focusTargetPosition, desiredRange, hazard, liveFate, destination);
            if (score >= bestScore)
            {
                continue;
            }

            bestPoint = candidate;
            bestScore = score;
        }

        return bestPoint;
    }

    private Vector3 ResolveLinearCombatHazardAvoidancePoint(IFate liveFate, Vector3 destination, Vector3 playerPosition, Vector3 focusTargetPosition, CombatHazardSnapshot hazard, float desiredRange)
    {
        var playerPoint = ToWorldVector2(playerPosition);
        var start = ToWorldVector2(hazard.AnchorPosition);
        var end = start + (hazard.Direction * hazard.Length);
        var nearest = ClosestPointOnSegment(playerPoint, start, end);
        var perpendicular = new Vector2(-hazard.Direction.Y, hazard.Direction.X);
        var signedOffset = Vector2.Dot(playerPoint - nearest, perpendicular);
        var directions = signedOffset >= 0f
            ? new[] { perpendicular, -perpendicular }
            : new[] { -perpendicular, perpendicular };
        var safeDistance = hazard.Radius + CombatHazardSafetyBuffer + 0.5f;
        var candidates = new[]
        {
            new Vector3(nearest.X + (directions[0].X * safeDistance), playerPosition.Y, nearest.Y + (directions[0].Y * safeDistance)),
            new Vector3(nearest.X + (directions[1].X * safeDistance), playerPosition.Y, nearest.Y + (directions[1].Y * safeDistance)),
            new Vector3(start.X - (hazard.Direction.X * (CombatHazardSafetyBuffer + 1f)), playerPosition.Y, start.Y - (hazard.Direction.Y * (CombatHazardSafetyBuffer + 1f))),
        };
        var bestPoint = playerPosition;
        var bestScore = float.PositiveInfinity;

        foreach (var candidate in this.ExpandCombatMobilityCandidatesToFateBounds(liveFate, destination, candidates))
        {
            var score = this.ScoreCombatHazardCandidate(candidate, playerPosition, focusTargetPosition, desiredRange, hazard, liveFate, destination);
            if (score >= bestScore)
            {
                continue;
            }

            bestPoint = candidate;
            bestScore = score;
        }

        return bestPoint;
    }

    private float ScoreCombatHazardCandidate(Vector3 candidate, Vector3 playerPosition, Vector3 focusTargetPosition, float desiredRange, CombatHazardSnapshot hazard, IFate liveFate, Vector3 destination)
    {
        if (this.configuration.StandAndFightAfterRoundup)
        {
            var overlap = MathF.Max(0, this.GetCombatHazardOverlap(candidate, hazard));
            foreach (var other in this.activeCombatHazards) overlap = MathF.Max(overlap, this.GetCombatHazardOverlap(candidate, other));
            return CombatHoldPolicy.EscapeScore(overlap, Vector2.Distance(ToWorldVector2(candidate), ToWorldVector2(playerPosition)),
                MathF.Abs(Vector2.Distance(ToWorldVector2(candidate), ToWorldVector2(focusTargetPosition)) - desiredRange),
                this.GetCombatMobilityOutOfBoundsPenalty(candidate, liveFate, destination) > 0);
        }
        var overlapPenalty = MathF.Max(0f, this.GetCombatHazardOverlap(candidate, hazard)) * 100f;
        var desiredCombatDistance = Math.Clamp(desiredRange, NativeCombatService.NativeCombatMeleeRange, CombatMobilityMaximumDesiredRange);
        var focusPenalty = MathF.Abs(Vector2.Distance(ToWorldVector2(candidate), ToWorldVector2(focusTargetPosition)) - desiredCombatDistance);
        var movePenalty = Vector2.Distance(ToWorldVector2(candidate), ToWorldVector2(playerPosition)) * 0.1f;
        var boundsPenalty = this.GetCombatMobilityOutOfBoundsPenalty(candidate, liveFate, destination);
        return overlapPenalty + focusPenalty + movePenalty + boundsPenalty;
    }

    private static string BuildCombatMobilityDirective(CombatHazardSnapshot? hazard, bool spacingAvoidance, string targetName)
        => hazard is { } activeHazard
            ? $"Stepping out of {activeHazard.ActionLabel} from {activeHazard.SourceName}"
            : spacingAvoidance
                ? $"Making a little space around {targetName}"
                : $"Closing in on {targetName}";

    internal string BuildSharedCombatMobilityDetailSuffix(FateInteractionState interaction)
    {
        var hasDirective = !string.IsNullOrWhiteSpace(interaction.CombatMobilityDirective);
        var hasRadarSummary = !string.IsNullOrWhiteSpace(interaction.CombatRadarSummary);
        if (!hasDirective && !hasRadarSummary)
        {
            return string.Empty;
        }

        var suffix = string.Empty;
        if (hasDirective)
        {
            suffix += $" Positioning: {interaction.CombatMobilityDirective}.";
        }

        if (hasRadarSummary)
        {
            suffix += $" Radar: {interaction.CombatRadarSummary}.";
        }

        return suffix;
    }

    private static bool ShouldConsiderCombatHazard(Lumina.Excel.Sheets.Action action, IBattleChara source, IGameObject localPlayer, float effectRange, float width)
    {
        if (!CombatHoldPolicy.IsAreaAttack(action.CastType, action.TargetArea, action.AffectsPosition)) return false;
        if (effectRange < CombatHazardMinimumEffectRange && width < CombatHazardRectangleMinimumWidth)
        {
            return false;
        }

        if (action.TargetArea || action.AffectsPosition)
        {
            return true;
        }

        if (source.CastTargetObjectId == localPlayer.GameObjectId)
        {
            return effectRange >= CombatHazardMinimumEffectRange;
        }

        return effectRange >= CombatHazardMinimumEffectRange || width >= CombatHazardRectangleMinimumWidth;
    }

    private static bool HasMeaningfulCombatHazardLocation(Vector3 targetLocation)
        => float.IsFinite(targetLocation.X)
            && float.IsFinite(targetLocation.Y)
            && float.IsFinite(targetLocation.Z)
            && targetLocation.LengthSquared() > 0.25f;

    private static Vector2 ClosestPointOnSegment(Vector2 point, Vector2 start, Vector2 end)
    {
        var segment = end - start;
        var lengthSquared = segment.LengthSquared();
        if (lengthSquared <= 0.0001f)
        {
            return start;
        }

        var progress = Math.Clamp(Vector2.Dot(point - start, segment) / lengthSquared, 0f, 1f);
        return start + (segment * progress);
    }

    private static Vector2 ToWorldVector2(Vector3 position)
        => new(position.X, position.Z);

    private enum CombatHazardShape
    {
        Circle,
        Capsule,
    }

    private readonly record struct CombatHazardSnapshot(
        CombatHazardShape Shape,
        string SourceName,
        string ActionLabel,
        Vector3 SourcePosition,
        Vector3 AnchorPosition,
        Vector2 Direction,
        float Length,
        float Radius,
        float RemainingSeconds,
        ulong SourceId = 0,
        uint ActionId = 0,
        float CastElapsed = 0);

    // === NEW AVOIDANCE SYSTEM ===
    // These methods implement the redesigned predictive, multi-hazard-aware avoidance system

    private HazardField? hazardField;
    private SafeZoneCache? safeZoneCache;

    private const float AvoidancePositionTolerance = 1.5f; // Increased from implicit ~0.5f
    private DateTime lastAvoidanceMoveUtc = DateTime.MinValue;
    private const double AvoidanceMoveCooldownSeconds = 1.5d; // Minimum time between moves
    private const double HumanizedAvoidanceMinimumCommitSeconds = 0.65d;
    private const double HumanizedAvoidanceMaximumCommitSeconds = 1.45d;
    private const float HumanizedAvoidanceHardDangerThreshold = 95f;
    private readonly HumanizedAvoidanceState humanizedAvoidance = new();
    private HumanizedAvoidanceEngine? humanizedAvoidanceEngine;

    /// <summary>
    /// Finds the optimal safe position using the new hazard field system.
    /// Returns null if no safe position can be found.
    /// </summary>
    private Vector3? FindOptimalPosition(
        IFate liveFate,
        Vector3 destination,
        Vector3 playerPosition,
        Vector3 focusTargetPosition,
        IReadOnlyList<IBattleChara> nearbyTargets,
        float desiredRange,
        bool isMelee)
    {
        var useHumanizedAvoidance = this.configuration.EnableHumanizedCombatAvoidance;

        // Check cooldown to prevent jitter
        var timeSinceLastMove = (DateTime.UtcNow - this.lastAvoidanceMoveUtc).TotalSeconds;
        var moveCooldownSeconds = useHumanizedAvoidance
            ? this.ResolveHumanizedAvoidanceMoveCooldown(isMelee)
            : AvoidanceMoveCooldownSeconds;
        if (timeSinceLastMove < moveCooldownSeconds)
        {
            return null; // Still in cooldown, don't move
        }

        this.InitializeAvoidanceSystem();
        if (this.hazardField is null || this.safeZoneCache is null)
            return null;

        // Update cache invalidation
        this.safeZoneCache.Update(playerPosition);

        var predictionWindow = this.ResolveAvoidancePredictionWindow(isMelee, useHumanizedAvoidance);

        // Collect all hazards
        var hazards = this.hazardField.CollectHazards(playerPosition, nearbyTargets, predictionWindow);
        if (hazards.Count == 0)
        {
            this.humanizedAvoidance.Reset();
            return null; // No hazards to avoid
        }

        var currentDanger = this.hazardField.ComputeDangerAt(playerPosition, hazards);
        this.safeZoneCache.CacheDangerValue(playerPosition, currentDanger);
        if (currentDanger < this.ResolveCurrentPositionDangerTolerance(isMelee, useHumanizedAvoidance)
            && !hazards.Any(hazard => hazard.IsTargetingPlayer && hazard.TimeRemaining <= 0.9f))
        {
            // Current position is safe enough, don't move
            return null;
        }

        var candidates = this.BuildAvoidanceCandidates(playerPosition, focusTargetPosition, hazards, isMelee, useHumanizedAvoidance);

        if (candidates.Count == 0)
            return null;

        var bestCandidate = useHumanizedAvoidance
            ? this.SelectHumanizedAvoidanceCandidate(candidates, liveFate, destination, playerPosition, focusTargetPosition, desiredRange, hazards, isMelee, currentDanger)
            : this.SelectBestAvoidanceCandidate(candidates, liveFate, destination, playerPosition, focusTargetPosition, desiredRange, hazards);

        if (bestCandidate is null)
            return null;

        // Only move if the new position is significantly better (increased from 1.0f to 1.5f)
        if (Vector3.Distance(bestCandidate.Value.Position, playerPosition) < AvoidancePositionTolerance)
        {
            return null; // Too close to current position, not worth moving
        }

        // Record move time for cooldown
        this.lastAvoidanceMoveUtc = DateTime.UtcNow;

        // Cache the result
        this.safeZoneCache.CacheDangerValue(bestCandidate.Value.Position, bestCandidate.Value.DangerScore);

        var resolved = this.ResolvePreferredCombatMobilityPoint(liveFate, destination, bestCandidate.Value.Position);
        return FateRuntimePolicy.IsFinite(resolved)
            && this.hazardField.ComputeDangerAt(resolved, hazards) < MathF.Min(currentDanger, 40f)
            ? resolved : null;
    }

    private IReadOnlyList<AvoidanceCandidate> BuildAvoidanceCandidates(
        Vector3 playerPosition,
        Vector3 focusTargetPosition,
        IReadOnlyList<HazardSnapshot> hazards,
        bool isMelee,
        bool humanized)
    {
        var aggressiveness = this.configuration.AvoidanceAggressiveness;
        var minRadius = isMelee ? 2f : 5f;
        var maxRadius = isMelee ? 6f : 15f;
        var candidateCount = isMelee ? 8 : 12;
        if (humanized)
        {
            minRadius += isMelee ? 0.35f : 0.75f;
            maxRadius *= isMelee ? 0.92f : 0.88f;
            candidateCount += isMelee ? 4 : 6;
        }

        return this.hazardField?.FindSafeCandidates(
            playerPosition,
            focusTargetPosition,
            minRadius,
            maxRadius,
            candidateCount,
            hazards,
            aggressiveness,
            isMelee) ?? [];
    }

    private AvoidanceCandidate? SelectBestAvoidanceCandidate(
        IReadOnlyList<AvoidanceCandidate> candidates,
        IFate liveFate,
        Vector3 destination,
        Vector3 playerPosition,
        Vector3 focusTargetPosition,
        float desiredRange,
        IReadOnlyList<HazardSnapshot> hazards)
    {
        AvoidanceCandidate? bestCandidate = null;
        var bestScore = float.NegativeInfinity;

        foreach (var candidate in candidates)
        {
            if (!candidate.IsViable)
            {
                continue;
            }

            var score = this.ScoreAvoidanceCandidate(candidate, liveFate, destination, playerPosition, focusTargetPosition, desiredRange, hazards, humanized: false);
            if (score <= bestScore)
            {
                continue;
            }

            bestScore = score;
            bestCandidate = candidate;
        }

        return bestCandidate;
    }

    private AvoidanceCandidate? SelectHumanizedAvoidanceCandidate(
        IReadOnlyList<AvoidanceCandidate> candidates,
        IFate liveFate,
        Vector3 destination,
        Vector3 playerPosition,
        Vector3 focusTargetPosition,
        float desiredRange,
        IReadOnlyList<HazardSnapshot> hazards,
        bool isMelee,
        float currentDanger)
    {
        var now = DateTime.UtcNow;
        var fingerprint = BuildHumanizedAvoidanceFingerprint(hazards);
        if (!string.Equals(this.humanizedAvoidance.HazardFingerprint, fingerprint, StringComparison.Ordinal))
        {
            this.humanizedAvoidance.HazardFingerprint = fingerprint;
            this.humanizedAvoidance.FirstSeenUtc = now;
            this.humanizedAvoidance.ReactionDelaySeconds = this.RollHumanizedAvoidanceReactionDelay(hazards, isMelee, currentDanger);
            this.humanizedAvoidance.SideBias = Random.Shared.Next(0, 2) == 0 ? -1f : 1f;
            this.humanizedAvoidance.CommittedUntilUtc = DateTime.MinValue;
            this.humanizedAvoidance.CommittedPosition = Vector3.Zero;
        }

        var earliestHazard = hazards.Min(hazard => hazard.TimeRemaining);
        var reactionElapsed = (now - this.humanizedAvoidance.FirstSeenUtc).TotalSeconds;
        if (reactionElapsed < this.humanizedAvoidance.ReactionDelaySeconds
            && currentDanger < HumanizedAvoidanceHardDangerThreshold
            && earliestHazard > 0.35f)
        {
            return null;
        }

        if (now < this.humanizedAvoidance.CommittedUntilUtc
            && this.humanizedAvoidance.CommittedPosition != Vector3.Zero
            && Vector3.DistanceSquared(playerPosition, this.humanizedAvoidance.CommittedPosition) > AvoidancePositionTolerance * AvoidancePositionTolerance
            && this.hazardField?.ComputeDangerAt(this.humanizedAvoidance.CommittedPosition, hazards) < HumanizedAvoidanceHardDangerThreshold)
        {
            return new AvoidanceCandidate(
                this.humanizedAvoidance.CommittedPosition,
                this.hazardField.ComputeDangerAt(this.humanizedAvoidance.CommittedPosition, hazards),
                Vector3.Distance(this.humanizedAvoidance.CommittedPosition, focusTargetPosition),
                Vector3.Distance(this.humanizedAvoidance.CommittedPosition, playerPosition),
                this.GetCombatMobilityOutOfBoundsPenalty(this.humanizedAvoidance.CommittedPosition, liveFate, destination),
                1f);
        }

        var ranked = candidates
            .Where(candidate => candidate.IsViable)
            .Select(candidate => new
            {
                Candidate = candidate,
                Score = this.ScoreAvoidanceCandidate(candidate, liveFate, destination, playerPosition, focusTargetPosition, desiredRange, hazards, humanized: true),
            })
            .OrderByDescending(entry => entry.Score)
            .Take(4)
            .ToArray();

        if (ranked.Length == 0)
        {
            return null;
        }

        var selected = ranked.Length == 1 || earliestHazard < 0.55f || currentDanger >= HumanizedAvoidanceHardDangerThreshold
            ? ranked[0].Candidate
            : ranked[Math.Min(ranked.Length - 1, Random.Shared.Next(0, Math.Min(3, ranked.Length)))].Candidate;

        selected = this.ApplyHumanizedAvoidancePositionVariation(selected, playerPosition, focusTargetPosition, hazards);
        this.humanizedAvoidance.CommittedPosition = selected.Position;
        this.humanizedAvoidance.CommittedUntilUtc = now.AddSeconds(Random.Shared.NextSingle() * (HumanizedAvoidanceMaximumCommitSeconds - HumanizedAvoidanceMinimumCommitSeconds) + HumanizedAvoidanceMinimumCommitSeconds);
        this.humanizedAvoidance.LastDecisionUtc = now;
        return selected;
    }

    private AvoidanceCandidate ApplyHumanizedAvoidancePositionVariation(
        AvoidanceCandidate candidate,
        Vector3 playerPosition,
        Vector3 focusTargetPosition,
        IReadOnlyList<HazardSnapshot> hazards)
    {
        var toTarget = focusTargetPosition.ToVector2() - playerPosition.ToVector2();
        if (toTarget.LengthSquared() <= 0.01f)
        {
            return candidate;
        }

        toTarget = Vector2.Normalize(toTarget);
        var lateral = new Vector2(-toTarget.Y, toTarget.X) * this.humanizedAvoidance.SideBias;
        var forwardNudge = (Random.Shared.NextSingle() - 0.5f) * 0.55f;
        var lateralNudge = 0.35f + (Random.Shared.NextSingle() * 0.85f);
        var nudged = candidate.Position + new Vector3(
            (lateral.X * lateralNudge) + (toTarget.X * forwardNudge),
            0f,
            (lateral.Y * lateralNudge) + (toTarget.Y * forwardNudge));
        var danger = this.hazardField?.ComputeDangerAt(nudged, hazards) ?? candidate.DangerScore;
        if (danger > candidate.DangerScore + 12f)
        {
            return candidate;
        }

        return candidate with
        {
            Position = nudged,
            DangerScore = danger,
            DistanceToTarget = Vector3.Distance(nudged, focusTargetPosition),
            DistanceToCurrent = Vector3.Distance(nudged, playerPosition),
        };
    }

    private float ScoreAvoidanceCandidate(
        AvoidanceCandidate candidate,
        IFate liveFate,
        Vector3 destination,
        Vector3 playerPosition,
        Vector3 focusTargetPosition,
        float desiredRange,
        IReadOnlyList<HazardSnapshot> hazards,
        bool humanized)
    {
        var aggressiveness = this.configuration.AvoidanceAggressiveness;
        var score = this.hazardField?.ScoreCandidate(candidate, focusTargetPosition, desiredRange, hazards, aggressiveness) ?? candidate.TotalScore;
        var boundsPenalty = this.GetCombatMobilityOutOfBoundsPenalty(candidate.Position, liveFate, destination);
        score -= boundsPenalty;

        var distanceFromCurrent = Vector3.Distance(candidate.Position, playerPosition);
        score += distanceFromCurrent < 2.0f ? 50f : 0f;
        if (!humanized)
        {
            return score;
        }

        var toTarget = focusTargetPosition.ToVector2() - playerPosition.ToVector2();
        var toCandidate = candidate.Position.ToVector2() - playerPosition.ToVector2();
        if (toTarget.LengthSquared() > 0.01f && toCandidate.LengthSquared() > 0.01f)
        {
            var lateral = new Vector2(-toTarget.Y, toTarget.X) * this.humanizedAvoidance.SideBias;
            score += Vector2.Dot(Vector2.Normalize(toCandidate), Vector2.Normalize(lateral)) * 14f;
        }

        var comfortableMove = Math.Clamp(distanceFromCurrent, 2.5f, 7.5f);
        score -= MathF.Abs(distanceFromCurrent - comfortableMove) * 3.5f;
        score += (Random.Shared.NextSingle() - 0.5f) * 6f;
        return score;
    }

    private float ResolveAvoidancePredictionWindow(bool isMelee, bool humanized)
    {
        var baseWindow = MathF.Max(HazardField.GetPredictionWindow(isMelee), Math.Clamp(this.configuration.AvoidancePredictionSeconds, 0.5f, 5f));
        return humanized
            ? Math.Clamp(baseWindow * (isMelee ? 0.82f : 0.9f), 0.65f, 3.5f)
            : baseWindow;
    }

    private float ResolveCurrentPositionDangerTolerance(bool isMelee, bool humanized)
    {
        if (!humanized)
        {
            return 40f;
        }

        return this.configuration.AvoidanceAggressiveness switch
        {
            CombatAvoidanceAggressiveness.Conservative => isMelee ? 30f : 24f,
            CombatAvoidanceAggressiveness.Aggressive => isMelee ? 68f : 58f,
            _ => isMelee ? 52f : 42f,
        };
    }

    private double ResolveHumanizedAvoidanceMoveCooldown(bool isMelee)
        => isMelee
            ? 0.75d + (Random.Shared.NextDouble() * 0.25d)
            : 0.95d + (Random.Shared.NextDouble() * 0.35d);

    private double RollHumanizedAvoidanceReactionDelay(IReadOnlyList<HazardSnapshot> hazards, bool isMelee, float currentDanger)
    {
        var earliestHazard = hazards.Min(hazard => hazard.TimeRemaining);
        if (currentDanger >= HumanizedAvoidanceHardDangerThreshold || earliestHazard <= 0.55f)
        {
            return 0.04d + (Random.Shared.NextDouble() * 0.12d);
        }

        var baseDelay = isMelee ? 0.22d : 0.30d;
        var spread = isMelee ? 0.22d : 0.34d;
        if (this.configuration.AvoidanceAggressiveness == CombatAvoidanceAggressiveness.Conservative)
        {
            baseDelay *= 0.65d;
            spread *= 0.75d;
        }
        else if (this.configuration.AvoidanceAggressiveness == CombatAvoidanceAggressiveness.Aggressive)
        {
            baseDelay *= 1.25d;
            spread *= 1.2d;
        }

        return Math.Min(Math.Max(0.06d, earliestHazard - 0.45d), baseDelay + (Random.Shared.NextDouble() * spread));
    }

    private static string BuildHumanizedAvoidanceFingerprint(IReadOnlyList<HazardSnapshot> hazards)
        => string.Join(
            "|",
            hazards
                .OrderBy(hazard => hazard.SourceId)
                .ThenBy(hazard => hazard.ActionId)
                .Take(4)
                .Select(hazard => $"{hazard.SourceId}:{hazard.ActionId}:{hazard.Shape}:{MathF.Round(hazard.Radius)}"));

    /// <summary>
    /// Determines if the new avoidance system should be used.
    /// </summary>
    private bool ShouldUseNewAvoidanceSystem()
        => this.configuration.EnableCombatAvoidance
            && (this.configuration.UseNewAvoidanceSystem || this.configuration.EnableHumanizedCombatAvoidance);

    /// <summary>
    /// Initializes the hazard field and safe zone cache if needed.
    /// </summary>
    private void InitializeAvoidanceSystem()
    {
        if (this.hazardField is null)
        {
            this.hazardField = new HazardField(this.objectTable, this.clientState, this.condition);
        }

        if (this.safeZoneCache is null)
        {
            this.safeZoneCache = new SafeZoneCache(cellSize: 2.0f, entryLifetimeSeconds: 0.5f);
        }

        if (this.humanizedAvoidanceEngine is null)
        {
            this.humanizedAvoidanceEngine = new HumanizedAvoidanceEngine();
        }
    }

    /// <summary>
    /// Gets debug information about the current avoidance state.
    /// </summary>
    public string GetAvoidanceDebugInfo()
    {
        if (!this.ShouldUseNewAvoidanceSystem())
            return "New avoidance system disabled";

        if (this.safeZoneCache is null)
            return "Cache not initialized";

        var stats = this.safeZoneCache.GetStatistics();
        return stats.ToString();
    }

    private sealed class HumanizedAvoidanceState
    {
        public string HazardFingerprint { get; set; } = string.Empty;

        public DateTime FirstSeenUtc { get; set; } = DateTime.MinValue;

        public DateTime LastDecisionUtc { get; set; } = DateTime.MinValue;

        public DateTime CommittedUntilUtc { get; set; } = DateTime.MinValue;

        public Vector3 CommittedPosition { get; set; } = Vector3.Zero;

        public float SideBias { get; set; } = 1f;

        public double ReactionDelaySeconds { get; set; }

        public void Reset()
        {
            this.HazardFingerprint = string.Empty;
            this.FirstSeenUtc = DateTime.MinValue;
            this.LastDecisionUtc = DateTime.MinValue;
            this.CommittedUntilUtc = DateTime.MinValue;
            this.CommittedPosition = Vector3.Zero;
            this.SideBias = 1f;
            this.ReactionDelaySeconds = 0d;
        }
    }

    // === LEGACY METHODS (kept for backward compatibility) ===
}
