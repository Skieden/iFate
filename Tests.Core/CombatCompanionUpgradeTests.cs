using iFate.Services;
using Xunit;

public sealed class CombatCompanionUpgradeTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
    [Fact] public void RetaliationRetainsAttackerUntilDeathThenMovesToNextAttacker()
    {
        var controller = new RetaliationController();
        Assert.Equal(2ul, controller.Select([1, 2, 3], [2], 1));
        Assert.Equal(2ul, controller.Select([1, 2, 3], [3], 2));
        Assert.Equal(3ul, controller.Select([1, 3], [], 2));
        Assert.Equal(0ul, controller.Select([1], [], 3));
    }
    [Theory]
    [InlineData(1)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(12)] [InlineData(50)]
    public void GatheringHasNoCountCap(int count)
    {
        var controller = new TankGatheringController();
        var enemies = Enumerable.Range(1, count).Select(i => new GatheringEnemy((ulong)i, i < count, i)).ToArray();
        Assert.Equal((ulong)count, controller.Observe(enemies, true, false, 1, .3f, .7f, Now));
        Assert.Equal(count, controller.Total);
        Assert.Equal(count - 1, controller.Engaged);
    }
    [Fact] public void GatheringHandlesNewWaveDeathAndEnmityLoss()
    {
        var c = new TankGatheringController();
        Assert.Equal(1ul, c.Observe([new(1, false, 10)], true, false, 1, .3f, .7f, Now));
        Assert.Equal(0ul, c.Observe([new(1, true, 10)], true, false, 1, .3f, .7f, Now));
        Assert.Equal(0ul, c.Observe([new(1, true, 10), new(2, false, 20)], true, false, 1, .3f, .7f, Now));
        Assert.Equal(TankPullPhase.Burning, c.Phase);
        Assert.Equal(0ul, c.Observe([new(1, false, 10)], true, false, 1, .3f, .7f, Now));
        Assert.Equal(2ul, c.Observe([new(2, false, 20)], true, false, 1, .3f, .7f, Now));
    }
    [Fact] public void GatheringExcludesUnreachableAndSuspendsForSurvivalAndBosses()
    {
        var c = new TankGatheringController(); GatheringEnemy[] enemies = [new(1, false, 10), new(2, false, 15)];
        c.Failed(1, Now);
        Assert.Equal(2ul, c.Observe(enemies, true, false, 1, .3f, .7f, Now));
        Assert.Equal(0ul, c.Observe(enemies, true, false, .2f, .3f, .7f, Now));
        Assert.Equal(0ul, c.Observe(enemies, true, false, .5f, .3f, .7f, Now));
        Assert.Equal(2ul, c.Observe(enemies, true, false, .8f, .3f, .7f, Now));
        Assert.Equal(0ul, c.Observe(enemies, true, true, 1, .3f, .7f, Now));
    }
    [Theory]
    [InlineData(false, 0, 5, true)] [InlineData(false, 0, 0, false)]
    [InlineData(true, 1800, 5, false)] [InlineData(true, 299, 5, true)] [InlineData(true, 300, 5, false)]
    public void CompanionSummonsOrRenewsOnlyWhenNeeded(bool active, float seconds, int stock, bool expected)
        => Assert.Equal(expected, new ChocoboCompanionController().ShouldUse(new(), true, true, active, seconds, stock, Now));
    [Theory] [InlineData(true)] [InlineData(false)]
    public void PendingRequestPreventsDuplicateEvenWhenNativeStateIsDelayed(bool accepted)
    {
        var c = new ChocoboCompanionController(); c.Requested(accepted, 0, Now);
        Assert.False(c.ShouldUse(new(), true, true, false, 0, 5, Now.AddSeconds(10)));
        Assert.False(c.ShouldUse(new(), true, true, false, 0, 5, Now.AddSeconds(16)));
        Assert.True(c.ShouldUse(new(), true, true, false, 0, 5, Now.AddSeconds(47)));
    }
    [Fact] public void NativeConfirmationCompletesPendingAndDurationPreventsWaste()
    {
        var c = new ChocoboCompanionController(); c.Requested(true, 200, Now);
        Assert.False(c.ShouldUse(new(), true, true, true, 200, 5, Now.AddSeconds(2)));
        Assert.False(c.ShouldUse(new(), true, true, true, 2000, 4, Now.AddSeconds(3)));
        Assert.False(c.Pending); Assert.Equal(Now.AddSeconds(3), c.LastSuccess);
    }
    [Fact] public void RestrictionsStopUnloadAndResummonPreferenceAreRespected()
    {
        var c = new ChocoboCompanionController(); var s = new ChocoboCompanionSettings { AutoResummon = false };
        Assert.False(c.ShouldUse(s, false, true, false, 0, 5, Now));
        Assert.False(c.ShouldUse(s, true, false, false, 0, 5, Now));
        Assert.False(c.ShouldUse(s, true, true, true, 1800, 5, Now));
        Assert.False(c.ShouldUse(s, true, true, false, 0, 5, Now));
        c.Reset(); Assert.True(c.ShouldUse(s, true, true, false, 0, 5, Now));
    }
    [Theory] [InlineData((byte)1, CompanionStance.Healer)] [InlineData((byte)2, CompanionStance.Healer)]
    [InlineData((byte)3, CompanionStance.Healer)] [InlineData((byte)4, CompanionStance.Attacker)]
    public void AutomaticStanceFollowsActualJobRole(byte role, CompanionStance expected)
        => Assert.Equal(expected, ChocoboCompanionController.Desired(new(), role));
    [Theory]
    [InlineData(false, 0, 1, 6)] [InlineData(false, 6, 2, 60)] [InlineData(false, 65, 2, 1)]
    [InlineData(false, 66, 3, 0)] [InlineData(true, 6, 2, 20)] [InlineData(true, 26, 3, 40)] [InlineData(true, 66, 4, 0)]
    public void RankUsesCumulativeGoldThresholds(bool dt, int clears, int rank, int remaining)
    {
        var result = SharedFateRankEstimate.Calculate(clears, dt, 10);
        Assert.Equal(rank, result.Rank); Assert.Equal(remaining, result.Remaining);
        if (remaining > 0) Assert.Equal(TimeSpan.FromHours(remaining / 10d), result.EstimatedTime);
    }
    [Fact] public void NoRankEstimateWithoutMeasuredPace()
        => Assert.Null(SharedFateRankEstimate.Calculate(10, false, 0).EstimatedTime);

    [Fact] public void LandingRetriesAfterFiveSecondsWithoutProgressAndHasBoundedAttempts()
    {
        var c = new LandingRecoveryPolicy();
        Assert.False(c.NeedsAlternative(System.Numerics.Vector3.Zero, Now));
        Assert.False(c.NeedsAlternative(System.Numerics.Vector3.Zero, Now.AddSeconds(4.99)));
        Assert.True(c.NeedsAlternative(System.Numerics.Vector3.Zero, Now.AddSeconds(5)));
        c.Attempted(Now.AddSeconds(5));
        Assert.False(c.NeedsAlternative(System.Numerics.Vector3.UnitY, Now.AddSeconds(9)));
        Assert.False(c.NeedsAlternative(System.Numerics.Vector3.UnitY, Now.AddSeconds(13)));
        Assert.True(c.NeedsAlternative(System.Numerics.Vector3.UnitY, Now.AddSeconds(14)));
        for (var i = 0; i < 7; i++) c.Attempted(Now);
        Assert.True(c.Exhausted);
        Assert.False(c.NeedsAlternative(System.Numerics.Vector3.UnitY, Now.AddMinutes(1)));
        c.Reset(); Assert.False(c.Exhausted);
    }
}
