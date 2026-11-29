using iFate.Services;
using Xunit;

namespace iFate.Tests.Core;

public sealed class ExternalFarmingStateTests
{
    private sealed record Controller(bool Running, bool Paused);
    private sealed class PrivateController { internal bool Running => true; internal bool Paused => false; }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void OnlyAnActiveUnpausedRunOwnsFarming(bool running, bool paused, bool owns)
        => Assert.Equal(owns, ExternalFarmingState.OwnsFarming(new Controller(running, paused)));

    [Fact]
    public void LoadedUnknownOrMissingControllersDoNotBlockFarming()
    {
        Assert.False(ExternalFarmingState.OwnsFarming(null));
        Assert.False(ExternalFarmingState.OwnsFarming(new object()));
        Assert.True(ExternalFarmingState.OwnsFarming(new PrivateController()));
    }
}
