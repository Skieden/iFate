namespace iFate.Services.Combat;

internal sealed record CombatBackendActivationAdapter(
    Func<CombatBackendInvocationPlan, bool> ActivateBossMod,
    Func<CombatBackendInvocationPlan, bool> ActivateWrathCombo,
    Func<CombatBackendInvocationPlan, bool> ActivateRotationSolverReborn,
    Func<CombatBackendInvocationPlan, bool> ActivateInternalTactical);
