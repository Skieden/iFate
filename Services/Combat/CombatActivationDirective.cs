using iFate;

namespace iFate.Services.Combat;

internal readonly record struct CombatActivationDirective(
    CombatActivationDirectiveKind Kind,
    CombatEngineKind Engine);
