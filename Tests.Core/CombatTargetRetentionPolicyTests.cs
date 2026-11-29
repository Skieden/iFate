using iFate.Services;
using Xunit;

public sealed class CombatTargetRetentionPolicyTests
{
    [Fact] public void KeepsCurrentDespiteChangingPreferredCluster()
    {
        Assert.Equal(1UL, CombatTargetRetentionPolicy.Select(new ulong[] {1,2,3}, 1, 1, 3));
    }
    [Fact] public void RespectsManualSwitchToAnotherValidEnemy()
    {
        Assert.Equal(2UL, CombatTargetRetentionPolicy.Select(new ulong[] {1,2}, 2, 1, 1));
    }
    [Fact] public void RetainsLockDuringTemporaryTargetClear()
    {
        Assert.Equal(1UL, CombatTargetRetentionPolicy.Select(new ulong[] {1,2}, 0, 1, 2));
    }
    [Fact] public void ReacquiresWhenPreviousTargetIsNoLongerEligible()
    {
        Assert.Equal(2UL, CombatTargetRetentionPolicy.Select(new ulong[] {2,3}, 1, 1, 2));
        Assert.Equal(0UL, CombatTargetRetentionPolicy.Select(Array.Empty<ulong>(), 1, 1, 2));
    }
}
