using iFate.Services;

namespace iFate.Services.Combat;

internal sealed class CombatBackendPolicyService
{
    public bool ShouldUseBackend(CombatEngineKind configuredEngine, CombatBackendKind backendKind, FateBehaviorType behavior, bool allowOverride = false)
    {
        if (backendKind == CombatBackendKind.InternalTactical) return false;
        if (!allowOverride && !IsBackendConfigured(configuredEngine, backendKind))
        {
            return false;
        }

        return behavior is FateBehaviorType.GenericCombat or FateBehaviorType.BossCombat or FateBehaviorType.DefenseObjective;
    }

    public bool ShouldMaintainBackend(
        CombatEngineKind configuredEngine,
        CombatBackendKind backendKind,
        bool suppressBossModForCurrentEncounter)
    {
        if (suppressBossModForCurrentEncounter && configuredEngine == CombatEngineKind.BossModReborn)
        {
            return backendKind is CombatBackendKind.RotationSolverReborn
                or CombatBackendKind.WrathCombo;
        }

        return IsBackendConfigured(configuredEngine, backendKind);
    }

    public bool IsBackendConfigured(CombatEngineKind configuredEngine, CombatBackendKind backendKind)
        => backendKind switch
        {
            CombatBackendKind.BossModReborn => configuredEngine is CombatEngineKind.BossModReborn or CombatEngineKind.AdaptiveHybrid or CombatEngineKind.InternalTactical,
            CombatBackendKind.WrathCombo => configuredEngine is CombatEngineKind.WrathCombo or CombatEngineKind.AdaptiveHybrid or CombatEngineKind.InternalTactical,
            CombatBackendKind.RotationSolverReborn => configuredEngine is CombatEngineKind.RotationSolverReborn or CombatEngineKind.AdaptiveHybrid or CombatEngineKind.InternalTactical,
            CombatBackendKind.InternalTactical => false,
            _ => false,
        };

    public bool IsWithinRetryWindow(DateTime lastAttemptUtc, double retrySeconds)
        => lastAttemptUtc != DateTime.MinValue
            && (DateTime.UtcNow - lastAttemptUtc).TotalSeconds < retrySeconds;

    public bool ShouldDelayForLevelSync(bool autoLevelSyncAtFates, bool levelSyncCompleted, int levelSyncAttempts, int maxAttempts)
        => autoLevelSyncAtFates
            && !levelSyncCompleted;

    public bool ShouldDelayForNpcInteraction(
        bool preferNpcInteraction,
        bool autoInteractFateTargets,
        int worldInteractionAttempts,
        int uiActionCount)
        => preferNpcInteraction
            && autoInteractFateTargets
            && worldInteractionAttempts == 0
            && uiActionCount == 0;
}
