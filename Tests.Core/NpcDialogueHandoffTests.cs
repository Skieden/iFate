using iFate.Services;
using Xunit;

public sealed class NpcDialogueHandoffTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 17, 0, 0, DateTimeKind.Utc);
    [Fact] public void AcceptedStartKeepsDialogueOwnershipAcrossFateStartAndSyncTransition()
    {
        var handoff = new NpcDialogueHandoff();
        handoff.Begin(42, Now);
        Assert.Equal(NpcDialogueStep.Waiting, handoff.Observe(false, Now.AddSeconds(1)));
        Assert.Equal(NpcDialogueStep.Waiting, handoff.Observe(true, Now.AddSeconds(2)));
        Assert.Equal(NpcDialogueStep.Waiting, handoff.Observe(true, Now.AddSeconds(5)));
        Assert.True(handoff.Active);
        Assert.Equal(NpcDialogueStep.Waiting, handoff.Observe(false, Now.AddSeconds(6)));
        Assert.Equal(NpcDialogueStep.Complete, handoff.Observe(false, Now.AddSeconds(7)));
        handoff.Reset(); Assert.False(handoff.Active);
    }
    [Fact] public void OpeningWithoutDialogueAndStuckDialogueHaveBoundedDeadlines()
    {
        var handoff = new NpcDialogueHandoff(); handoff.Begin(42, Now);
        Assert.Equal(NpcDialogueStep.Complete, handoff.Observe(false, Now.AddSeconds(2.5)));
        handoff.Begin(42, Now);
        Assert.Equal(NpcDialogueStep.TimedOut, handoff.Observe(true, Now.AddSeconds(30)));
    }
    [Theory]
    [InlineData(42u, 42u, 0u, false, true)]
    [InlineData(42u, 0u, 42u, false, true)]
    [InlineData(42u, 0u, 0u, true, true)]
    [InlineData(42u, 41u, 40u, false, false)]
    [InlineData(0u, 0u, 0u, false, false)]
    public void NativeAndRememberedInteractionNpcsAreExcludedFromCombat(uint entity, uint starter, uint turnIn, bool remembered, bool expected)
        => Assert.Equal(expected, NpcDialogueHandoff.IsInteractionNpc(entity, starter, turnIn, remembered));
    [Fact] public void CompanionBetweenFatesAndWaitingAreIndependentContexts()
    {
        var settings = new ChocoboCompanionSettings { BetweenFates = true, WhileWaiting = false };
        Assert.True(CompanionMaintenancePolicy.Allows(settings, true, false, false, false, true));
        Assert.False(CompanionMaintenancePolicy.Allows(settings, true, false, false, false, false));
        Assert.True(CompanionMaintenancePolicy.Allows(settings, true, false, false, true, false));
        Assert.False(CompanionMaintenancePolicy.Allows(settings, true, true, false, true, false));
        Assert.False(CompanionMaintenancePolicy.Allows(settings, true, false, true, false, true));
    }
    [Fact] public void RememberedNpcSurvivesHandoffWithoutCrossingCharacterZoneOrFate()
    {
        var roles = new FateNpcRoleMemory(); roles.Remember(7, 817, 1453, 42);
        Assert.True(roles.Contains(7, 817, 1453, 42));
        Assert.False(roles.Contains(8, 817, 1453, 42));
        Assert.False(roles.Contains(7, 818, 1453, 42));
        Assert.False(roles.Contains(7, 817, 1454, 42));
        for (ulong i = 100; i < 356; ++i) roles.Remember(7, 817, 1453, i);
        Assert.False(roles.Contains(7, 817, 1453, 42));
    }
    [Fact] public void MissingCompanionSummonsAndResummonsAfterConfirmedExpiryWhenPermitted()
    {
        var controller = new ChocoboCompanionController(); var settings = new ChocoboCompanionSettings();
        Assert.True(controller.ShouldUse(settings, true, true, false, 0, 10, Now));
        controller.Requested(true, 0, Now);
        Assert.False(controller.ShouldUse(settings, true, true, true, 1800, 9, Now.AddSeconds(1)));
        Assert.NotEqual(default, controller.LastSuccess);
        Assert.True(controller.ShouldUse(settings, true, true, false, 0, 9, Now.AddSeconds(1801)));
        Assert.False(controller.ShouldUse(settings, true, false, false, 0, 9, Now.AddSeconds(1801)));
        Assert.False(controller.ShouldUse(settings, true, true, false, 0, 0, Now.AddSeconds(1801)));
    }
}
