using System.Numerics;

namespace iFate.Services;

public static class CombatHoldPolicy
{
    public static bool ShouldStartMonkPull(uint job, bool inCombat, bool dialogOpen, bool casting, bool selectedTarget)
        => (job is 2 or 20) && !inCombat && !dialogOpen && !casting && selectedTarget;

    public static bool ShouldGather(int engaged, int targetCount) => engaged < Math.Clamp(targetCount, 1, 20);

    public static bool HoldPosition(float distance, float actionRange, float hitbox, bool alreadyHolding)
        => float.IsFinite(distance) && distance <= Math.Max(1f, actionRange + Math.Max(0, hitbox) - (alreadyHolding ? 0 : .5f));

    public static bool IsAreaAttack(byte castType, bool groundTargeted, bool affectsPosition)
        => castType > 1 || groundTargeted || affectsPosition;

    public static float EscapeScore(float overlap, float travel, float rangeError, bool outsideFate)
        => outsideFate ? float.PositiveInfinity : (overlap > 0 ? 10000 + overlap * 100 : 0) + travel * 3 + rangeError * .15f;
}
