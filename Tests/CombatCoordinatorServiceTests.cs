using iFate;
using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class CombatCoordinatorServiceTests
{
    [Fact]
    public void GetActiveBackend_UsesSessionCoordinator()
    {
        var coordinator = CreateService();

        var activeBackend = coordinator.GetActiveBackend(new CombatSessionSnapshot(
            BossModActive: false,
            WrathComboActive: true,
            RotationSolverActive: false,
            NativeCombatActive: false));

        Assert.Equal(CombatBackendKind.WrathCombo, activeBackend);
    }

    [Fact]
    public void PlanConfiguredActivation_UsesPlannerRules()
    {
        var coordinator = CreateService();

        var directive = coordinator.PlanConfiguredActivation(
            CombatEngineKind.BossModReborn,
            suppressBossModForCurrentEncounter: true,
            force: false,
            holdBossModActivation: false,
            holdRotationSolverActivation: false);

        Assert.Equal(CombatActivationDirectiveKind.ActivateBossModFallback, directive.Kind);
    }

    [Fact]
    public void OrderAdaptiveCandidates_UsesAdaptiveOrdering()
    {
        var coordinator = CreateService();

        var ordered = coordinator.OrderAdaptiveCandidates(
        [
            new AdaptiveCombatCandidate(CombatEngineKind.BossModReborn, 10, "not ready", true, false),
            new AdaptiveCombatCandidate(CombatEngineKind.InternalTactical, 20, "ready", true, true),
        ]);

        Assert.Collection(
            ordered,
            candidate => Assert.Equal(CombatEngineKind.InternalTactical, candidate.Engine),
            candidate => Assert.Equal(CombatEngineKind.BossModReborn, candidate.Engine));
    }

    [Fact]
    public void BuildBackendInvocationPlan_MapsEnginesToBackendKinds()
    {
        var coordinator = CreateService();

        var plan = coordinator.BuildBackendInvocationPlan(CombatEngineKind.RotationSolverReborn, allowOverride: true);

        Assert.Equal(CombatBackendInvocationKind.RotationSolverReborn, plan.Kind);
        Assert.Equal(CombatEngineKind.RotationSolverReborn, plan.Engine);
        Assert.True(plan.AllowOverride);
    }

    [Fact]
    public void BuildBossModFallbackSequence_SkipsRotationWhenLearningHoldIsActive()
    {
        var coordinator = CreateService();

        var sequence = coordinator.BuildBossModFallbackSequence(holdRotationSolverActivation: true);

        Assert.Collection(
            sequence,
            step => Assert.Equal(CombatBackendInvocationKind.InternalTactical, step.Kind),
            step => Assert.Equal(CombatBackendInvocationKind.WrathCombo, step.Kind));
    }

    [Fact]
    public void BuildBossModFallbackSequence_IncludesRotationWhenAvailableToTry()
    {
        var coordinator = CreateService();

        var sequence = coordinator.BuildBossModFallbackSequence(holdRotationSolverActivation: false);

        Assert.Collection(
            sequence,
            step => Assert.Equal(CombatBackendInvocationKind.InternalTactical, step.Kind),
            step => Assert.Equal(CombatBackendInvocationKind.RotationSolverReborn, step.Kind),
            step => Assert.Equal(CombatBackendInvocationKind.WrathCombo, step.Kind));
    }

    [Fact]
    public void BuildConfiguredActivationExecutionPlan_UsesBackendSequenceForBossModFallback()
    {
        var coordinator = CreateService();

        var plan = coordinator.BuildConfiguredActivationExecutionPlan(
            CombatEngineKind.BossModReborn,
            suppressBossModForCurrentEncounter: true,
            force: false,
            holdBossModActivation: false,
            holdRotationSolverActivation: false);

        Assert.Equal(CombatConfiguredActivationExecutionKind.BackendSequence, plan.ExecutionKind);
        Assert.Collection(
            plan.BackendSequence,
            step => Assert.Equal(CombatBackendInvocationKind.InternalTactical, step.Kind),
            step => Assert.Equal(CombatBackendInvocationKind.RotationSolverReborn, step.Kind),
            step => Assert.Equal(CombatBackendInvocationKind.WrathCombo, step.Kind));
    }

    [Fact]
    public void BuildConfiguredActivationExecutionPlan_ReturnsLearningHoldName()
    {
        var coordinator = CreateService();

        var plan = coordinator.BuildConfiguredActivationExecutionPlan(
            CombatEngineKind.RotationSolverReborn,
            suppressBossModForCurrentEncounter: false,
            force: false,
            holdBossModActivation: false,
            holdRotationSolverActivation: true);

        Assert.Equal(CombatConfiguredActivationExecutionKind.LearningHold, plan.ExecutionKind);
        Assert.Equal("Rotation Solver Reborn", plan.LearningHoldEngineName);
    }

    [Fact]
    public void GetEngineDisplayName_ReturnsExpectedLabel()
    {
        var coordinator = CreateService();

        var label = coordinator.GetEngineDisplayName(CombatEngineKind.AdaptiveHybrid);

        Assert.Equal("iFate Adaptive", label);
    }

    [Fact]
    public void BuildSessionSnapshot_PreservesFlags()
    {
        var coordinator = CreateService();

        var snapshot = coordinator.BuildSessionSnapshot(
            bossModActive: true,
            wrathComboActive: false,
            rotationSolverActive: true,
            nativeCombatActive: false);

        Assert.True(snapshot.BossModActive);
        Assert.False(snapshot.WrathComboActive);
        Assert.True(snapshot.RotationSolverActive);
        Assert.False(snapshot.NativeCombatActive);
    }

    [Fact]
    public void RouteActiveBackend_InvokesMatchingCallback()
    {
        var coordinator = CreateService();
        var calls = new List<string>();

        coordinator.RouteActiveBackend(
            new CombatSessionSnapshot(
                BossModActive: false,
                WrathComboActive: false,
                RotationSolverActive: true,
                NativeCombatActive: false),
            onRotationSolver: () => calls.Add("rotation"),
            onWrathCombo: () => calls.Add("wrath"),
            onBossMod: () => calls.Add("boss"),
            onInternal: () => calls.Add("internal"),
            onNone: () => calls.Add("none"));

        Assert.Collection(calls, call => Assert.Equal("rotation", call));
    }

    private static CombatCoordinatorService CreateService()
        => new(
            new CombatSessionCoordinator(),
            new CombatConfiguredActivationPlannerService(),
            new AdaptiveCombatSelectionService());
}