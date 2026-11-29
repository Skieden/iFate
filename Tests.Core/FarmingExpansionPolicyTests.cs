using iFate.Services;
using Xunit;

public sealed class FarmingExpansionPolicyTests
{
    [Theory]
    [InlineData(0, 99, 10000u, 10000u, 36u, 99, 0)]
    [InlineData(4, 99, 11000u, 10000u, 36u, 99, 27)]
    [InlineData(4, 99, 20000u, 10000u, 36u, 2, 2)]
    [InlineData(99, 99, 20000u, 10000u, 36u, 99, 0)]
    [InlineData(0, 99, 20000u, 10000u, 0u, 99, 0)]
    [InlineData(0, 999, uint.MaxValue, 0u, 1u, 999, 99)]
    public void PurchaseHonorsReserveStockPriceAndCapacity(int owned, int target, uint gil, uint reserve, uint price, int capacity, int expected)
        => Assert.Equal(expected, FarmingExpansionPolicy.GreensQuantity(owned, target, gil, reserve, price, capacity));

    [Fact] public void InstancesWrapWithoutRepeatingVisitedInstances()
    {
        Assert.Equal(1, FarmingExpansionPolicy.NextInstance(3, 3, new HashSet<int> { 3 }));
        Assert.Equal(2, FarmingExpansionPolicy.NextInstance(1, 3, new HashSet<int> { 1, 3 }));
        Assert.Equal(0, FarmingExpansionPolicy.NextInstance(1, 3, new HashSet<int> { 1, 2, 3 }));
        Assert.Equal(0, FarmingExpansionPolicy.NextInstance(0, 3, new HashSet<int>()));
        Assert.Equal(0, FarmingExpansionPolicy.NextInstance(1, 100, new HashSet<int>()));
    }
    private static FarmingReactionContext Context(float self = .5f, float? target = null, uint cast = 0, double elapsed = 0)
        => new(24, 123, self, target, cast, new HashSet<uint> { 48 }, elapsed);
    [Fact] public void DisabledAndWrongJobOrFateRulesCannotFire()
    {
        var rule = new FarmingReactionRule { Value = 60 };
        Assert.False(FarmingReactionPolicy.Matches(rule, Context()));
        rule.Enabled = true; rule.JobId = 19;
        Assert.False(FarmingReactionPolicy.Matches(rule, Context()));
        rule.JobId = 24; rule.FateId = 456;
        Assert.False(FarmingReactionPolicy.Matches(rule, Context()));
        rule.FateId = 123;
        Assert.True(FarmingReactionPolicy.Matches(rule, Context()));
    }
    [Fact] public void MissingTargetAndUnknownActionCannotMatch()
    {
        var rule = new FarmingReactionRule { Enabled = true, Condition = FarmingReactionCondition.TargetHpBelow, Value = 100 };
        Assert.False(FarmingReactionPolicy.Matches(rule, Context()));
        rule.Condition = FarmingReactionCondition.TargetCastingAction; rule.Value = 0;
        Assert.False(FarmingReactionPolicy.Matches(rule, Context()));
        rule.Value = 42;
        Assert.True(FarmingReactionPolicy.Matches(rule, Context(cast: 42)));
        Assert.False(FarmingReactionPolicy.Matches(rule, Context(cast: 43)));
    }
    [Fact] public void TimelineWindowNeverReplaysLateMechanics()
    {
        var rule = new FarmingReactionRule { Enabled = true, Condition = FarmingReactionCondition.FateElapsed, Value = 30 };
        Assert.False(FarmingReactionPolicy.Matches(rule, Context(elapsed: 29)));
        Assert.True(FarmingReactionPolicy.Matches(rule, Context(elapsed: 30)));
        Assert.True(FarmingReactionPolicy.Matches(rule, Context(elapsed: 34.9)));
        Assert.False(FarmingReactionPolicy.Matches(rule, Context(elapsed: 35)));
    }
    [Fact] public void StatusAndNonFiniteHpAreHandled()
    {
        var rule = new FarmingReactionRule { Enabled = true, Condition = FarmingReactionCondition.SelfHasStatus, Value = 48 };
        Assert.True(FarmingReactionPolicy.Matches(rule, Context()));
        rule.Value = 49; Assert.False(FarmingReactionPolicy.Matches(rule, Context()));
        rule.Condition = FarmingReactionCondition.SelfHpBelow; rule.Value = 100;
        Assert.False(FarmingReactionPolicy.Matches(rule, Context(self: float.NaN)));
    }
}
