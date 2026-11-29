using iFate;
using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class CombatActivationExecutionServiceTests
{
    [Fact]
    public void ExecuteConfiguredActivationPlan_UsesBackendSequenceHandler()
    {
        var service = new CombatActivationExecutionService();
        var called = false;
        var plan = new CombatConfiguredActivationPlan(
            CombatConfiguredActivationExecutionKind.BackendSequence,
            CombatEngineKind.BossModReborn,
            LearningHoldEngineName: null,
            BackendSequence:
            [
                new CombatBackendInvocationPlan(CombatBackendInvocationKind.InternalTactical, CombatEngineKind.InternalTactical, true),
            ]);

        var result = service.ExecuteConfiguredActivationPlan(
            plan,
            activateAdaptive: () => false,
            activateBackendSequence: _ =>
            {
                called = true;
                return true;
            },
            handleLearningHold: _ => false);

        Assert.True(result);
        Assert.True(called);
    }

    [Fact]
    public void ExecuteBackendInvocation_UsesMatchingAdapterAction()
    {
        var service = new CombatActivationExecutionService();
        var called = string.Empty;
        var adapter = new CombatBackendActivationAdapter(
            ActivateBossMod: _ =>
            {
                called = "boss";
                return false;
            },
            ActivateWrathCombo: _ =>
            {
                called = "wrath";
                return true;
            },
            ActivateRotationSolverReborn: _ =>
            {
                called = "rotation";
                return false;
            },
            ActivateInternalTactical: _ =>
            {
                called = "internal";
                return false;
            });

        var result = service.ExecuteBackendInvocation(
            new CombatBackendInvocationPlan(CombatBackendInvocationKind.WrathCombo, CombatEngineKind.WrathCombo, true),
            adapter);

        Assert.True(result);
        Assert.Equal("wrath", called);
    }

    [Fact]
    public void ExecuteBackendSequence_ReportsFallbackActivationForMultiStepSequence()
    {
        var service = new CombatActivationExecutionService();
        var fallbackKind = CombatBackendInvocationKind.None;
        var sequence = new List<CombatBackendInvocationPlan>
        {
            new(CombatBackendInvocationKind.InternalTactical, CombatEngineKind.InternalTactical, true),
            new(CombatBackendInvocationKind.WrathCombo, CombatEngineKind.WrathCombo, true),
        };

        var result = service.ExecuteBackendSequence(
            sequence,
            tryActivateBackend: plan => plan.Kind == CombatBackendInvocationKind.WrathCombo,
            onFallbackActivated: plan => fallbackKind = plan.Kind);

        Assert.True(result);
        Assert.Equal(CombatBackendInvocationKind.WrathCombo, fallbackKind);
    }
}
