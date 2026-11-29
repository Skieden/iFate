using System.Numerics;
using iFate.Services;
using Xunit;

namespace iFate.Tests.Core;

public sealed class TeleportHandoffGuardTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc);
    private static readonly AetheryteRouteHint Hint = new(176, 961, "Anagnorisis", new Vector2(100, 200), 0, 100, false, "");
    private static TeleportHandoffGuard Start(uint territory = 100, Vector3 position = default)
    {
        var guard = new TeleportHandoffGuard();
        guard.Begin(Hint, 42, territory, position, Now);
        return guard;
    }
    private static TeleportHandoffResult Observe(TeleportHandoffGuard guard, double seconds, uint territory = 100,
        Vector3 position = default, bool cast = false, bool loading = false, bool player = true, ulong character = 42)
        => guard.Observe(character, player, territory, position, cast, loading, Now.AddSeconds(seconds), 20);

    [Fact]
    public void DispatchIsNotArrivalAndTwentySecondCooldownCannotReplaceTheRequest()
    {
        var guard = Start();
        Assert.Equal(TeleportHandoffResult.Waiting, Observe(guard, 20));
        Assert.True(guard.IsPending);
        Assert.Throws<InvalidOperationException>(() => guard.Begin(Hint, 42, 100, default, Now.AddSeconds(20)));
        Assert.Equal(Hint, guard.Destination);
    }
    [Fact]
    public void CorrectCoordinatesDoNotCompleteWhileTheClientIsStillLoadingOrCasting()
    {
        var guard = Start();
        Assert.Equal(TeleportHandoffResult.Waiting, Observe(guard, 5, Hint.TerritoryTypeRowId, new(100, 0, 200), loading: true));
        Assert.Equal(TeleportHandoffResult.Waiting, Observe(guard, 6, Hint.TerritoryTypeRowId, new(100, 0, 200), cast: true));
        Assert.True(guard.IsPending);
        Assert.Equal(TeleportHandoffResult.Arrived, Observe(guard, 7, Hint.TerritoryTypeRowId, new(100, 0, 200)));
    }

    [Fact]
    public void CrossZoneArrivalRequiresDestinationProximity()
    {
        var guard = Start();
        Assert.Equal(TeleportHandoffResult.Waiting, Observe(guard, 5, Hint.TerritoryTypeRowId));
        Assert.Equal(TeleportHandoffResult.Arrived, Observe(guard, 6, Hint.TerritoryTypeRowId, new(100, 0, 200)));
        Assert.False(guard.IsPending);
        Assert.Equal(TeleportHandoffResult.None, Observe(guard, 7));
    }
    [Fact]
    public void BeingNearTheSameZoneDestinationBeforeDispatchDoesNotProveArrival()
    {
        var guard = Start(Hint.TerritoryTypeRowId, new(100, 0, 200));
        Assert.Equal(TeleportHandoffResult.Waiting, Observe(guard, 1, Hint.TerritoryTypeRowId, new(100, 0, 200)));
        Assert.Equal(TeleportHandoffResult.Waiting, Observe(guard, 2, Hint.TerritoryTypeRowId, new(100, 0, 200), cast: true));
        Assert.Equal(TeleportHandoffResult.Arrived, Observe(guard, 12, Hint.TerritoryTypeRowId, new(100, 0, 200)));
    }
    [Fact]
    public void SameZoneDisplacementToDestinationConfirmsInstantTravel()
    {
        var guard = Start(Hint.TerritoryTypeRowId);
        Assert.Equal(TeleportHandoffResult.Arrived, Observe(guard, 1, Hint.TerritoryTypeRowId, new(100, 0, 200)));
    }
    [Fact]
    public void LoadingDoesNotFailAtTheNormalConfirmationDeadline()
    {
        var guard = Start();
        Assert.Equal(TeleportHandoffResult.Waiting, Observe(guard, 45, loading: true, player: false, character: 0));
        Assert.Equal(TeleportHandoffResult.Arrived, Observe(guard, 90, Hint.TerritoryTypeRowId, new(100, 0, 200)));
    }
    [Fact]
    public void InterruptedOrUnobservedTeleportFailsOnceWithoutArrival()
    {
        var guard = Start();
        Assert.Equal(TeleportHandoffResult.Waiting, Observe(guard, 5, cast: true));
        Assert.Equal(TeleportHandoffResult.Failed, Observe(guard, 30));
        Assert.Equal(TeleportHandoffResult.None, Observe(guard, 31));
    }
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void MissingPlayerOrStuckActivityHasABoundedDeadline(bool cast, bool loading)
    {
        var guard = Start();
        Assert.Equal(TeleportHandoffResult.Failed, Observe(guard, 120, cast: cast, loading: loading, player: false));
        Assert.False(guard.IsPending);
    }
    [Fact]
    public void AnotherCharacterCannotConfirmThePreviousCharactersTrip()
    {
        var guard = Start();
        Assert.Equal(TeleportHandoffResult.CharacterChanged, Observe(guard, 3, character: 43));
        Assert.False(guard.IsPending);
    }
    [Fact]
    public void ClearingForLogoutAllowsAFreshRequest()
    {
        var guard = Start(); guard.Clear();
        guard.Begin(Hint, 43, 100, default, Now.AddMinutes(1));
        Assert.True(guard.IsPending);
    }
}
