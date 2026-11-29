namespace iFate.Services.Combat;

internal sealed class CombatActivationExecutionService
{
    public bool ExecuteBackendInvocation(
        CombatBackendInvocationPlan plan,
        CombatBackendActivationAdapter adapter)
        => plan.Kind switch
        {
            CombatBackendInvocationKind.BossMod => adapter.ActivateBossMod(plan),
            CombatBackendInvocationKind.WrathCombo => adapter.ActivateWrathCombo(plan),
            CombatBackendInvocationKind.RotationSolverReborn => adapter.ActivateRotationSolverReborn(plan),
            CombatBackendInvocationKind.InternalTactical => adapter.ActivateInternalTactical(plan),
            _ => false,
        };

    public bool ExecuteConfiguredActivationPlan(
        CombatConfiguredActivationPlan plan,
        Func<bool> activateAdaptive,
        Func<IReadOnlyList<CombatBackendInvocationPlan>, bool> activateBackendSequence,
        Func<string?, bool> handleLearningHold)
        => plan.ExecutionKind switch
        {
            CombatConfiguredActivationExecutionKind.Adaptive => activateAdaptive(),
            CombatConfiguredActivationExecutionKind.BackendSequence => activateBackendSequence(plan.BackendSequence),
            CombatConfiguredActivationExecutionKind.LearningHold => handleLearningHold(plan.LearningHoldEngineName),
            _ => false,
        };

    public bool ExecuteBackendSequence(
        IReadOnlyList<CombatBackendInvocationPlan> sequence,
        Func<CombatBackendInvocationPlan, bool> tryActivateBackend,
        Action<CombatBackendInvocationPlan>? onFallbackActivated = null)
    {
        foreach (var plan in sequence)
        {
            if (!tryActivateBackend(plan))
            {
                continue;
            }

            if (sequence.Count > 1)
            {
                onFallbackActivated?.Invoke(plan);
            }

            return true;
        }

        return false;
    }
}
