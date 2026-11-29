namespace iFate.Services.Combat;

internal readonly record struct CombatActivationGateRequest(
    bool HasLiveFate,
    bool SelectedForEncounter,
    bool BackendAlreadyActive,
    bool AnotherBackendActive,
    bool DialogOpen,
    bool DialogOpenBypass,
    bool WithinRetryWindow,
    bool WaitingForLevelSync,
    bool WaitingForNpcInteraction);
