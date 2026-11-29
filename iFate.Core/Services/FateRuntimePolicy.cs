using System.Numerics;

namespace iFate.Services;

public static class FateRuntimePolicy
{
    public static bool RefreshDue(DateTime lastRefresh, uint previousZone, uint previousInstance,
        uint zone, uint instance, DateTime now, TimeSpan interval)
        => lastRefresh == DateTime.MinValue || now < lastRefresh || previousZone != zone || previousInstance != instance || now - lastRefresh >= interval;

    public static bool CanTick(bool loggedIn, bool playerLoaded, bool hasPlayer, bool loading, bool dead)
        => loggedIn && playerLoaded && hasPlayer && !loading && !dead;

    public static bool ShouldReplaceCombatPath(bool owned, bool active, Vector3 previous, Vector3 next, bool urgent)
        => owned && active && IsFinite(next) && Vector3.DistanceSquared(previous, next) >= (urgent ? 1f : 9f);

    public static bool IsFinite(Vector3 value)
        => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    public static bool CanRouteToFate(long remaining, float progress, bool waitingForStart, bool canInteract)
        => progress < 100 && (remaining > 0 || waitingForStart && canInteract);
}

/// <summary>Keep a healthy boundary-return path; replan a moved destination or a genuinely stalled path.</summary>
public sealed class FateRecoveryPath
{
    private bool issued;
    private Vector3 destination;
    private Vector3 progressPosition;
    private DateTime progressUtc;

    public void Started(Vector3 target, Vector3 player, DateTime now)
    { this.issued = true; this.destination = target; this.progressPosition = player; this.progressUtc = now; }

    public bool ShouldContinue(bool pathActive, Vector3 target, Vector3 player, DateTime now)
    {
        if (!this.issued || !pathActive || !FateRuntimePolicy.IsFinite(target) || !FateRuntimePolicy.IsFinite(player)
            || Vector3.DistanceSquared(this.destination, target) > 4f) return false;
        if (Vector3.DistanceSquared(player, this.progressPosition) >= .25f)
        { this.progressPosition = player; this.progressUtc = now; }
        return now - this.progressUtc < TimeSpan.FromSeconds(5);
    }

    public void Reset() => this.issued = false;
}
