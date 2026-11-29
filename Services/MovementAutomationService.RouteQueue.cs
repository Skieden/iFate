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
    internal void UpdateActiveRouteSnapshot()
    {
        if (this.activeRoute is null)
        {
            return;
        }

        var liveFate = this.mainWindow.GetLiveFateByKey(this.activeRoute.FateKey);
        if (liveFate is null)
        {
            return;
        }

        this.activeRoute = this.activeRoute with
        {
            FateName = liveFate.Name.ToString(),
            TerritoryTypeRowId = liveFate.TerritoryType.RowId,
            Destination = this.ResolveLiveFateRouteDestination(liveFate),
            LastLiveFateUtc = DateTime.UtcNow,
        };
    }

    internal void EnsureRouteNavigation()
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        if (this.activeRoute is null || this.activeRouteTeleport is not null || !this.mainWindow.configuration.UseNavigation)
        {
            return;
        }

        if (this.mainWindow.clientState.TerritoryType != this.activeRoute.TerritoryTypeRowId)
        {
            return;
        }

        if (this.routeNavigation.Task is not null || this.movementIpc.IsPathRunning())
        {
            return;
        }

        if (this.routeNavigation.UsesSimpleMove && this.movementIpc.IsSimpleMovePathfindInProgress())
        {
            return;
        }

        var now = DateTime.UtcNow;
        if (now < this.deferredRouteRetryUtc)
        {
            return;
        }

        if ((now - this.lastRouteKickUtc).TotalMilliseconds < 500d)
        {
            return;
        }

        this.lastRouteKickUtc = now;
        _ = this.TryQueueRouteNavigation(this.activeRoute.Destination, "Waiting to queue the route while vnavmesh becomes ready.");
    }

    internal RouteQueueAttemptResult TryQueueRouteNavigation(Vector3 destination, string? deferredStatusMessage = null)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(10d, $"destination={destination}");

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return RouteQueueAttemptResult.Failed;
        }

        IFate? liveRouteFate = null;
        if (this.activeRoute is { } activeRoute)
        {
            liveRouteFate = this.mainWindow.GetLiveFateByKey(activeRoute.FateKey);
            if (liveRouteFate is not null)
            {
                destination = this.ResolveLiveFateRouteDestination(liveRouteFate);
                this.activeRoute = activeRoute with
                {
                    FateName = liveRouteFate.Name.ToString(),
                    TerritoryTypeRowId = liveRouteFate.TerritoryType.RowId,
                    Destination = destination,
                    LastLiveFateUtc = DateTime.UtcNow,
                };
            }
        }

        if (!this.movementIpc.IsVnavmeshReady())
        {
            if (!string.IsNullOrWhiteSpace(deferredStatusMessage)
                && this.TryDeferActiveRouteRetry(destination, deferredStatusMessage, logWarning: false))
            {
                return RouteQueueAttemptResult.Deferred;
            }

            this.mainWindow.SetRouteActionStatus("vnavmesh isn't ready yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return RouteQueueAttemptResult.Failed;
        }

        this.ResetNavigationWork(forceStopPlayback: true);

        var horizontalDistance = Vector2.Distance(localPlayer.Position.ToVector2(), destination.ToVector2());
        var mountDistanceThreshold = this.GetMountDistanceThreshold();
        var flightDistanceThreshold = this.GetFlightDistanceThreshold();
        var currentlyAirborne = this.IsInFlight() || this.IsDiving();
        var allowMount = !this.mainWindow.configuration.ForceWalking && !this.suppressAutoMountForCurrentRoute;
        var canMount = this.CanMount();
        var flightReason = "ground-only: walking requested";
        var flightEligible = allowMount && this.ShouldFly(destination, horizontalDistance, out flightReason);
        var shouldMount = allowMount && (flightEligible || this.ShouldMountForRoute(destination, false));
        if (shouldMount && !this.IsMounted() && !this.IsDiving())
        {
            var started = this.MarkActiveRouteMountWait(DateTime.UtcNow);
            if ((DateTime.UtcNow - started).TotalSeconds < RouteTeleportMountWaitSeconds)
            {
                if (!this.IsMountedOrMounting() && this.CanMount()) this.TryMountUp();
                this.mainWindow.SetRouteActionStatus("Mounting before travel; walking fallback after the mount deadline.", new Vector4(.84f, .76f, .50f, 1));
                return RouteQueueAttemptResult.Failed;
            }
            this.suppressAutoMountForCurrentRoute = true;
            flightEligible = false;
            flightReason = "ground-only: mount deadline reached";
        }
        if (this.IsMounted()) this.ResetActiveRouteMountWait();
        var shouldFly = flightEligible;
        if (this.IsDiving())
        {
            shouldFly = true;
        }

        var cancellation = new CancellationTokenSource();
        var landingDistance = Math.Max(0f, this.mainWindow.configuration.LandingDistance);
        if (liveRouteFate is not null)
        {
            landingDistance = this.ResolveLiveFateLandingRadius(liveRouteFate);
        }

        var directOnly = !shouldFly || landingDistance <= 0f || this.IsDiving();
        var pathStart = this.ResolveGroundedRouteStartPosition(localPlayer.Position, currentlyAirborne);
        var playerPosition = localPlayer.Position;
        Task<List<Vector3>>? task;
        using (this.mainWindow.ProfileRuntimeScope("TryQueueRouteNavigation.PathRequest", 8d, $"flying={shouldFly}, directOnly={directOnly}", reportWarning: false))
        {
            task = directOnly
                ? this.QueuePathfindRequest(pathStart, destination, shouldFly, cancellation.Token)
                : this.QueueCombinedPathRequest(playerPosition, destination, landingDistance, currentlyAirborne, cancellation.Token);
        }

        if (task is null)
        {
            cancellation.Dispose();
            if (!string.IsNullOrWhiteSpace(deferredStatusMessage)
                && this.TryDeferActiveRouteRetry(destination, deferredStatusMessage))
            {
                return RouteQueueAttemptResult.Deferred;
            }

            this.mainWindow.SetRouteActionStatus("I couldn't queue a path request with vnavmesh.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return RouteQueueAttemptResult.Failed;
        }

        this.ResetRouteRetryBackoff();
        var mountingUp = shouldFly && !this.IsMounted() && !this.IsDiving();
        this.routeNavigation = new RouteNavigationState
        {
            Destination = destination,
            Flying = shouldFly,
            MountingUp = mountingUp,
            Direct = directOnly,
            Stage = directOnly ? RouteNavigationStage.Done : RouteNavigationStage.Combined,
            Task = task,
            Cancellation = cancellation,
        };
        var routeModeReason = this.DescribeRouteMode(horizontalDistance, mountDistanceThreshold, flightDistanceThreshold, canMount, flightEligible, flightReason, this.routeNavigation.Flying, this.routeNavigation.MountingUp, this.routeNavigation.Direct, landingDistance);
        this.mainWindow.pluginLog?.Information(
            "Queued route to {Destination}; routing={Routing}, flying={Flying}, mountingUp={MountingUp}, direct={Direct}, modeReason={ModeReason}",
            destination,
            MainWindow.GetMovementRoutingDisplayName(this.mainWindow.configuration.MovementRouting),
            this.routeNavigation.Flying,
            this.routeNavigation.MountingUp,
            this.routeNavigation.Direct,
            routeModeReason);
        this.mainWindow.SetRouteActionStatus(
            this.activeRoute is { } route
                ? $"Route queued to {route.FateName}."
                : "Route queued.",
            new Vector4(0.44f, 0.86f, 0.58f, 1f));

        return RouteQueueAttemptResult.Queued;
    }
}
