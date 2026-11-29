using iFate.Services;
using Xunit;
public sealed class FateIdentitySyncRecoveryTests
{
    [Fact] public void SyncRequiresCorrectEncounterAndEffectiveLevel()
    {
        Assert.True(FateLevelSyncPolicy.IsConfirmed(100, 60, 60, 7, 7, 7));
        Assert.False(FateLevelSyncPolicy.IsConfirmed(100, 60, 60, 7, 7, 8));
        Assert.True(FateLevelSyncPolicy.IsConfirmed(100, 60, 60, 7, 8, 7));
        Assert.False(FateLevelSyncPolicy.IsConfirmed(100, 100, 60, 7, 7, 7));
        Assert.False(FateLevelSyncPolicy.IsConfirmed(100, 0, 60, 7, 7, 7));
    }
    [Fact] public void NaturallyEligiblePlayerNeedsNoSyncCommand()
    {
        Assert.True(FateLevelSyncPolicy.IsConfirmed(55, 55, 60, 7, 7, 0));
        Assert.True(FateLevelSyncPolicy.IsConfirmed(55, 55, 60, 7, 0, 0));
        Assert.False(FateLevelSyncPolicy.IsConfirmed(55, 55, 60, 0, 7, 0));
        Assert.False(FateLevelSyncPolicy.IsConfirmed(0, 55, 60, 7, 7, 0));
    }
    [Fact] public void SyncRetriesBackOffWithoutBypassingConfirmation()
    {
        Assert.Equal(new double[] {2,2,4,8,15,15}, Enumerable.Range(0,6).Select(FateLevelSyncPolicy.RetrySeconds));
    }
    [Fact] public void TargetMustBelongToFateOrPreviouslyVerifiedMobType()
    {
        Assert.True(FateTargetIdentityPolicy.Matches(7,7,false));
        Assert.False(FateTargetIdentityPolicy.Matches(8,7,true));
        Assert.False(FateTargetIdentityPolicy.Matches(0,7,false));
        Assert.True(FateTargetIdentityPolicy.Matches(0,7,true));
        Assert.False(FateTargetIdentityPolicy.Matches(0,0,true));
    }
    [Fact] public void PartyGetsThirtySecondRaiseWindowThenReturns()
    {
        Assert.Equal(FarmingReviveAction.Wait, FarmingRevivePolicy.Decide(true,1,10));
        Assert.Equal(FarmingReviveAction.AcceptRaise, FarmingRevivePolicy.Decide(true,2,10));
        Assert.Equal(FarmingReviveAction.AcceptRaise, FarmingRevivePolicy.Decide(true,29,10));
        Assert.Equal(FarmingReviveAction.ReturnHome, FarmingRevivePolicy.Decide(true,30,10));
    }
    [Fact] public void SoloReturnsWithThrottledRetriesAndTimeout()
    {
        Assert.Equal(FarmingReviveAction.Wait, FarmingRevivePolicy.Decide(false,1,10));
        Assert.Equal(FarmingReviveAction.ReturnHome, FarmingRevivePolicy.Decide(false,2,10));
        Assert.Equal(FarmingReviveAction.Wait, FarmingRevivePolicy.Decide(false,10,1));
        Assert.Equal(FarmingReviveAction.Timeout, FarmingRevivePolicy.Decide(false,120,10));
    }
}
