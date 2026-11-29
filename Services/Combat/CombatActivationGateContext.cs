namespace iFate.Services.Combat;

internal readonly record struct CombatActivationGateContext(
    bool HasLiveFate,
    bool SelectedForEncounter,
    bool BackendAlreadyActive,
    bool AnotherBackendActive,
    bool DialogOpen,
    bool DialogOpenBypass,
    DateTime LastAttemptUtc,
    double RetrySeconds,
    bool AutoLevelSyncAtFates,
    bool LevelSyncCompleted,
    int LevelSyncAttempts,
    int LevelSyncMaxAttempts,
    bool PreferNpcInteraction,
    bool AutoInteractFateTargets,
    int WorldInteractionAttempts,
    int UiActionCount);
