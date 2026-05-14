using System.Numerics;
using System.Collections.Generic;
using System.Threading;
using System;

namespace iFate.Services
{
    public static class NavigationRecovery
    {
        public static bool ShouldPreservePlayback(INavMovementIpc movementIpc, DateTime playbackStartedUtc)
        {
            if (movementIpc is null) return false;
            if (movementIpc.IsPathRunning() || movementIpc.IsSimpleMovePathfindInProgress()) return true;
            if (playbackStartedUtc != DateTime.MinValue) return true;
            return false;
        }

        public static RouteQueueAttemptResult TryWatchdogRequeue(Func<Vector3, string, RouteQueueAttemptResult> queueFunc, Vector3 destination)
        {
            if (queueFunc is null) return RouteQueueAttemptResult.Failed;
            return queueFunc(destination, "Route watchdog is attempting to re-queue the route.");
        }
    }

    public enum RouteQueueAttemptResult
    {
        Queued,
        Deferred,
        Failed,
    }
}
