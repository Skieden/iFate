using iFate.Services;
using Xunit;

namespace iFate.Tests;

public sealed class FarmingBreakClockTests
{
    [Fact]
    public void BreakCadenceStartsAgainAfterCompletedBreak()
    {
        var clock = new FarmingBreakClock();
        var settings = new FarmingRunSettings { ScheduledBreaks = true, FatesBeforeBreak = 3 };
        var now = new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc);
        Assert.False(clock.Due(settings, 2));
        Assert.True(clock.Due(settings, 3));
        clock.Start(now, TimeSpan.FromMinutes(5));
        Assert.False(clock.Due(settings, 3));
        Assert.Equal(TimeSpan.FromMinutes(6), clock.Finish(now.AddMinutes(6), 3));
        Assert.False(clock.Due(settings, 5));
        Assert.True(clock.Due(settings, 6));
    }

    [Fact]
    public void BreakAndManualPauseAreBothExcludedFromRunTime()
    {
        var now = DateTime.UtcNow;
        var run = new FarmingRun(now, 1, 1);
        run.ExcludeIdleTime(TimeSpan.FromMinutes(5));
        run.SetPaused(true, now.AddMinutes(10));
        run.SetPaused(false, now.AddMinutes(12));
        Assert.Equal(TimeSpan.FromMinutes(6), run.Elapsed(now.AddMinutes(13)));
    }
}
