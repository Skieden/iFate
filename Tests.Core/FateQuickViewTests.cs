using System.Numerics;
using iFate.Services;
using Xunit;

public sealed class FateQuickViewTests
{
    private static FateQuickEntry Entry(string key, long seconds, bool bonus = false, bool waiting = false, float distance = 100)
        => new(key, key, "Kill", 50, bonus, 10, 20, seconds, distance, waiting, 30, 0);

    [Fact] public void BonusSortKeepsTimedFatesAheadOfWaitingWithinEachBonusGroup()
    {
        var sorted = FateQuickView.Sort([Entry("normal", 5), Entry("waiting", 0, true, true), Entry("bonus", 90, true)], FateQuickSort.BonusThenTime, 6);
        Assert.Equal(new[] { "bonus", "waiting", "normal" }, sorted.Select(f => f.Key));
    }
    [Fact] public void WaitingIsNotAnExpiredCountdown()
    {
        var sorted = FateQuickView.Sort([Entry("waiting", 0, waiting: true), Entry("active", 30)], FateQuickSort.Time, 6);
        Assert.Equal("active", sorted[0].Key);
        Assert.Equal("+1:05", FateQuickView.Timer(65, true));
        Assert.Equal("0:00", FateQuickView.Timer(-5, false));
        Assert.Equal("1:01:01", FateQuickView.Timer(3661, false));
    }
    [Fact] public void SortingIsDeterministicAndLimitedWithoutChangingInput()
    {
        var source = new[] { Entry("far", 10, distance: 200), Entry("near", 10, distance: 5), Entry("unknown", 10, distance: float.NaN) };
        Assert.Equal("near", FateQuickView.Sort(source, FateQuickSort.Distance, 1).Single().Key);
        Assert.Equal("far", source[0].Key);
        Assert.Equal("unknown", FateQuickView.Sort(source, FateQuickSort.Distance, 6)[^1].Key);
    }
    [Theory]
    [InlineData(0, 0, 10, 0)]
    [InlineData(0, 10, 0, MathF.PI / 2)]
    [InlineData(MathF.PI / 2, 10, 0, 0)]
    public void CompassUsesPlayerFacing(float rotation, float x, float z, float expected)
        => Assert.Equal(expected, FateQuickView.Bearing(Vector3.Zero, rotation, new Vector3(x, 0, z)), 4);

    [Fact] public void AlertsFireOnceAndResetWhenForlornDisappearsOrZoneChanges()
    {
        var observer = new FateQuickObserver(); var now = DateTime.UtcNow; var quiet = TimeSpan.FromSeconds(60);
        Assert.Equal((false, false), observer.Update(1, [], false, false, now, quiet));
        Assert.Equal((true, true), observer.Update(1, [], true, true, now.AddSeconds(61), quiet));
        Assert.Equal((false, false), observer.Update(1, [], true, true, now.AddSeconds(62), quiet));
        observer.Update(1, [], true, false, now.AddSeconds(63), quiet);
        Assert.True(observer.Update(1, [], true, true, now.AddSeconds(64), quiet).ForlornSpawned);
        Assert.Equal((false, false), observer.Update(2, [], true, true, now.AddSeconds(65), quiet));
    }
    [Fact] public void ReappearingWaitingFateStartsANewObservationClock()
    {
        var observer = new FateQuickObserver(); var now = DateTime.UtcNow; var quiet = TimeSpan.FromMinutes(1);
        observer.Update(1, ["npc"], true, false, now, quiet);
        Assert.Equal(45, observer.WaitingSeconds("npc", now.AddSeconds(45)));
        observer.Update(1, [], false, false, now.AddSeconds(50), quiet);
        observer.Update(1, ["npc"], true, false, now.AddSeconds(60), quiet);
        Assert.Equal(0, observer.WaitingSeconds("npc", now.AddSeconds(60)));
        observer.Reset(); Assert.Equal(0, observer.WaitingSeconds("npc", now.AddMinutes(3)));
    }
    [Fact] public void QuietAlertMeasuresEmptyTimeRatherThanTimeSpentInAnActiveFate()
    {
        var observer = new FateQuickObserver(); var now = DateTime.UtcNow; var quiet = TimeSpan.FromSeconds(60);
        observer.Update(1, [], true, false, now, quiet);
        observer.Update(1, [], false, false, now.AddMinutes(20), quiet);
        Assert.False(observer.Update(1, [], true, false, now.AddMinutes(20).AddSeconds(5), quiet).NewAfterQuiet);
    }
}
