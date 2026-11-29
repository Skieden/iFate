using iFate;

namespace iFate.Services.Combat;

internal sealed class CombatConfiguredActivationPlannerService
{
    public CombatActivationDirective Plan(
        CombatEngineKind configuredEngine,
        bool suppressBossModForCurrentEncounter,
        bool force,
        bool holdBossModActivation,
        bool holdRotationSolverActivation)
        => configuredEngine switch
        {
            CombatEngineKind.AdaptiveHybrid => new(CombatActivationDirectiveKind.ActivateAdaptive, configuredEngine),
            CombatEngineKind.InternalTactical => new(CombatActivationDirectiveKind.ActivateAdaptive, configuredEngine),
            CombatEngineKind.WrathCombo => new(CombatActivationDirectiveKind.ActivateBackend, configuredEngine),
            CombatEngineKind.BossModReborn => suppressBossModForCurrentEncounter
                ? new(CombatActivationDirectiveKind.ActivateBossModFallback, configuredEngine)
                : force || !holdBossModActivation
                    ? new(CombatActivationDirectiveKind.ActivateBackend, configuredEngine)
                    : new(CombatActivationDirectiveKind.LearningHold, configuredEngine),
            CombatEngineKind.RotationSolverReborn => force || !holdRotationSolverActivation
                ? new(CombatActivationDirectiveKind.ActivateBackend, configuredEngine)
                : new(CombatActivationDirectiveKind.LearningHold, configuredEngine),
            _ => new(CombatActivationDirectiveKind.None, configuredEngine),
        };
}
