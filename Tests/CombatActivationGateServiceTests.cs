using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class CombatActivationGateServiceTests
{
    [Fact]
    public void Evaluate_ReturnsReadyWhenAllGatesAreClear()
    {
        var service = new CombatActivationGateService();

        var result = service.Evaluate(new CombatActivationGateRequest(
            HasLiveFate: true,
            SelectedForEncounter: true,
            BackendAlreadyActive: false,
            AnotherBackendActive: false,
            DialogOpen: false,
            DialogOpenBypass: false,
            WithinRetryWindow: false,
            WaitingForLevelSync: false,
            WaitingForNpcInteraction: false));

        Assert.True(result.CanActivate);
        Assert.Equal(CombatActivationBlockReason.None, result.BlockReason);
    }

    [Fact]
    public void Evaluate_PrioritizesMissingLiveFateFirst()
    {
        var service = new CombatActivationGateService();

        var result = service.Evaluate(new CombatActivationGateRequest(
            HasLiveFate: false,
            SelectedForEncounter: false,
            BackendAlreadyActive: true,
            AnotherBackendActive: true,
            DialogOpen: true,
            DialogOpenBypass: false,
            WithinRetryWindow: true,
            WaitingForLevelSync: true,
            WaitingForNpcInteraction: true));

        Assert.False(result.CanActivate);
        Assert.Equal(CombatActivationBlockReason.MissingLiveFate, result.BlockReason);
    }

    [Fact]
    public void Evaluate_PrioritizesAlreadyActiveBeforeAnotherBackend()
    {
        var service = new CombatActivationGateService();

        var result = service.Evaluate(new CombatActivationGateRequest(
            HasLiveFate: true,
            SelectedForEncounter: true,
            BackendAlreadyActive: true,
            AnotherBackendActive: true,
            DialogOpen: false,
            DialogOpenBypass: false,
            WithinRetryWindow: false,
            WaitingForLevelSync: false,
            WaitingForNpcInteraction: false));

        Assert.False(result.CanActivate);
        Assert.Equal(CombatActivationBlockReason.BackendAlreadyActive, result.BlockReason);
    }

    [Fact]
    public void Evaluate_PrioritizesDialogBeforeRetryAndSyncDelays()
    {
        var service = new CombatActivationGateService();

        var result = service.Evaluate(new CombatActivationGateRequest(
            HasLiveFate: true,
            SelectedForEncounter: true,
            BackendAlreadyActive: false,
            AnotherBackendActive: false,
            DialogOpen: true,
            DialogOpenBypass: false,
            WithinRetryWindow: true,
            WaitingForLevelSync: true,
            WaitingForNpcInteraction: true));

        Assert.False(result.CanActivate);
        Assert.Equal(CombatActivationBlockReason.DialogOpen, result.BlockReason);
    }

    [Fact]
    public void EvaluateContext_UsesBackendPolicyForDerivedGates()
    {
        var service = new CombatActivationGateService();
        var policy = new CombatBackendPolicyService();

        var result = service.Evaluate(
            new CombatActivationGateContext(
                HasLiveFate: true,
                SelectedForEncounter: true,
                BackendAlreadyActive: false,
                AnotherBackendActive: false,
                DialogOpen: false,
                DialogOpenBypass: false,
                LastAttemptUtc: DateTime.UtcNow.AddMilliseconds(-100),
                RetrySeconds: 1d,
                AutoLevelSyncAtFates: false,
                LevelSyncCompleted: true,
                LevelSyncAttempts: 0,
                LevelSyncMaxAttempts: 3,
                PreferNpcInteraction: false,
                AutoInteractFateTargets: true,
                WorldInteractionAttempts: 0,
                UiActionCount: 0),
            policy);

        Assert.False(result.CanActivate);
        Assert.Equal(CombatActivationBlockReason.RetryWindow, result.BlockReason);
    }

    [Fact]
    public void Evaluate_AllowsActivationWhenDialogOpenBypassIsSet()
    {
        var service = new CombatActivationGateService();

        var result = service.Evaluate(new CombatActivationGateRequest(
            HasLiveFate: true,
            SelectedForEncounter: true,
            BackendAlreadyActive: false,
            AnotherBackendActive: false,
            DialogOpen: true,
            DialogOpenBypass: true,
            WithinRetryWindow: false,
            WaitingForLevelSync: false,
            WaitingForNpcInteraction: false));

        Assert.True(result.CanActivate);
        Assert.Equal(CombatActivationBlockReason.None, result.BlockReason);
    }
}
