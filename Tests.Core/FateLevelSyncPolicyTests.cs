using iFate.Services;
using Xunit;

public sealed class FateLevelSyncPolicyTests
{
    [Fact] public void OverLevelCharacterCannotStartCombatBeforeEffectiveLevelChanges()
        => Assert.False(FateLevelSyncPolicy.IsConfirmed(100, 96));
    [Fact] public void SyncedOrAlreadyEligibleLevelCanFight()
    {
        Assert.True(FateLevelSyncPolicy.IsConfirmed(96, 96));
        Assert.True(FateLevelSyncPolicy.IsConfirmed(90, 96));
    }
    [Fact] public void DroppedSyncAndUnloadedLevelAreNotTrusted()
    {
        Assert.True(FateLevelSyncPolicy.IsConfirmed(96, 96));
        Assert.False(FateLevelSyncPolicy.IsConfirmed(100, 96));
        Assert.False(FateLevelSyncPolicy.IsConfirmed(0, 96));
        Assert.False(FateLevelSyncPolicy.IsConfirmed(100, 0));
    }
}
