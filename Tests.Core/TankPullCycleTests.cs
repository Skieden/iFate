using iFate.Services;
using Xunit;

public sealed class TankPullCycleTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 17, 0, 0, DateTimeKind.Utc);
    [Fact] public void FirstAttackerDoesNotPreventGatheringRemainingFateMobs()
    {
        var state = new TankGatheringController();
        Assert.Equal(2ul, state.Observe([new(1, true, 2), new(2, false, 20), new(3, false, 30)], true, false, 1, .3f, .7f, Now));
        Assert.Equal(3ul, state.Observe([new(1, true, 2), new(2, true, 3), new(3, false, 20)], true, false, 1, .3f, .7f, Now.AddSeconds(5)));
        Assert.Equal(0ul, state.Observe([new(1, true, 2), new(2, true, 3), new(3, true, 4)], true, false, 1, .3f, .7f, Now.AddSeconds(10)));
        Assert.Equal(TankPullPhase.Burning, state.Phase);
    }
    [Fact] public void FreshSpawnsDoNotRestartGatheringBeforeTheHeldPackDies()
    {
        var state = new TankGatheringController();
        state.Observe([new(1, true, 2), new(2, true, 3)], true, false, 1, .3f, .7f, Now);
        Assert.Equal(0ul, state.Observe([new(1, true, 2), new(2, true, 3), new(3, false, 20)], true, false, 1, .3f, .7f, Now.AddSeconds(5)));
        Assert.Equal(0ul, state.Observe([new(1, false, 2), new(3, false, 20)], true, false, 1, .3f, .7f, Now.AddSeconds(10)));
        Assert.Equal(3ul, state.Observe([new(3, false, 20)], true, false, 1, .3f, .7f, Now.AddSeconds(15)));
    }
    [Fact] public void ContinuousSpawnsCannotCauseEndlessRunningInsteadOfAoe()
    {
        var state = new TankGatheringController();
        state.Observe([new(1, true, 2), new(2, false, 20)], true, false, 1, .3f, .7f, Now);
        Assert.Equal(0ul, state.Observe([new(1, true, 2), new(2, false, 20), new(3, false, 30)], true, false, 1, .3f, .7f, Now.AddSeconds(21)));
        Assert.Equal(TankPullPhase.Burning, state.Phase);
    }
    [Fact] public void UnrelatedMobsAreNeverPulledAndLowHpStopsExpansion()
    {
        var state = new TankGatheringController();
        Assert.Equal(2ul, state.Observe([new(1, false, 1, false), new(2, false, 20)], true, false, 1, .3f, .7f, Now));
        Assert.Equal(0ul, state.Observe([new(1, false, 1, false), new(2, true, 2), new(3, false, 20)], true, false, .2f, .3f, .7f, Now.AddSeconds(1)));
        Assert.True(state.Emergency);
        Assert.Equal(TankPullPhase.Burning, state.Phase);
    }
    [Fact] public void TurnInOrNonTankAndRealBossModesDisableGathering()
    {
        var state = new TankGatheringController(); GatheringEnemy[] enemies = [new(1, true, 2), new(2, false, 20)];
        Assert.Equal(0ul, state.Observe(enemies, false, false, 1, .3f, .7f, Now));
        Assert.Equal(TankPullPhase.Disabled, state.Phase);
        Assert.Equal(0ul, state.Observe(enemies, true, true, 1, .3f, .7f, Now));
    }
}
