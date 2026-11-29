namespace iFate.Services.Combat;

internal enum CombatActivationBlockReason
{
    None = 0,
    MissingLiveFate,
    BackendNotSelected,
    BackendAlreadyActive,
    AnotherBackendActive,
    DialogOpen,
    RetryWindow,
    WaitingForLevelSync,
    WaitingForNpcInteraction,
}
