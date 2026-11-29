using iFate.Services;
using Xunit;

namespace iFate.Tests.Core;

public sealed class FarmingWalletMeterTests
{
    [Fact]
    public void SpendingDoesNotEraseEarnedCurrencyAndPausedGainsAreExcluded()
    {
        var meter = new FarmingWalletMeter(100);
        meter.Observe(200, false);
        meter.Observe(50, false);
        meter.Observe(80, true);
        meter.Observe(100, false);
        Assert.Equal(120, meter.Gained);
    }
}
