using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using iFate.Windows;

namespace iFate.Services;

partial class MovementAutomationService
{
    private readonly NavigationProgressDeadline navigationProgressDeadline = new();
    internal void ApplyNavigationWatchdog()
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        if (this.activeRoute is null)
        {
            this.navigationProgressDeadline.Reset();
            this.ClearRouteStallHistory();
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            this.lastNavigationProgressPosition = this.mainWindow.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
            return;
        }

        var observedPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (observedPlayer is not null && this.navigationProgressDeadline.Expired(this.activeRoute.FateKey,
            observedPlayer.Position, DateTime.UtcNow,
            this.activeArrival is not null || this.mainWindow.activeFateInteraction is not null))
        {
            this.StopEverythingFromUi("Navigation made no physical progress for 90 seconds");
            this.mainWindow.SetRouteActionStatus("Navigation made no progress for 90 seconds; stopped. Check vnavmesh readiness before resuming.", new Vector4(.92f, .42f, .42f, 1));
            return;
        }

        if (this.routeNavigation.Task is not null || this.movementIpc.IsSimpleMovePathfindInProgress())
        {
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            this.lastNavigationProgressPosition = this.mainWindow.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
            return;
        }

        if (!this.movementIpc.IsPathRunning())
        {
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            this.lastNavigationProgressPosition = this.mainWindow.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
            return;
        }

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return;
        }

        if (this.routeNavigation.MountingUp || this.IsMountingTransitionActive())
        {
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            this.lastNavigationProgressPosition = localPlayer.Position;
            return;
        }

        if ((DateTime.UtcNow - this.lastRouteKickUtc).TotalSeconds < RouteStartupGraceSeconds)
        {
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            this.lastNavigationProgressPosition = localPlayer.Position;
            return;
        }

        if (!this.routeNavigation.UsesSimpleMove && this.TryHandleWaypointStagnation(localPlayer.Position))
        {
            return;
        }

        if (Vector3.Distance(localPlayer.Position, this.lastNavigationProgressPosition) >= this.mainWindow.configuration.NavResetThreshold)
        {
            this.ClearRouteStallHistory();
            this.lastNavigationProgressPosition = localPlayer.Position;
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            return;
        }

        if ((DateTime.UtcNow - this.lastNavigationProgressUtc).TotalSeconds < this.mainWindow.configuration.NavResetCooldownSeconds)
        {
            return;
        }

        var stallCount = this.RegisterRouteStall();
        if (stallCount == 1 && this.TryJumpForUnstuck("Route slowed; trying a jump to clear the snag."))
        {
            return;
        }

        var destination = this.routeNavigation.Destination;
        var flying = this.routeNavigation.Flying;
        var usesSimpleMove = this.routeNavigation.UsesSimpleMove;
        var mountingUp = this.routeNavigation.MountingUp;

        // Attempt a graceful requeue before throwing away navigation state.
        var requeueResult = this.TryQueueRouteNavigation(destination, "Route watchdog is attempting to re-queue the route.");
        if (requeueResult == RouteQueueAttemptResult.Queued)
        {
            this.mainWindow.pluginLog?.Information("Route watchdog re-queued route to {Destination}; continuing navigation.", destination);
            this.mainWindow.SetRouteActionStatus("The route felt stuck; recalculating and continuing.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        if (requeueResult == RouteQueueAttemptResult.Deferred)
        {
            this.mainWindow.pluginLog?.Information("Route watchdog deferred requeue for {Destination}; will retry later.", destination);
            this.mainWindow.SetRouteActionStatus("The route felt stuck; requeue deferred while waiting for vnavmesh.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        this.ResetNavigationWork();
        this.lastNavigationProgressPosition = localPlayer.Position;
        this.lastNavigationProgressUtc = DateTime.UtcNow;
        if (!usesSimpleMove
            && stallCount >= RouteRepeatedStallSimpleMoveThreshold
            && this.TryStartSimpleMoveFallback(destination, flying, "The route kept snagging, so I switched to SimpleMove."))
        {
            this.mainWindow.pluginLog?.Warning(
                "Route watchdog escalated to SimpleMove fallback; destination={Destination}, flying={Flying}, stallCount={StallCount}",
                destination,
                flying,
                stallCount);
            return;
        }

        this.mainWindow.pluginLog?.Warning(
            "Route watchdog reset; destination={Destination}, flying={Flying}, usesSimpleMove={UsesSimpleMove}, mountingUp={MountingUp}, stallCount={StallCount}",
            destination,
            flying,
            usesSimpleMove,
            mountingUp,
            stallCount);
        this.mainWindow.SetRouteActionStatus("The route feels stuck, so I'm resetting the path.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    internal bool TryHandleWaypointStagnation(Vector3 playerPosition)
    {
        if (this.routeNavigation.PlaybackStartedUtc == DateTime.MinValue
            || (DateTime.UtcNow - this.routeNavigation.PlaybackStartedUtc).TotalSeconds <= WaypointRestartGraceSeconds)
        {
            return false;
        }

        var waypoints = this.movementIpc.ListWaypoints();
        if (waypoints.Count == 0)
        {
            return false;
        }

        var nextWaypoint = waypoints[0];
        var distanceToWaypoint = Vector2.Distance(playerPosition.ToVector2(), nextWaypoint.ToVector2());
        var previousWaypoint = this.routeNavigation.LastObservedWaypoint;
        if (!previousWaypoint.HasValue || Vector3.Distance(previousWaypoint.Value, nextWaypoint) > 0.1f)
        {
            this.ClearRouteStallHistory();
            this.routeNavigation.LastObservedWaypoint = nextWaypoint;
            this.routeNavigation.LastObservedWaypointDistance2D = distanceToWaypoint;
            this.routeNavigation.LastObservedWaypointUtc = DateTime.UtcNow;
            return false;
        }

        if ((DateTime.UtcNow - this.routeNavigation.LastObservedWaypointUtc).TotalMilliseconds < WaypointProgressWindowMilliseconds)
        {
            return false;
        }

        var previousDistance = this.routeNavigation.LastObservedWaypointDistance2D;
        this.routeNavigation.LastObservedWaypointDistance2D = distanceToWaypoint;
        this.routeNavigation.LastObservedWaypointUtc = DateTime.UtcNow;
        if (Math.Abs(distanceToWaypoint - previousDistance) >= WaypointProgressThreshold)
        {
            this.ClearRouteStallHistory();
            return false;
        }

        var stallCount = this.RegisterRouteStall();
        this.routeNavigation.RecalculationCount++;
        if (stallCount == 1 && this.TryJumpForUnstuck("We're dragging near the next waypoint, so I'm trying a hop before rerouting."))
        {
            return true;
        }

        var destination = this.activeRoute?.Destination ?? this.routeNavigation.Destination;
        var flying = this.routeNavigation.Flying;
        this.mainWindow.pluginLog?.Warning(
            "Waypoint stagnation detected; recalculating route to {Destination}. waypoint={Waypoint}, distance2D={Distance}, recalculation={Recalculation}, stallCount={StallCount}",
            destination,
            nextWaypoint,
            distanceToWaypoint,
            this.routeNavigation.RecalculationCount,
            stallCount);

        if (this.activeRoute is null)
        {
            return false;
        }

        this.ResetNavigationWork();
        this.lastNavigationProgressPosition = playerPosition;
        this.lastNavigationProgressUtc = DateTime.UtcNow;
        this.lastRouteKickUtc = DateTime.MinValue;
        if (stallCount >= RouteRepeatedStallSimpleMoveThreshold
            && this.TryStartSimpleMoveFallback(destination, flying, "The route kept snagging, so I switched to SimpleMove."))
        {
            this.mainWindow.pluginLog?.Warning(
                "Waypoint stagnation escalated to SimpleMove fallback; destination={Destination}, flying={Flying}, stallCount={StallCount}",
                destination,
                flying,
                stallCount);
            return true;
        }

        var queueResult = this.TryQueueRouteNavigation(destination, "The route stalled, so I'm waiting for vnavmesh before recalculating.");
        if (queueResult != RouteQueueAttemptResult.Queued)
        {
            if (queueResult == RouteQueueAttemptResult.Failed)
            {
                this.StopMovementInternal(clearRoute: true);
                this.mainWindow.SetRouteActionStatus("The route stalled, and I couldn't recover it.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            }
        }
        else
        {
            this.mainWindow.SetRouteActionStatus("The route stalled, so I'm recalculating from here.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }

        return true;
    }

    internal bool TryDeferActiveRouteRetry(Vector3 destination, string statusMessage, bool logWarning = true)
    {
        if (this.activeRoute is null)
        {
            return false;
        }

        this.ResetNavigationWork();
        var now = DateTime.UtcNow;
        this.deferredRouteRetryCount = Math.Min(this.deferredRouteRetryCount + 1, 4);
        var retryDelaySeconds = Math.Min(RouteRetryMaxDelaySeconds, RouteRetryBaseDelaySeconds + ((this.deferredRouteRetryCount - 1) * RouteRetryStepDelaySeconds));
        this.deferredRouteRetryUtc = now.AddSeconds(retryDelaySeconds);
        this.lastRouteKickUtc = now;
        this.lastNavigationProgressPosition = this.mainWindow.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
        this.lastNavigationProgressUtc = now;

        if (logWarning && (now - this.lastDeferredRouteRetryWarningUtc).TotalSeconds >= RouteRetryWarningCooldownSeconds)
        {
            this.lastDeferredRouteRetryWarningUtc = now;
            this.mainWindow.pluginLog?.Warning(
                "Route queue unavailable; keeping route armed for retry. destination={Destination}, navReady={NavReady}, mounted={Mounted}, inFlight={InFlight}, diving={Diving}, retryAfter={RetryDelaySeconds:0.0}s, attempt={Attempt}",
                destination,
                this.movementIpc.IsVnavmeshReady(),
                this.IsMounted(),
                this.IsInFlight(),
                this.IsDiving(),
                retryDelaySeconds,
                this.deferredRouteRetryCount);
        }

        if ((now - this.lastDeferredRouteRetryStatusUtc).TotalSeconds >= RouteRetryStatusCooldownSeconds)
        {
            this.lastDeferredRouteRetryStatusUtc = now;
            this.mainWindow.SetRouteActionStatus(statusMessage, new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }

        return true;
    }

    internal void ResetRouteRetryBackoff()
    {
        this.deferredRouteRetryUtc = DateTime.MinValue;
        this.lastDeferredRouteRetryWarningUtc = DateTime.MinValue;
        this.lastDeferredRouteRetryStatusUtc = DateTime.MinValue;
        this.deferredRouteRetryCount = 0;
    }

    internal void ClearRouteStallHistory()
    {
        this.lastRouteStallUtc = DateTime.MinValue;
        this.recentRouteStallCount = 0;
    }

    internal int RegisterRouteStall()
    {
        var now = DateTime.UtcNow;
        if ((now - this.lastRouteStallUtc).TotalSeconds > RouteRepeatedStallWindowSeconds)
        {
            this.recentRouteStallCount = 0;
        }

        this.lastRouteStallUtc = now;
        this.recentRouteStallCount++;
        return this.recentRouteStallCount;
    }

    internal bool TryJumpForUnstuck(string statusMessage)
    {
        var now = DateTime.UtcNow;
        if ((now - this.lastUnstuckJumpUtc).TotalSeconds < RouteUnstuckJumpCooldownSeconds
            || this.routeNavigation.MountingUp
            || this.IsInFlight()
            || this.IsDiving())
        {
            return false;
        }

        if (!ClientInterop.IsActionReady(ActionType.GeneralAction, 2)
            || !ClientInterop.UseAction(ActionType.GeneralAction, 2))
        {
            return false;
        }

        this.lastUnstuckJumpUtc = now;
        this.lastNavigationProgressPosition = this.mainWindow.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
        this.lastNavigationProgressUtc = now;
        this.mainWindow.pluginLog?.Warning(
            "Route unstuck jump triggered; destination={Destination}, flying={Flying}, usesSimpleMove={UsesSimpleMove}, stallCount={StallCount}",
            this.routeNavigation.Destination,
            this.routeNavigation.Flying,
            this.routeNavigation.UsesSimpleMove,
            this.recentRouteStallCount);
        this.mainWindow.SetRouteActionStatus(statusMessage, new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true;
    }
}
