namespace iFate.Services.Combat;

internal readonly record struct CombatBackendStartTimes(
    DateTime ActivatedUtc,
    DateTime LastLiveFateUtc);

internal sealed class CombatBackendStateApplyService
{
    public CombatBackendStartTimes CreateStartTimes(bool hasLiveFate)
    {
        var now = DateTime.UtcNow;
        return new CombatBackendStartTimes(now, hasLiveFate ? now : DateTime.MinValue);
    }

    public CombatBackendStartTimes CreateNativeStartTimes()
    {
        var now = DateTime.UtcNow;
        return new CombatBackendStartTimes(now, now);
    }
}
