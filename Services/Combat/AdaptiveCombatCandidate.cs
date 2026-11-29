using iFate;

namespace iFate.Services.Combat;

internal readonly record struct AdaptiveCombatCandidate(
    CombatEngineKind Engine,
    int Score,
    string Reason,
    bool Available,
    bool Ready);
