using iFate;
using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class CombatBackendPolicyServiceTests
{
    [Fact]
    public void ShouldUseBackend_AllowsConfiguredCombatBackends()
    {
        var service = new CombatBackendPolicyService();

        Assert.True(service.ShouldUseBackend(CombatEngineKind.BossModReborn, CombatBackendKind.BossModReborn, FateBehaviorType.BossCombat));
        Assert.True(service.ShouldUseBackend(CombatEngineKind.WrathCombo, CombatBackendKind.WrathCombo, FateBehaviorType.GenericCombat));
        Assert.True(service.ShouldUseBackend(CombatEngineKind.RotationSolverReborn, CombatBackendKind.RotationSolverReborn, FateBehaviorType.DefenseObjective));
        Assert.False(service.ShouldUseBackend(CombatEngineKind.InternalTactical, CombatBackendKind.InternalTactical, FateBehaviorType.GenericCombat));
        Assert.True(service.ShouldUseBackend(CombatEngineKind.InternalTactical, CombatBackendKind.RotationSolverReborn, FateBehaviorType.GenericCombat));
    }

    [Fact]
    public void ShouldUseBackend_RejectsUnsupportedBehavior()
    {
        var service = new CombatBackendPolicyService();

        Assert.False(service.ShouldUseBackend(CombatEngineKind.BossModReborn, CombatBackendKind.BossModReborn, FateBehaviorType.InteractionObjective));
        Assert.False(service.ShouldUseBackend(CombatEngineKind.InternalTactical, CombatBackendKind.InternalTactical, FateBehaviorType.CollectionObjective));
    }

    [Fact]
    public void ShouldMaintainBackend_AllowsBossModFallbackRetention()
    {
        var service = new CombatBackendPolicyService();

        Assert.False(service.ShouldMaintainBackend(CombatEngineKind.BossModReborn, CombatBackendKind.InternalTactical, suppressBossModForCurrentEncounter: true));
        Assert.True(service.ShouldMaintainBackend(CombatEngineKind.BossModReborn, CombatBackendKind.WrathCombo, suppressBossModForCurrentEncounter: true));
        Assert.True(service.ShouldMaintainBackend(CombatEngineKind.BossModReborn, CombatBackendKind.RotationSolverReborn, suppressBossModForCurrentEncounter: true));
        Assert.False(service.ShouldMaintainBackend(CombatEngineKind.BossModReborn, CombatBackendKind.BossModReborn, suppressBossModForCurrentEncounter: true));
    }

    [Fact]
    public void ShouldDelayForLevelSync_MatchesExistingCombatGate()
    {
        var service = new CombatBackendPolicyService();

        Assert.True(service.ShouldDelayForLevelSync(autoLevelSyncAtFates: true, levelSyncCompleted: false, levelSyncAttempts: 0, maxAttempts: 3));
        Assert.False(service.ShouldDelayForLevelSync(autoLevelSyncAtFates: true, levelSyncCompleted: true, levelSyncAttempts: 0, maxAttempts: 3));
        Assert.True(service.ShouldDelayForLevelSync(autoLevelSyncAtFates: true, levelSyncCompleted: false, levelSyncAttempts: 3, maxAttempts: 3));
    }

    [Fact]
    public void ShouldDelayForNpcInteraction_MatchesExistingCombatGate()
    {
        var service = new CombatBackendPolicyService();

        Assert.True(service.ShouldDelayForNpcInteraction(preferNpcInteraction: true, autoInteractFateTargets: true, worldInteractionAttempts: 0, uiActionCount: 0));
        Assert.False(service.ShouldDelayForNpcInteraction(preferNpcInteraction: false, autoInteractFateTargets: true, worldInteractionAttempts: 0, uiActionCount: 0));
        Assert.False(service.ShouldDelayForNpcInteraction(preferNpcInteraction: true, autoInteractFateTargets: true, worldInteractionAttempts: 1, uiActionCount: 0));
    }

    [Fact]
    public void IsWithinRetryWindow_UsesLastAttemptTime()
    {
        var service = new CombatBackendPolicyService();

        Assert.True(service.IsWithinRetryWindow(DateTime.UtcNow.AddSeconds(-0.25d), 1d));
        Assert.False(service.IsWithinRetryWindow(DateTime.UtcNow.AddSeconds(-2d), 1d));
        Assert.False(service.IsWithinRetryWindow(DateTime.MinValue, 1d));
    }
}
