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
    private readonly LandingRecoveryPolicy landingRecovery = new();
    private bool alternativeLandingOwned;
    internal void ProcessNavigationState()
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(10d);

        if (this.routeNavigation.Destination == Vector3.Zero)
        {
            return;
        }

        if (this.routeNavigation.Flying && this.routeNavigation.Stage == RouteNavigationStage.Done && this.routeNavigation.LandSwitchWaypointCount > 0 && !this.IsDiving())
        {
            var queuedWaypoints = this.movementIpc.ListWaypoints();
            if (queuedWaypoints.Count > 0 && queuedWaypoints.Count < this.routeNavigation.LandSwitchWaypointCount)
            {
                this.EnsureStopMovement("MainWindow.Movement (LandingHandoff)");

                if (this.TryStartWaypointPlayback(queuedWaypoints, false, "landing handoff"))
                {
                    this.routeNavigation.Flying = false;
                    this.TryDismount();
                }
                else if (this.TryStartSimpleMoveFallback(this.routeNavigation.Destination, false, "The landing handoff didn't stick, so I switched to SimpleMove."))
                {
                    this.routeNavigation.Flying = false;
                    this.routeNavigation.LandSwitchWaypointCount = 0;
                    this.TryDismount();
                }
                else
                {
                    this.StopMovementInternal(clearRoute: true);
                    this.mainWindow.SetRouteActionStatus("The landing handoff didn't stick.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                    return;
                }
            }
        }

        if (this.routeNavigation.Flying && this.routeNavigation.MountingUp && this.IsMounted())
        {
            if (this.routeNavigation.UsesSimpleMove)
            {
                this.routeNavigation.MountingUp = false;
                this.EnsureStopMovement("MainWindow.Movement (MountingUp.SimpleMove)");

                if (!this.movementIpc.PathfindAndMoveTo(this.routeNavigation.Destination, true))
                {
                    this.StopMovementInternal(clearRoute: true);
                    this.mainWindow.SetRouteActionStatus("I mounted up, but couldn't restart the flying route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                    return;
                }

                this.lastRouteKickUtc = DateTime.UtcNow;
                this.lastNavigationProgressPosition = this.mainWindow.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
                this.lastNavigationProgressUtc = DateTime.UtcNow;
                return;
            }

            var destination = this.routeNavigation.Destination;
            this.EnsureStopMovement("MainWindow.Movement (MountingUp.Requeue)");
            this.routeNavigation.MountingUp = false;
            this.mainWindow.pluginLog?.Information("Mount-up completed; re-queuing flight route from current position to {Destination}", destination);
            var queueResult = this.TryQueueRouteNavigation(destination, "Mounted up, and I'm waiting to re-queue the flight path.");
            if (queueResult == RouteQueueAttemptResult.Failed)
            {
                // Try a graceful recovery before nuking the active route.
                // Prefer a SimpleMove fallback; if that fails, defer retry with backoff.
                if (this.TryStartSimpleMoveFallback(destination, true, "I mounted up but couldn't re-queue the flying route; switching to SimpleMove."))
                {
                    this.mainWindow.pluginLog?.Information("Mounted up but re-queue failed; switched to SimpleMove fallback for {Destination}", destination);
                    return;
                }

                if (this.TryDeferActiveRouteRetry(destination, "I mounted up but couldn't re-queue the flying route; deferring retry."))
                {
                    this.mainWindow.pluginLog?.Warning("Mounted up but re-queue failed; deferred retry for {Destination}", destination);
                    return;
                }

                this.StopMovementInternal(clearRoute: true);
                this.mainWindow.SetRouteActionStatus("I mounted up, but couldn't queue the flying route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            }

            return;
        }

        if (this.routeNavigation.Task is null || !this.routeNavigation.Task.IsCompleted)
        {
            return;
        }

        var completedTask = this.routeNavigation.Task;
        var cancellation = this.routeNavigation.Cancellation;
        this.routeNavigation.Task = null;
        this.routeNavigation.Cancellation = null;

        List<Vector3> path;
        try
        {
            using (this.mainWindow.ProfileRuntimeScope("ProcessNavigationState.ResolvePathTask", 6d, reportWarning: false))
            {
                path = completedTask.GetAwaiter().GetResult();
            }
        }
        catch (OperationCanceledException)
        {
            cancellation?.Dispose();
            return;
        }
        catch (Exception ex)
        {
            cancellation?.Dispose();
            this.StopMovementInternal(clearRoute: true);
            this.mainWindow.SetRouteActionStatus($"Path generation failed: {ex.Message}", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        cancellation?.Dispose();

        if (path.Count == 0)
        {
            if (!this.routeNavigation.Direct && this.routeNavigation.Stage == RouteNavigationStage.Combined)
            {
                var localPlayer = this.mainWindow.objectTable.LocalPlayer;
                if (localPlayer is null)
                {
                    this.ResetNavigationWork();
                    return;
                }

                var retryCancellation = new CancellationTokenSource();
                var retryTask = this.QueuePathfindRequest(localPlayer.Position, this.routeNavigation.Destination, this.routeNavigation.Flying, retryCancellation.Token);
                if (retryTask is null)
                {
                    retryCancellation.Dispose();
                    this.StopMovementInternal(clearRoute: true);
                    this.mainWindow.SetRouteActionStatus("I couldn't build the staged route, and there isn't a direct fallback available.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                    return;
                }

                this.routeNavigation.Direct = true;
                this.routeNavigation.Stage = RouteNavigationStage.FallbackDirect;
                this.routeNavigation.Task = retryTask;
                this.routeNavigation.Cancellation = retryCancellation;
                return;
            }

            var groundedPlayer = this.mainWindow.objectTable.LocalPlayer;
            if (this.routeNavigation.Flying
                && groundedPlayer is not null
                && !this.IsInFlight()
                && !this.IsDiving()
                && this.routeNavigation.Stage != RouteNavigationStage.FallbackGround
                && this.TryQueueGroundRouteFallback(groundedPlayer.Position, this.routeNavigation.Destination))
            {
                return;
            }

            // Try simple-move fallback before giving up entirely.
            if (this.TryStartSimpleMoveFallback(this.routeNavigation.Destination, this.routeNavigation.Flying, "Couldn't find a route; switching to SimpleMove fallback."))
            {
                return;
            }

            // If SimpleMove didn't stick, defer a retry using the existing backoff mechanism.
            if (this.TryDeferActiveRouteRetry(this.routeNavigation.Destination, "Couldn't find a route; deferring retry."))
            {
                return;
            }

            this.StopMovementInternal(clearRoute: true);
            this.mainWindow.SetRouteActionStatus("I couldn't find a route to that FATE.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (!this.routeNavigation.Direct && this.routeNavigation.Stage == RouteNavigationStage.Combined)
        {
            var landingMarker = path[^1];
            path.RemoveAt(path.Count - 1);
            if (path.Count == 0)
            {
                this.StopMovementInternal(clearRoute: true);
                this.mainWindow.SetRouteActionStatus("The staged route came back with a bad landing path.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                return;
            }

            var markerIndex = path.FindLastIndex(point => point == landingMarker);
            if (this.mainWindow.configuration.MovementRouting == MovementRoutingKind.StagedObjectiveHandoff)
            {
                var landingCutIndex = markerIndex < 0 ? path.Count - 1 : markerIndex;
                path = path.GetRange(0, landingCutIndex + 1);
                this.routeNavigation.LandSwitchWaypointCount = 0;
                this.mainWindow.pluginLog?.Information(
                    "Using staged objective handoff routing; truncated the combined route at the landing handoff with {WaypointCount} waypoints.",
                    path.Count);
            }
            else
            {
                this.routeNavigation.LandSwitchWaypointCount = markerIndex < 0 ? 1 : Math.Max(1, path.Count - markerIndex);
            }

            this.routeNavigation.Stage = RouteNavigationStage.Done;
        }
        else
        {
            this.routeNavigation.Stage = RouteNavigationStage.Done;
            this.routeNavigation.LandSwitchWaypointCount = 0;
        }

        if (this.ShouldBypassMountUpForShortRoute(path, out var routeDistance))
        {
            var bypassThreshold = this.GetShortRouteMountBypassDistance();
            this.routeNavigation.Flying = false;
            this.routeNavigation.MountingUp = false;
            this.routeNavigation.Direct = true;
            this.routeNavigation.LandSwitchWaypointCount = 0;
            this.mainWindow.pluginLog?.Information(
                "Short route bypassed mount-up; routeDistance={RouteDistance:0.0}, threshold={Threshold:0.0}, destination={Destination}",
                routeDistance,
                bypassThreshold,
                this.routeNavigation.Destination);
            this.mainWindow.SetRouteActionStatus("This route is short enough to just stay on foot.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }

        if (this.movementIpc.IsPathRunning())
        {
            RemoveWaypointsBehindPlayer(path, this.mainWindow.objectTable.LocalPlayer?.Position ?? Vector3.Zero);
        }

        this.EnsureStopMovement("MainWindow.Movement (StartWaypointPlayback)");
        if (!this.TryStartWaypointPlayback(path, this.routeNavigation.Flying && !this.routeNavigation.MountingUp, "initial route"))
        {
            if (!this.TryStartSimpleMoveFallback(this.routeNavigation.Destination, this.routeNavigation.Flying, "The generated waypoint list didn't stick, so I switched to SimpleMove."))
            {
                this.StopMovementInternal(clearRoute: true);
                this.mainWindow.SetRouteActionStatus("The generated waypoint list didn't stick.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            }

            return;
        }
    }

    internal bool TryCompleteActiveRoute()
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        if (this.activeRoute is null)
        {
            return false;
        }

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return false;
        }

        if (this.activeRoute.Kind == RouteAutomationKind.Position)
        {
            if (this.mainWindow.clientState.TerritoryType != this.activeRoute.TerritoryTypeRowId
                || Vector3.Distance(localPlayer.Position, this.activeRoute.Destination) > 3f) return false;
            var name = this.activeRoute.FateName;
            this.StopMovementInternal(clearRoute: true);
            this.mainWindow.SetRouteActionStatus($"Arrived at {name}.", new Vector4(.44f, .86f, .58f, 1));
            return true;
        }
        var liveFate = this.mainWindow.GetLiveFateByKey(this.activeRoute.FateKey);
        var horizontalDistance = Vector2.Distance(localPlayer.Position.ToVector2(), this.activeRoute.Destination.ToVector2());
        var verticalDistance = Math.Abs(localPlayer.Position.Y - this.activeRoute.Destination.Y);
        var arrivalThreshold = this.ResolveFateArrivalThreshold(liveFate);
        if (horizontalDistance > arrivalThreshold || verticalDistance > 30f)
        {
            return false;
        }

        if (liveFate is null)
        {
            if ((DateTime.UtcNow - this.activeRoute.LastLiveFateUtc).TotalSeconds >= MainWindow.RouteMissingLiveFateGraceSeconds)
            {
                this.mainWindow.EnterAutomationSafetyLockout(
                    $"Stopped arrival for {this.activeRoute.FateName}; that FATE is no longer active.",
                    this.activeRoute.FateName);
                return true;
            }

            return false;
        }

        this.mainWindow.pluginLog?.Information(
            "Entered arrival finalization for {FateName}; mounted={Mounted}, inFlight={InFlight}, diving={Diving}",
            this.activeRoute.FateName,
            this.IsMounted(),
            this.IsInFlight(),
            this.IsDiving());
        this.activeArrival = new ActiveArrivalState(
            this.activeRoute.FateKey,
            liveFate.Name.ToString(),
            liveFate.TerritoryType.RowId,
            this.ResolveLiveFateRouteDestination(liveFate),
            DateTime.UtcNow);
        this.landingRecovery.Reset();
        this.alternativeLandingOwned = false;
        this.activeRoute = null;
        this.ResetRouteRetryBackoff();
        this.ResetNavigationWork();
        this.lastArrivalActionUtc = DateTime.MinValue;
        this.lastArrivalLandingRequestUtc = DateTime.MinValue;
        this.lastArrivalLandingPoint = Vector3.Zero;
        this.ProcessArrivalFinalization();
        return true;
    }

    internal void ProcessArrivalFinalization()
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        if (this.activeArrival is null)
        {
            this.landingRecovery.Reset();
            return;
        }

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return;
        }

        var liveFate = this.mainWindow.GetLiveFateByKey(this.activeArrival.FateKey);
        if (liveFate is null)
        {
            if ((DateTime.UtcNow - this.activeArrival.LastLiveFateUtc).TotalSeconds >= MainWindow.RouteMissingLiveFateGraceSeconds)
            {
                this.mainWindow.EnterAutomationSafetyLockout(
                    $"Stopped arrival automation for {this.activeArrival.FateName}; that FATE is no longer active.",
                    this.activeArrival.FateName);
                return;
            }
        }
        else
        {
            this.activeArrival = this.activeArrival with
            {
                FateName = liveFate.Name.ToString(),
                TerritoryTypeRowId = liveFate.TerritoryType.RowId,
                Destination = this.ResolveLiveFateRouteDestination(liveFate),
                LastLiveFateUtc = DateTime.UtcNow,
            };
        }

        if (!this.IsMountedOrMounting() && !this.IsInFlight() && !this.IsDiving())
        {
            if (this.alternativeLandingOwned) this.EnsureStopMovement("Arrival alternate landing completed");
            this.alternativeLandingOwned = false;
            this.landingRecovery.Reset();
            var arrival = this.activeArrival;
            var arrivedName = arrival.FateName;
            this.activeArrival = null;
            this.lastArrivalLandingRequestUtc = DateTime.MinValue;
            this.lastArrivalLandingPoint = Vector3.Zero;
            this.DisableAutoMove();
            var armedInteraction = liveFate is not null && this.mainWindow.BeginFateInteractionAutomation(arrival);
            this.mainWindow.SetRouteActionStatus(
                armedInteraction
                    ? $"Reached {arrivedName}, and I'm ready to handle the arrival prompt."
                    : $"Reached {arrivedName}, but I'm waiting for the live FATE to show up first.",
                new Vector4(0.44f, 0.86f, 0.58f, 1f));
            return;
        }

        if (this.routeNavigation.Task is not null)
        {
            this.ResetNavigationWork();
        }

        if ((this.IsInFlight() || this.IsDiving()) && liveFate is not null)
        {
            if (this.landingRecovery.NeedsAlternative(localPlayer.Position, DateTime.UtcNow))
            {
                this.landingRecovery.Attempted(DateTime.UtcNow);
                if (this.alternativeLandingOwned) this.EnsureStopMovement("Arrival alternate landing replan");
                this.alternativeLandingOwned = false;
                if (this.movementIpc.IsVnavmeshReady())
                {
                    // Bounded radial probes. Require a landable floor and a ground mesh point inside the event.
                    for (var probe = 0; probe < 8; probe++)
                    {
                        var angle = (probe + this.landingRecovery.Attempts) * MathF.PI / 4;
                        var radius = Math.Min(liveFate.Radius * .65f, 5 + this.landingRecovery.Attempts * 3);
                        var candidate = liveFate.Position + new Vector3(MathF.Cos(angle) * radius, 20, MathF.Sin(angle) * radius);
                        var floor = this.movementIpc.PointOnFloor(candidate, allowUnlandable: false, verticalSearch: 2);
                        if (floor is not { } point || !FateRuntimePolicy.IsFinite(point)
                            || Vector2.Distance(new(point.X, point.Z), new(liveFate.Position.X, liveFate.Position.Z)) > liveFate.Radius - 1
                            || Vector3.DistanceSquared(point, this.lastArrivalLandingPoint) < 4) continue;
                        var mesh = this.movementIpc.NearestPoint(point, 2, 3);
                        if (mesh is null || Vector3.DistanceSquared(mesh.Value, point) > 4) continue;
                        if (this.movementIpc.IsPathRunning() || this.movementIpc.IsSimpleMovePathfindInProgress()) break;
                        if (!this.movementIpc.PathfindAndMoveTo(point, flying: true)) continue;
                        this.lastArrivalLandingPoint = point;
                        this.lastArrivalLandingRequestUtc = DateTime.UtcNow;
                        this.alternativeLandingOwned = true;
                        this.mainWindow.pluginLog.Information("Landing made no progress for five seconds; trying alternate landable point {Point} at {Fate}.", point, liveFate.Name.ToString());
                        break;
                    }
                }
            }
            if (this.landingRecovery.Exhausted && !this.alternativeLandingOwned)
            {
                this.mainWindow.EnterAutomationSafetyLockout("No viable landing spot after bounded recovery; automation stopped.", this.activeArrival.FateName);
                return;
            }
            if (this.alternativeLandingOwned && (this.movementIpc.IsPathRunning() || this.movementIpc.IsSimpleMovePathfindInProgress()))
            {
                this.mainWindow.SetRouteActionStatus($"Seeking alternate landing spot at {this.activeArrival.FateName}.", new Vector4(.84f, .76f, .5f, 1));
                return;
            }
            this.alternativeLandingOwned = false;
        }

        if (this.movementIpc.IsPathRunning() || this.movementIpc.IsSimpleMovePathfindInProgress())
        {
            this.EnsureStopMovement("MainWindow.Movement (ArrivalFinalize path stop)");
            this.mainWindow.SetRouteActionStatus($"Near {this.activeArrival.FateName}; stopping the route so I can land.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }

        if ((DateTime.UtcNow - this.lastArrivalActionUtc).TotalSeconds < ArrivalActionCooldownSeconds)
        {
            return;
        }

        this.lastArrivalActionUtc = DateTime.UtcNow;

        if (this.IsInFlight() || this.IsDiving() || this.IsMounted())
        {
            this.EnsureStopMovement("MainWindow.Movement (ArrivalFinalize)");

            if (this.TryDismount())
            {
                this.mainWindow.pluginLog?.Information("Finalizing arrival for {FateName}; forcing immediate landing/dismount.", this.activeArrival.FateName);
            }

            this.mainWindow.SetRouteActionStatus($"Near {this.activeArrival.FateName}; forcing the landing now.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        this.mainWindow.SetRouteActionStatus($"Near {this.activeArrival.FateName}; waiting to finish the dismount.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }
}
