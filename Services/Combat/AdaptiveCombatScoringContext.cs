using iFate;

namespace iFate.Services.Combat;

internal sealed record AdaptiveCombatScoringContext(
    FateBehaviorType Behavior,
    uint TerritoryTypeRowId,
    uint JobId,
    string FateKey,
    bool LearnedSwarmPressure,
    bool LearnedRequireExistingCombat,
    bool LearnedOnlyAttackInCombat,
    string LearnedPosture,
    bool BossModAvailable,
    bool WrathComboAvailable,
    bool WrathComboJobReady,
    bool RotationSolverAvailable,
    bool RotationSolverHasEvidence,
    bool NativeAvailable,
    string NativeProfileLabel,
    bool BossModReady,
    bool WrathComboReady,
    bool RotationSolverReady,
    bool NativeReady,
    double StopOutcomeDeltaThreshold,
    int StopOutcomeConfidenceAdjustment);
