namespace iFate.Services.Combat;

internal sealed class CombatActivationGateService
{
    public CombatActivationGateResult Evaluate(
        CombatActivationGateContext context,
        CombatBackendPolicyService backendPolicy)
        => this.Evaluate(new CombatActivationGateRequest(
            HasLiveFate: context.HasLiveFate,
            SelectedForEncounter: context.SelectedForEncounter,
            BackendAlreadyActive: context.BackendAlreadyActive,
            AnotherBackendActive: context.AnotherBackendActive,
            DialogOpen: context.DialogOpen,
            DialogOpenBypass: context.DialogOpenBypass,
            WithinRetryWindow: backendPolicy.IsWithinRetryWindow(context.LastAttemptUtc, context.RetrySeconds),
            WaitingForLevelSync: backendPolicy.ShouldDelayForLevelSync(
                context.AutoLevelSyncAtFates,
                context.LevelSyncCompleted,
                context.LevelSyncAttempts,
                context.LevelSyncMaxAttempts),
            WaitingForNpcInteraction: backendPolicy.ShouldDelayForNpcInteraction(
                context.PreferNpcInteraction,
                context.AutoInteractFateTargets,
                context.WorldInteractionAttempts,
                context.UiActionCount)));

    public CombatActivationGateResult Evaluate(CombatActivationGateRequest request)
    {
        if (!request.HasLiveFate)
        {
            return new CombatActivationGateResult(false, CombatActivationBlockReason.MissingLiveFate);
        }

        if (!request.SelectedForEncounter)
        {
            return new CombatActivationGateResult(false, CombatActivationBlockReason.BackendNotSelected);
        }

        if (request.BackendAlreadyActive)
        {
            return new CombatActivationGateResult(false, CombatActivationBlockReason.BackendAlreadyActive);
        }

        if (request.AnotherBackendActive)
        {
            return new CombatActivationGateResult(false, CombatActivationBlockReason.AnotherBackendActive);
        }

        if (request.DialogOpen && !request.DialogOpenBypass)
        {
            return new CombatActivationGateResult(false, CombatActivationBlockReason.DialogOpen);
        }

        if (request.WithinRetryWindow)
        {
            return new CombatActivationGateResult(false, CombatActivationBlockReason.RetryWindow);
        }

        if (request.WaitingForLevelSync)
        {
            return new CombatActivationGateResult(false, CombatActivationBlockReason.WaitingForLevelSync);
        }

        if (request.WaitingForNpcInteraction)
        {
            return new CombatActivationGateResult(false, CombatActivationBlockReason.WaitingForNpcInteraction);
        }

        return CombatActivationGateResult.Ready;
    }
}
