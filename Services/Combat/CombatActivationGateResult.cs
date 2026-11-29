namespace iFate.Services.Combat;

internal readonly record struct CombatActivationGateResult(bool CanActivate, CombatActivationBlockReason BlockReason)
{
    public static CombatActivationGateResult Ready
        => new(true, CombatActivationBlockReason.None);
}
