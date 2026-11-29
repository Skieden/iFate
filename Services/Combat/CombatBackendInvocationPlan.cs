using iFate;

namespace iFate.Services.Combat;

internal readonly record struct CombatBackendInvocationPlan(
    CombatBackendInvocationKind Kind,
    CombatEngineKind Engine,
    bool AllowOverride);
