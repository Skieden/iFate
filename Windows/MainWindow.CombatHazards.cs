using System.Numerics;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Types;
using CharacterStruct = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using iFate.Services;
using iFate.Services.Combat;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const float CombatHazardMinimumEffectRange = 3f;
    private const float CombatHazardRectangleMinimumWidth = 3f;
    private const float CombatHazardSafetyBuffer = 1.25f;
    private const float CombatHazardMaximumLeadSeconds = 3.5f;
    private const float CombatHazardMinimumCommitRatio = 0.18f;

    private CombatHazardSnapshot? ResolveSharedCombatHazard(IGameObject localPlayer, IReadOnlyList<IBattleChara> nearbyTargets)
    {
        CombatHazardSnapshot? best = null;
        var bestScore = float.NegativeInfinity;

        foreach (var candidate in nearbyTargets)
        {
            var hazard = this.TryBuildCombatHazardSnapshot(candidate, localPlayer);
            if (hazard is not { } resolved)
            {
                continue;
            }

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

        if (this.TryResolveRectangularCombatHazard(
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
            return lineHazard;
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
            return circleHazard;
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
        if (width < CombatHazardRectangleMinimumWidth)
        {
            return false;
        }

        if (targetObject is null && !hasTargetLocation)
        {
            return false;
        }

        var sourcePoint = ToWorldVector2(source.Position);
        var aimPoint = ToWorldVector2(targetObject?.Position ?? targetLocation);
        var aimVector = aimPoint - sourcePoint;
        var aimDistance = aimVector.Length();
        if (aimDistance < MathF.Max(6f, width * 1.5f))
        {
            return false;
        }

        var length = MathF.Max(effectRange, aimDistance);
        if (length < width * 1.5f)
        {
            return false;
        }

        hazard = new CombatHazardSnapshot(
            CombatHazardShape.Capsule,
            sourceName,
            actionLabel,
            source.Position,
            source.Position,
            Vector2.Normalize(aimVector),
            length,
            MathF.Max(1.5f, width),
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
            radius += MathF.Min(3f, source.HitboxRadius);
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

        return effectRange >= 6f;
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
        float RemainingSeconds);

    // === NEW AVOIDANCE SYSTEM ===
    // These methods implement the redesigned predictive, multi-hazard-aware avoidance system

    private HazardField? hazardField;
    private SafeZoneCache? safeZoneCache;

    private const float AvoidancePositionTolerance = 1.5f; // Increased from implicit ~0.5f
    private DateTime lastAvoidanceMoveUtc = DateTime.MinValue;
    private const double AvoidanceMoveCooldownSeconds = 1.5d; // Minimum time between moves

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
        // Check cooldown to prevent jitter
        var timeSinceLastMove = (DateTime.UtcNow - this.lastAvoidanceMoveUtc).TotalSeconds;
        if (timeSinceLastMove < AvoidanceMoveCooldownSeconds)
        {
            return null; // Still in cooldown, don't move
        }

        this.InitializeAvoidanceSystem();
        if (this.hazardField == null || this.safeZoneCache == null)
            return null;

        // Update cache invalidation
        this.safeZoneCache.Update(playerPosition);

        // Get prediction window based on job
        var predictionWindow = HazardField.GetPredictionWindow(isMelee);

        // Collect all hazards
        var hazards = this.hazardField.CollectHazards(playerPosition, nearbyTargets, predictionWindow);
        if (hazards.Count == 0)
            return null; // No hazards to avoid

        // Check if current position is safe enough (increased threshold from 25f to 40f)
        if (this.safeZoneCache.TryGetDangerValue(playerPosition, out var currentDanger) && currentDanger < 40f)
        {
            // Current position is safe enough, don't move
            return null;
        }

        // Find safe candidates
        var aggressiveness = this.configuration.AvoidanceAggressiveness;
        var minRadius = isMelee ? 2f : 5f;
        var maxRadius = isMelee ? 6f : 15f;
        var candidateCount = isMelee ? 8 : 12;

        var candidates = this.hazardField.FindSafeCandidates(
            playerPosition,
            focusTargetPosition,
            minRadius,
            maxRadius,
            candidateCount,
            hazards,
            aggressiveness,
            isMelee);

        if (candidates.Count == 0)
            return null;

        // Score and select best candidate
        AvoidanceCandidate? bestCandidate = null;
        var bestScore = float.NegativeInfinity;

        foreach (var candidate in candidates)
        {
            if (!candidate.IsViable)
                continue;

            var score = this.hazardField.ScoreCandidate(
                candidate,
                focusTargetPosition,
                desiredRange,
                hazards,
                aggressiveness);

            // Add bounds penalty
            var boundsPenalty = this.GetCombatMobilityOutOfBoundsPenalty(candidate.Position, liveFate, destination);
            score -= boundsPenalty;

            // Hysteresis: prefer positions closer to current position to reduce jitter
            var distanceFromCurrent = Vector3.Distance(candidate.Position, playerPosition);
            var hysteresisBonus = distanceFromCurrent < 2.0f ? 50f : 0f; // Bonus for staying close
            score += hysteresisBonus;

            if (score > bestScore)
            {
                bestScore = score;
                bestCandidate = candidate;
            }
        }

        if (bestCandidate == null)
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

        return this.ResolvePreferredCombatMobilityPoint(liveFate, destination, bestCandidate.Value.Position);
    }

    /// <summary>
    /// Determines if the new avoidance system should be used.
    /// </summary>
    private bool ShouldUseNewAvoidanceSystem()
        => this.configuration.UseNewAvoidanceSystem && this.configuration.EnableCombatAvoidance;

    /// <summary>
    /// Initializes the hazard field and safe zone cache if needed.
    /// </summary>
    private void InitializeAvoidanceSystem()
    {
        if (this.hazardField == null)
        {
            this.hazardField = new HazardField(this.objectTable, this.clientState, this.condition);
        }

        if (this.safeZoneCache == null)
        {
            this.safeZoneCache = new SafeZoneCache(cellSize: 2.0f, entryLifetimeSeconds: 0.5f);
        }
    }

    /// <summary>
    /// Gets debug information about the current avoidance state.
    /// </summary>
    public string GetAvoidanceDebugInfo()
    {
        if (!this.ShouldUseNewAvoidanceSystem())
            return "New avoidance system disabled";

        if (this.safeZoneCache == null)
            return "Cache not initialized";

        var stats = this.safeZoneCache.GetStatistics();
        return stats.ToString();
    }

    // === LEGACY METHODS (kept for backward compatibility) ===
}
