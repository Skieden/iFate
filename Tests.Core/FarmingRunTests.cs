using iFate.Services;
using Xunit;

namespace iFate.Tests.Core;

public sealed class FarmingRunTests
{
    private static readonly DateTime Start = new(2026, 11, 15, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void DuplicateSourcesAndHistoricalRecordsDoNotAdvanceRun()
    {
        var run = new FarmingRun(Start, 7, 90);
        Assert.False(run.RecordCompletion("a", Start.AddSeconds(-1), 1));
        Assert.True(run.RecordCompletion("a", Start.AddSeconds(5), 1));
        Assert.False(run.RecordCompletion("a", Start.AddSeconds(5), 1));
        Assert.False(run.RecordCompletion("a", Start.AddSeconds(6), 1));
        Assert.True(run.RecordCompletion("a", Start.AddMinutes(4), 2));
        Assert.Equal(2, run.CompletedFates);
        Assert.Equal(1, run.CompletionsByZone[1]);
        Assert.Equal(1, run.CompletionsByZone[2]);
    }

    [Fact]
    public void PausedTimeAndPausedCompletionsDoNotCount()
    {
        var run = new FarmingRun(Start, 7, 90);
        run.SetPaused(true, Start.AddMinutes(2));
        run.SetPaused(true, Start.AddMinutes(3));
        Assert.False(run.RecordCompletion("a", Start.AddMinutes(4), 1));
        Assert.Equal(TimeSpan.FromMinutes(2), run.Elapsed(Start.AddHours(1)));
        run.SetPaused(false, Start.AddMinutes(12));
        run.SetPaused(false, Start.AddMinutes(13));
        Assert.Equal(TimeSpan.FromMinutes(5), run.Elapsed(Start.AddMinutes(15)));
    }

    [Fact]
    public void GoalsUseSessionBaselineAndCurrentInventory()
    {
        var run = new FarmingRun(Start, 7, 90);
        Assert.Null(run.ReachedGoal(new() { LevelsToGain = 2 }, Start, 91, 0, 0));
        Assert.NotNull(run.ReachedGoal(new() { LevelsToGain = 2 }, Start, 92, 0, 0));
        Assert.Null(run.ReachedGoal(new() { ItemGoalId = 1, ItemGoalQuantity = 20 }, Start, 90, 0, 19));
        Assert.NotNull(run.ReachedGoal(new() { ItemGoalId = 1, ItemGoalQuantity = 20 }, Start, 90, 0, 20));
        Assert.NotNull(run.ReachedGoal(new() { GemstoneBalanceTarget = 1200 }, Start, 90, 1200, 0));
    }

    [Fact]
    public void CountAndTimeGoalsAreIndependentAndDisabledLimitsDoNotStop()
    {
        var run = new FarmingRun(Start, 7, 90);
        Assert.Null(run.ReachedGoal(new(), Start.AddDays(1), 100, 1500, 999));
        Assert.NotNull(run.ReachedGoal(new() { MinuteLimit = 10 }, Start.AddMinutes(10), 90, 0, 0));
        run.RecordCompletion("a", Start, 1);
        Assert.NotNull(run.ReachedGoal(new() { FateLimit = 1 }, Start, 90, 0, 0));
    }

    [Theory]
    [InlineData(500, 100, 10, 5)]
    [InlineData(1500, 1, 999, 99)]
    [InlineData(1500, 10, 3, 3)]
    [InlineData(0, 1, 1, 0)]
    [InlineData(1500, 0, 1, 0)]
    [InlineData(1500, 1, -1, 0)]
    [InlineData(5, 10, 1, 0)]
    public void PurchasesNeverExceedWalletTargetOrPerTransactionLimit(uint wallet, uint cost, int target, int expected)
        => Assert.Equal(expected, FarmingTradePolicy.PurchaseQuantity(wallet, cost, target));

    [Fact]
    public void SelectionHonoursBlacklistLevelTimeAndProgress()
    {
        var settings = new FarmingRunSettings { BlacklistedFates = [12], MinimumSecondsLeft = 60, MaximumProgress = 80, MinimumLevel = 50, MaximumLevel = 90 };
        Assert.False(FarmingRun.Accepts(settings, 12, 120, 20, 60, false));
        Assert.False(FarmingRun.Accepts(settings, 13, 59, 20, 60, false));
        Assert.False(FarmingRun.Accepts(settings, 13, 120, 81, 60, false));
        Assert.False(FarmingRun.Accepts(settings, 13, 120, 20, 49, false));
        Assert.False(FarmingRun.Accepts(settings, 13, 120, 20, 91, false));
        Assert.True(FarmingRun.Accepts(settings, 13, 60, 80, 50, false));
        Assert.True(FarmingRun.Accepts(settings, 13, 0, 0, 60, true));
    }
}
