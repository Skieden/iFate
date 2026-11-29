using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class CombatBackendStateApplyServiceTests
{
    [Fact]
    public void CreateStartTimes_UsesNowForActivation_AndConditionalLiveFate()
    {
        var service = new CombatBackendStateApplyService();

        var withLiveFate = service.CreateStartTimes(hasLiveFate: true);
        var withoutLiveFate = service.CreateStartTimes(hasLiveFate: false);

        Assert.NotEqual(DateTime.MinValue, withLiveFate.ActivatedUtc);
        Assert.NotEqual(DateTime.MinValue, withLiveFate.LastLiveFateUtc);
        Assert.NotEqual(DateTime.MinValue, withoutLiveFate.ActivatedUtc);
        Assert.Equal(DateTime.MinValue, withoutLiveFate.LastLiveFateUtc);
    }

    [Fact]
    public void CreateNativeStartTimes_SetsBothTimestamps()
    {
        var service = new CombatBackendStateApplyService();

        var nativeTimes = service.CreateNativeStartTimes();

        Assert.NotEqual(DateTime.MinValue, nativeTimes.ActivatedUtc);
        Assert.NotEqual(DateTime.MinValue, nativeTimes.LastLiveFateUtc);
    }
}
