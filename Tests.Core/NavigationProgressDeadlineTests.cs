using System.Numerics;
using iFate.Services;
using Xunit;

namespace iFate.Tests.Core;

public sealed class NavigationProgressDeadlineTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc);
    [Fact]
    public void RepeatedProviderRetriesDoNotKeepAStationaryRouteAlive()
    {
        var deadline = new NavigationProgressDeadline();
        Assert.False(deadline.Expired("fate", Vector3.Zero, Now));
        for (var seconds = 4; seconds < 90; seconds += 4)
            Assert.False(deadline.Expired("fate", Vector3.Zero, Now.AddSeconds(seconds)));
        Assert.True(deadline.Expired("fate", Vector3.Zero, Now.AddSeconds(90)));
    }
    [Fact]
    public void RealTravelRenewsDeadlineButSmallJitterDoesNot()
    {
        var deadline = new NavigationProgressDeadline();
        Assert.False(deadline.Expired("fate", Vector3.Zero, Now));
        Assert.False(deadline.Expired("fate", new(2, 0, 0), Now.AddSeconds(80)));
        Assert.False(deadline.Expired("fate", new(2.1f, 0, 0), Now.AddSeconds(120)));
        Assert.True(deadline.Expired("fate", new(2.2f, 0, 0), Now.AddSeconds(170)));
    }
    [Fact]
    public void NewRouteStopAndEncounterOwnershipResetDeadline()
    {
        var deadline = new NavigationProgressDeadline();
        Assert.False(deadline.Expired("first", default, Now));
        Assert.False(deadline.Expired("second", default, Now.AddSeconds(100)));
        Assert.False(deadline.Expired("second", default, Now.AddSeconds(200), suspended: true));
        Assert.False(deadline.Expired("second", default, Now.AddSeconds(201)));
        deadline.Reset();
        Assert.False(deadline.Expired("second", default, Now.AddSeconds(400)));
    }
}
