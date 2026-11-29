using iFate;

namespace iFate.Services.Combat;

internal sealed record CombatConfiguredActivationPlan(
    CombatConfiguredActivationExecutionKind ExecutionKind,
    CombatEngineKind ConfiguredEngine,
    string? LearningHoldEngineName,
    IReadOnlyList<CombatBackendInvocationPlan> BackendSequence)
{
    public static CombatConfiguredActivationPlan None(CombatEngineKind configuredEngine)
        => new(CombatConfiguredActivationExecutionKind.None, configuredEngine, null, Array.Empty<CombatBackendInvocationPlan>());
}
