namespace iFate.Services.Combat;

internal enum CombatActivationDirectiveKind
{
    None = 0,
    ActivateAdaptive,
    ActivateBackend,
    ActivateBossModFallback,
    LearningHold,
}
