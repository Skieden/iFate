using System.Numerics;
using iFate.Services;
using Xunit;

public sealed class ForwardProgressWatchdogTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact] public void TriggersOnlyAfterLimitWithoutAnyProgress()
    {
        var w = new ForwardProgressWatchdog(TimeSpan.FromMinutes(5), 3, TimeSpan.FromMinutes(30));
        Assert.False(w.Observe(T0, false, 1, Vector3.Zero, 0, "a", 10, 100));
        Assert.False(w.Observe(T0.AddMinutes(4), false, 1, Vector3.Zero, 0, "a", 10, 100));
        Assert.True(w.Observe(T0.AddMinutes(5), false, 1, Vector3.Zero, 0, "a", 10, 100));
    }

    [Fact] public void AnyProgressSignalOrExemptStateResetsTheClock()
    {
        var w = new ForwardProgressWatchdog(TimeSpan.FromMinutes(5), 3, TimeSpan.FromMinutes(30));
        w.Observe(T0, false, 1, Vector3.Zero, 0, "a", 10, 100);
        Assert.False(w.Observe(T0.AddMinutes(4), false, 1, Vector3.Zero, 0, "a", 10, 90));
        Assert.False(w.Observe(T0.AddMinutes(8), false, 1, Vector3.Zero, 0, "a", 10, 90));
        Assert.False(w.Observe(T0.AddMinutes(12), false, 1, new Vector3(2, 0, 0), 0, "a", 10, 90));
        Assert.False(w.Observe(T0.AddMinutes(20), true, 1, new Vector3(2, 0, 0), 0, "a", 10, 90));
        Assert.False(w.Observe(T0.AddMinutes(24), false, 1, new Vector3(2, 0, 0), 0, "a", 10, 90));
    }

    [Fact] public void RecoveryBudgetIsBoundedPerWindow()
    {
        var w = new ForwardProgressWatchdog(TimeSpan.FromMinutes(5), 3, TimeSpan.FromMinutes(30));
        Assert.True(w.TryRecover(T0));
        Assert.True(w.TryRecover(T0.AddMinutes(5)));
        Assert.True(w.TryRecover(T0.AddMinutes(10)));
        Assert.False(w.TryRecover(T0.AddMinutes(15)));
        Assert.True(w.TryRecover(T0.AddMinutes(31)));
    }
}

public sealed class FarmingEquivalentPickTests
{
    [Fact] public void OnlySimilarFatesAreInterchangeable()
    {
        Assert.True(FarmingComparisonPolicies.RanksAlike(100, 10, true, 140, 25, true));
        Assert.False(FarmingComparisonPolicies.RanksAlike(100, 10, true, 160, 10, true));
        Assert.False(FarmingComparisonPolicies.RanksAlike(100, 10, true, 100, 40, true));
        Assert.False(FarmingComparisonPolicies.RanksAlike(100, 10, true, 100, 10, false));
    }
}
