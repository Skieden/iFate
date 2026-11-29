using iFate.Services;
using Xunit;

public sealed class GilSessionCounterTests
{
    [Fact] public void ExistingWalletIsNotCountedAsEarnedGil()
    {
        var counter = new GilSessionCounter(); var now = DateTime.UtcNow;
        counter.Observe(1, 100_000, now);
        Assert.Equal(0, counter.Gained); Assert.Equal(0, counter.Net);
        counter.Observe(1, 100_180, now);
        counter.Observe(1, 99_180, now);
        Assert.Equal(180, counter.Gained); Assert.Equal(1_000, counter.Spent); Assert.Equal(-820, counter.Net);
        Assert.False(counter.Observe(1, 99_180, now));
    }

    [Fact] public void CharacterChangeAndExplicitResetDoNotCarryAnotherWalletIntoProfit()
    {
        var counter = new GilSessionCounter(); var now = DateTime.UtcNow;
        counter.Observe(1, 100, now); counter.Observe(1, 200, now);
        Assert.False(counter.Observe(0, 0, now)); Assert.Equal(100, counter.Gained);
        counter.Observe(2, 1_000_000, now); Assert.Equal(0, counter.Net);
        counter.Observe(2, 1_000_180, now); Assert.Equal(180, counter.Gained);
        counter.Reset(2, 1_000_180, now); Assert.Equal(0, counter.Gained);
    }

    [Fact] public void ZeroIsALegitimateWalletBalanceAndLargeChangesDoNotUnderflow()
    {
        var counter = new GilSessionCounter(); var now = DateTime.UtcNow;
        counter.Observe(1, 0, now); counter.Observe(1, 999_999_999, now);
        counter.Observe(1, 0, now);
        Assert.Equal(999_999_999, counter.Gained); Assert.Equal(999_999_999, counter.Spent); Assert.Equal(0, counter.Net);
    }
}
