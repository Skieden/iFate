using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;

namespace iFate.Services.Combat;

/// <summary>
/// Computes aggregate danger fields from multiple hazard sources and finds optimal safe positions.
/// </summary>
internal sealed class HazardField
{
    private readonly IObjectTable objectTable;
    private readonly IClientState clientState;
    private readonly ICondition condition;

    // Danger thresholds by aggressiveness
    private static readonly Dictionary<CombatAvoidanceAggressiveness, float> DangerThresholds = new()
    {
        [CombatAvoidanceAggressiveness.Conservative] = 25f,
        [CombatAvoidanceAggressiveness.Balanced] = 50f,
        [CombatAvoidanceAggressiveness.Aggressive] = 75f
    };

    // Prediction windows by job type (seconds)
    private const float MeleePredictionWindow = 1.0f;
    private const float RangedPredictionWindow = 2.5f;

    public HazardField(IObjectTable objectTable, IClientState clientState, ICondition condition)
    {
        this.objectTable = objectTable;
        this.clientState = clientState;
        this.condition = condition;
    }

    /// <summary>
    /// Computes the danger value at a specific world position.
    /// </summary>
    public float ComputeDangerAt(Vector3 position, IReadOnlyList<HazardSnapshot> hazards)
    {
        var totalDanger = 0f;
        foreach (var hazard in hazards)
        {
            if (hazard.IsExpired)
                continue;

            var distance = CalculateDistanceToHazard(position, hazard);
            var danger = CalculateDangerAtDistance(distance, hazard);
            totalDanger += danger;
        }
        return totalDanger;
    }

    /// <summary>
    /// Finds candidate safe positions in an arc around the center point.
    /// </summary>
    public IReadOnlyList<AvoidanceCandidate> FindSafeCandidates(
        Vector3 center,
        Vector3 targetPosition,
        float minRadius,
        float maxRadius,
        int count,
        IReadOnlyList<HazardSnapshot> hazards,
        CombatAvoidanceAggressiveness aggressiveness,
        bool isMelee)
    {
        var candidates = new List<AvoidanceCandidate>(count);
        var dangerThreshold = DangerThresholds[aggressiveness];
        var angleStep = MathF.PI * 2 / count;

        // Base angle towards target for melee, away for ranged
        var baseDirection = targetPosition - center;
        var baseAngle = MathF.Atan2(baseDirection.Z, baseDirection.X);

        for (var i = 0; i < count; i++)
        {
            var angle = baseAngle + (i * angleStep);
            var radius = minRadius + ((maxRadius - minRadius) * (i % 2 == 0 ? 0.5f : 1.0f));

            var candidatePos = new Vector3(
                center.X + MathF.Cos(angle) * radius,
                center.Y,
                center.Z + MathF.Sin(angle) * radius);

            var danger = ComputeDangerAt(candidatePos, hazards);
            var distToTarget = Vector3.Distance(candidatePos, targetPosition);
            var distToCurrent = Vector3.Distance(candidatePos, center);

            // Score calculation: lower is better
            var dangerScore = danger;
            var distanceScore = (distToTarget - maxRadius) * 2; // Penalty for being too far
            var movementPenalty = distToCurrent * 0.5f; // Slight preference for less movement

            var totalScore = dangerScore + distanceScore + movementPenalty;

            // Viable if danger is below threshold
            var isViable = danger < dangerThreshold;

            candidates.Add(new AvoidanceCandidate(
                candidatePos,
                dangerScore,
                distToTarget,
                distToCurrent,
                0f, // Bounds penalty computed later
                isViable ? 1000 - totalScore : -totalScore));
        }

        return candidates.OrderByDescending(c => c.TotalScore).ToList();
    }

    /// <summary>
    /// Scores a candidate position considering all factors.
    /// </summary>
    public float ScoreCandidate(
        AvoidanceCandidate candidate,
        Vector3 targetPosition,
        float desiredRange,
        IReadOnlyList<HazardSnapshot> hazards,
        CombatAvoidanceAggressiveness aggressiveness)
    {
        var dangerWeight = aggressiveness switch
        {
            CombatAvoidanceAggressiveness.Conservative => 3.0f,
            CombatAvoidanceAggressiveness.Balanced => 2.0f,
            CombatAvoidanceAggressiveness.Aggressive => 1.0f,
            _ => 2.0f
        };

        var rangeScore = Math.Abs(candidate.DistanceToTarget - desiredRange);
        var dangerScore = candidate.DangerScore * dangerWeight;
        var movementPenalty = candidate.DistanceToCurrent * 0.3f;

        return 1000 - (dangerScore + rangeScore + movementPenalty + candidate.BoundsPenalty);
    }

