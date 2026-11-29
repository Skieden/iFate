using iFate.Services;
using Xunit;

public sealed class FarmingIdlePolicyTests
{
    [Fact] public void EmptyZoneCountdownSupportsImmediateSwapAndNeverGoesNegative()
    {
        var now = DateTime.UtcNow;
        Assert.Equal(0, FarmingIdlePolicy.EmptySecondsRemaining(now, now, 0));
        Assert.Equal(45, FarmingIdlePolicy.EmptySecondsRemaining(now, now.AddSeconds(15), 60));
        Assert.Equal(0, FarmingIdlePolicy.EmptySecondsRemaining(now, now.AddMinutes(2), 60));
        Assert.Equal(60, FarmingIdlePolicy.EmptySecondsRemaining(now, now.AddMinutes(-2), 60));
    }
    [Fact] public void SavedSpotSelectionAvoidsPreviousSpotWhenAlternativesExist()
    {
        Assert.Equal(-1, FarmingIdlePolicy.PickSpot(0, -1, 0)); Assert.Equal(0, FarmingIdlePolicy.PickSpot(1, 0, 0));
        for (var previous = 0; previous < 4; previous++)
            for (var draw = 0; draw < 3; draw++) Assert.NotEqual(previous, FarmingIdlePolicy.PickSpot(4, previous, draw));
    }
    [Fact] public void ExplicitActivityOverridesLegacyFlagsAndEarlyReturnExcludesActualBreakTime()
    {
        var settings = new FarmingRunSettings { WanderOnBreak = true };
        Assert.Equal(FarmingBreakActivity.WanderInCity, FarmingIdlePolicy.Activity(settings));
        settings.IdleSpots.Add(new()); Assert.Equal(FarmingBreakActivity.SavedSpot, FarmingIdlePolicy.Activity(settings));
        settings.BreakActivity = FarmingBreakActivity.IdleInCity;
        Assert.Equal(FarmingBreakActivity.IdleInCity, FarmingIdlePolicy.Activity(settings));
        var clock = new FarmingBreakClock(); var now = DateTime.UtcNow;
        clock.Start(now, TimeSpan.FromMinutes(10)); clock.EndEarly(now.AddMinutes(2));
        Assert.Equal(now.AddMinutes(2), clock.EndsUtc);
        Assert.Equal(TimeSpan.FromMinutes(3), clock.Finish(now.AddMinutes(3), 10));
    }
}
