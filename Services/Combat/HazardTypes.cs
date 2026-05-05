using System.Numerics;

namespace iFate.Services.Combat;

/// <summary>
/// Defines the aggressiveness level for combat avoidance behavior.
/// </summary>
public enum CombatAvoidanceAggressiveness
{
    /// <summary>
    /// Conservative: Prioritize safety over uptime. Move early and far from hazards.
    /// </summary>
    Conservative,

    /// <summary>
    /// Balanced: Default behavior. Moderate prediction and safe distance.
    /// </summary>
    Balanced,

    /// <summary>
    /// Aggressive: Prioritize uptime over safety. Late dodges, minimal movement.
    /// </summary>
    Aggressive
}

/// <summary>
/// Shape types for hazard zones.
/// </summary>
public enum HazardShape
{
    Circle,
    Cone,
    Line,
    Donut
}

/// <summary>
/// Represents a detected combat hazard (cast, ground effect, etc.).
/// </summary>
public readonly record struct HazardSnapshot(
    HazardShape Shape,
    Vector3 Origin,
    Vector3? TargetLocation,
    float Radius,
    float? Length,
    float? Rotation,
    float DangerWeight,
    float TimeRemaining,
    uint SourceId,
    string SourceName,
    uint ActionId,
    string ActionLabel,
    bool IsTargetingPlayer)
{
    public bool IsExpired => TimeRemaining <= 0;

    public float EffectiveDanger => IsExpired ? 0 : DangerWeight * Math.Max(0.1f, 1.0f - (TimeRemaining / 5.0f));
}

/// <summary>
/// A point in the hazard field with aggregated danger value.
/// </summary>
public readonly record struct HazardFieldPoint(
    Vector3 Position,
    float DangerValue,
    HazardSnapshot PrimaryHazard)
{
    public bool IsSafe(float threshold) => DangerValue < threshold;
}

/// <summary>
/// Scored candidate position for avoidance.
/// </summary>
public readonly record struct AvoidanceCandidate(
    Vector3 Position,
    float DangerScore,
    float DistanceToTarget,
    float DistanceToCurrent,
    float BoundsPenalty,
    float TotalScore)
{
    public bool IsViable => TotalScore > 0 && DangerScore < 100;
}

/// <summary>
/// Cache entry for safe zone positions.
/// </summary>
internal sealed class SafeZoneCacheEntry
{
    public Vector3 Position { get; init; }
    public float DangerValue { get; init; }
    public DateTime ComputedAt { get; init; }
    public bool IsValid => (DateTime.UtcNow - ComputedAt).TotalSeconds < 0.5;
}

/// <summary>
/// Interface for hazard sources (casts, ground effects, etc.).
/// </summary>
public interface IHazardSource
{
    bool TryGetHazard(out HazardSnapshot hazard);
    bool IsActive { get; }
}