    /// <summary>
    /// Collects hazards from nearby battle characters.
    /// </summary>
    public IReadOnlyList<HazardSnapshot> CollectHazards(
        Vector3 playerPosition,
        IEnumerable<IBattleChara> nearbyTargets,
        float predictionWindow)
    {
        List<HazardSnapshot> hazards = [];
        var localPlayer = this.objectTable.LocalPlayer;
        var localPlayerId = localPlayer?.GameObjectId ?? 0;

        foreach (var target in nearbyTargets)
        {
            if (target.IsCasting && target.TotalCastTime > 0)
            {
                var castTimeRemaining = target.TotalCastTime - target.CurrentCastTime;
                if (castTimeRemaining <= predictionWindow)
                {
                    var hazard = CreateCastHazard(target, castTimeRemaining, localPlayerId);
                    if (hazard.HasValue)
                        hazards.Add(hazard.Value);
                }
            }

            // Known limitation: this hazard field currently models active casts only.
            // Ground effects and history-based cast prediction require action/map data that is not wired here yet.
        }

        return hazards;
    }

    /// <summary>
    /// Gets the prediction window based on job type.
    /// </summary>
    public static float GetPredictionWindow(bool isMelee)
        => isMelee ? MeleePredictionWindow : RangedPredictionWindow;

    private HazardSnapshot? CreateCastHazard(IBattleChara target, float timeRemaining, ulong localPlayerId)
    {
        var actionId = target.CastActionId;
        var isTargetingPlayer = target.CastTargetObjectId == localPlayerId;

        // Heuristic fallback until action data is available for exact telegraph shapes.
        var shape = GuessHazardShape(actionId);
        var radius = GuessHazardRadius(actionId);

        // Try to get cast target location
        Vector3? targetLocation = null;
        if (target.CastTargetObjectId != 0)
        {
            var castTarget = this.objectTable.SearchById(target.CastTargetObjectId);
            if (castTarget is not null)
            {
                targetLocation = castTarget.Position;
            }
        }

        return new HazardSnapshot(
            Shape: shape,
            Origin: target.Position,
            TargetLocation: targetLocation,
            Radius: radius,
            Length: shape == HazardShape.Line ? radius * 2 : null,
            Rotation: null, // Would need facing calculation
            DangerWeight: isTargetingPlayer ? 100f : 50f,
            TimeRemaining: timeRemaining,
            SourceId: (uint)target.GameObjectId,
            SourceName: target.Name.ToString(),
            ActionId: actionId,
            ActionLabel: $"Cast {actionId}",
            IsTargetingPlayer: isTargetingPlayer);
    }

    private static float CalculateDistanceToHazard(Vector3 position, HazardSnapshot hazard)
    {
        return hazard.Shape switch
        {
            HazardShape.Circle => Vector3.Distance(position, hazard.Origin) - hazard.Radius,
            HazardShape.Donut => Math.Abs(Vector3.Distance(position, hazard.Origin) - hazard.Radius),
            HazardShape.Cone => CalculateConeDistance(position, hazard),
            HazardShape.Line => CalculateLineDistance(position, hazard),
            _ => Vector3.Distance(position, hazard.Origin)
        };
    }

    private static float CalculateDangerAtDistance(float distance, HazardSnapshot hazard)
    {
        if (distance <= 0)
            return hazard.EffectiveDanger; // Inside hazard

        // Exponential falloff
        var falloff = MathF.Exp(-distance / hazard.Radius);
        return hazard.EffectiveDanger * falloff;
    }

    private static float CalculateConeDistance(Vector3 position, HazardSnapshot hazard)
    {
        // Heuristic fallback until cast rotation and cone angle data are available.
        var distToOrigin = Vector3.Distance(position, hazard.Origin);
        return distToOrigin - hazard.Radius;
    }

    private static float CalculateLineDistance(Vector3 position, HazardSnapshot hazard)
    {
        // Heuristic fallback until cast rotation and line width data are available.
        var distToOrigin = Vector3.Distance(position, hazard.Origin);
        return distToOrigin - hazard.Radius;
    }

    private static HazardShape GuessHazardShape(uint actionId)
    {
        // Heuristic fallback until action data is available for exact telegraph shapes.
        return actionId switch
        {
            > 10000 => HazardShape.Circle, // Most enemy casts are circles
            _ => HazardShape.Circle
        };
    }

    private static float GuessHazardRadius(uint actionId)
    {
        // Default radii by action ID ranges
        return actionId switch
        {
            < 1000 => 3f,
            < 5000 => 5f,
            < 10000 => 8f,
            _ => 6f
        };
    }
}
