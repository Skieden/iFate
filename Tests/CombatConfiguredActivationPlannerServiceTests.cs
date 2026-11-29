using iFate;
using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class CombatConfiguredActivationPlannerServiceTests
{
    [Fact]
    public void InternalAlwaysDelegatesToFullRotationSelection()
    {
        var plan=new CombatConfiguredActivationPlannerService().Plan(CombatEngineKind.InternalTactical,false,false,false,false);
        Assert.Equal(CombatActivationDirectiveKind.ActivateAdaptive,plan.Kind);
    }

    [Fact]
    public void Plan_UsesBossModFallbackWhenEncounterSuppressesBossMod()
    {
        var service = new CombatConfiguredActivationPlannerService();

        var directive = service.Plan(
            CombatEngineKind.BossModReborn,
            suppressBossModForCurrentEncounter: true,
            force: false,
            holdBossModActivation: false,
            holdRotationSolverActivation: false);

        Assert.Equal(CombatActivationDirectiveKind.ActivateBossModFallback, directive.Kind);
        Assert.Equal(CombatEngineKind.BossModReborn, directive.Engine);
    }

    [Fact]
    public void Plan_HoldsBossModWhenLearningRequiresDelay()
    {
        var service = new CombatConfiguredActivationPlannerService();

        var directive = service.Plan(
            CombatEngineKind.BossModReborn,
            suppressBossModForCurrentEncounter: false,
            force: false,
            holdBossModActivation: true,
            holdRotationSolverActivation: false);

        Assert.Equal(CombatActivationDirectiveKind.LearningHold, directive.Kind);
        Assert.Equal(CombatEngineKind.BossModReborn, directive.Engine);
    }

    [Fact]
    public void Plan_ForceOverridesLeaseFreeHold()
    {
        var service = new CombatConfiguredActivationPlannerService();

        var directive = service.Plan(
            CombatEngineKind.RotationSolverReborn,
            suppressBossModForCurrentEncounter: false,
            force: true,
            holdBossModActivation: false,
            holdRotationSolverActivation: true);

        Assert.Equal(CombatActivationDirectiveKind.ActivateBackend, directive.Kind);
        Assert.Equal(CombatEngineKind.RotationSolverReborn, directive.Engine);
    }

    [Fact]
    public void Plan_ReturnsNoneForManualCombat()
    {
        var service = new CombatConfiguredActivationPlannerService();

        var directive = service.Plan(
            CombatEngineKind.Manual,
            suppressBossModForCurrentEncounter: false,
            force: false,
            holdBossModActivation: false,
            holdRotationSolverActivation: false);

        Assert.Equal(CombatActivationDirectiveKind.None, directive.Kind);
        Assert.Equal(CombatEngineKind.Manual, directive.Engine);
    }
}
