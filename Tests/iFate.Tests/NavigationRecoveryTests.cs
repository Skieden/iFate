using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using iFate.Services;
using Xunit;

namespace iFate.Tests;

public class NavigationRecoveryTests
{
    private class FakeMovementIpc : INavMovementIpc
    {
        public bool PathRunning { get; set; }
        public bool SimpleMoveInProgress { get; set; }

        public bool IsPathRunning() => PathRunning;
        public bool IsSimpleMovePathfindInProgress() => SimpleMoveInProgress;
        public bool CancelAllPathfinds() => true;
        public bool StopPath() => true;
        public List<Vector3> ListWaypoints() => new();
        public Task<List<Vector3>>? PathfindCancelable(Vector3 start, Vector3 end, bool flying, CancellationToken cancellationToken) => null;
        public bool PathfindAndMoveTo(Vector3 destination, bool flying) => false;
    }

    [Fact]
    public void ShouldPreservePlayback_WhenPathRunning_ReturnsTrue()
    {
        var fake = new FakeMovementIpc { PathRunning = true };
        var result = NavigationRecovery.ShouldPreservePlayback(fake, DateTime.MinValue);
        Assert.True(result);
    }

    [Fact]
    public void ShouldPreservePlayback_WhenSimpleMoveInProgress_ReturnsTrue()
    {
        var fake = new FakeMovementIpc { SimpleMoveInProgress = true };
        var result = NavigationRecovery.ShouldPreservePlayback(fake, DateTime.MinValue);
        Assert.True(result);
    }

    [Fact]
    public void ShouldPreservePlayback_WhenPlaybackStartedUtcSet_ReturnsTrue()
    {
        var fake = new FakeMovementIpc();
        var result = NavigationRecovery.ShouldPreservePlayback(fake, DateTime.UtcNow);
        Assert.True(result);
    }

    [Fact]
    public void TryWatchdogRequeue_InvokesQueueFunc()
    {
        var called = false;
        RouteQueueAttemptResult LocalQueue(Vector3 dest, string _) { called = true; return RouteQueueAttemptResult.Queued; }
        var res = NavigationRecovery.TryWatchdogRequeue(LocalQueue, new Vector3(1, 2, 3));
        Assert.True(called);
        Assert.Equal(RouteQueueAttemptResult.Queued, res);
    }
}
