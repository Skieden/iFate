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
    internal void ResetNavigationWork(bool forceStopPlayback = false)
    {
        var pendingTask = this.routeNavigation.Task;
        var cancellation = this.routeNavigation.Cancellation;

        var preservePlayback = !forceStopPlayback
            && (this.movementIpc.IsPathRunning()
                || this.movementIpc.IsSimpleMovePathfindInProgress()
                || this.routeNavigation.PlaybackStartedUtc != DateTime.MinValue);

        if (!preservePlayback)
        {
            try
            {
                cancellation?.Cancel();
            }
            catch
            {
            }

            if (pendingTask is not null)
            {
                _ = pendingTask.ContinueWith(
                    completedTask =>
                    {
                        _ = completedTask.Exception;
                        cancellation?.Dispose();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
            else
            {
                cancellation?.Dispose();
            }

            this.routeNavigation = new RouteNavigationState();
            this.movementIpc.CancelAllPathfinds();
            this.EnsureStopMovement("MainWindow.Movement (ResetNavigationWork)");
        }
        else
        {
            // Playback is already running. Preserve the running path and avoid cancelling
            // the active movement; clear only the transient task/cancellation references
            // so other logic doesn't try to reuse them.
            if (pendingTask is not null)
            {
                _ = pendingTask.ContinueWith(
                    completedTask =>
                    {
                        _ = completedTask.Exception;
                        cancellation?.Dispose();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }

            this.routeNavigation.Task = null;
            this.routeNavigation.Cancellation = null;
        }
    }

    internal bool TryStartWaypointPlayback(IReadOnlyList<Vector3> waypoints, bool flying, string context)
    {
        if (waypoints.Count == 0)
        {
            return false;
        }

        if (!this.movementIpc.MoveTo(waypoints, flying))
        {
            var activeWaypoints = this.movementIpc.ListWaypoints();
            if (activeWaypoints.Count == 0 && !this.movementIpc.IsPathRunning())
            {
                return false;
            }

            this.mainWindow.pluginLog?.Warning(
                "vnavmesh accepted {Context} playback after a false-negative start result; flying={Flying}, activeWaypoints={WaypointCount}",
                context,
                flying,
                activeWaypoints.Count);
        }

        this.lastNavigationProgressPosition = this.mainWindow.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
        this.lastNavigationProgressUtc = DateTime.UtcNow;
        this.routeNavigation.PlaybackStartedUtc = DateTime.UtcNow;
        this.routeNavigation.LastObservedWaypoint = null;
        this.routeNavigation.LastObservedWaypointDistance2D = 0f;
        this.routeNavigation.LastObservedWaypointUtc = DateTime.MinValue;
        this.mainWindow.pluginLog?.Information(
            "Started route playback; context={Context}, flying={Flying}, mountingUp={MountingUp}, waypointCount={WaypointCount}",
            context,
            flying,
            this.routeNavigation.MountingUp,
            waypoints.Count);
        this.TryTriggerSprintIfNeeded(waypoints, flying);
        return true;
    }

    internal bool TryStartSimpleMoveFallback(Vector3 destination, bool flying, string statusMessage)
    {
        var mountingUp = flying && !this.IsMounted() && !this.IsDiving();
        var simpleMoveFlying = flying && !mountingUp;
        if (!this.movementIpc.PathfindAndMoveTo(destination, simpleMoveFlying))
        {
            return false;
        }

        this.routeNavigation = new RouteNavigationState
        {
            Destination = destination,
            Flying = flying,
            MountingUp = mountingUp,
            Direct = true,
            Stage = RouteNavigationStage.Done,
            UsesSimpleMove = true,
        };
        this.lastRouteKickUtc = DateTime.UtcNow;
        this.lastNavigationProgressPosition = this.mainWindow.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
        this.lastNavigationProgressUtc = DateTime.UtcNow;
        this.routeNavigation.PlaybackStartedUtc = DateTime.UtcNow;
        this.routeNavigation.LastObservedWaypoint = null;
        this.routeNavigation.LastObservedWaypointDistance2D = 0f;
        this.routeNavigation.LastObservedWaypointUtc = DateTime.MinValue;
        this.mainWindow.pluginLog?.Warning(
            "Using SimpleMove fallback; destination={Destination}, flying={Flying}, mountingUp={MountingUp}",
            destination,
            flying,
            mountingUp);
        this.mainWindow.SetRouteActionStatus(statusMessage, new Vector4(0.95f, 0.78f, 0.34f, 1f));
        if (!simpleMoveFlying)
        {
            this.TryTriggerSprintIfNeeded([destination], flying: false);
        }

        return true;
    }

    internal bool TryQueueGroundRouteFallback(Vector3 playerPosition, Vector3 destination)
    {
        var retryCancellation = new CancellationTokenSource();
        var groundStart = this.ResolveGroundedRouteStartPosition(playerPosition, currentlyAirborne: false);
        var retryTask = this.QueuePathfindRequest(groundStart, destination, flying: false, retryCancellation.Token);
        if (retryTask is null)
        {
            retryCancellation.Dispose();
            return false;
        }

        this.routeNavigation.Flying = false;
        this.routeNavigation.MountingUp = false;
        this.routeNavigation.Direct = true;
        this.routeNavigation.Stage = RouteNavigationStage.FallbackGround;
        this.routeNavigation.Task = retryTask;
        this.routeNavigation.Cancellation = retryCancellation;
        this.routeNavigation.LandSwitchWaypointCount = 0;
        this.mainWindow.pluginLog?.Warning(
            "Flying route request produced no path while grounded; retrying a ground route from {Start} to {Destination}.",
            groundStart,
            destination);
        this.mainWindow.SetRouteActionStatus("I couldn't get a flight route from the teleport point, so I'm retrying on foot.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true;
    }

    private Task<List<Vector3>> QueuePathfindRequest(Vector3 start, Vector3 destination, bool flying, CancellationToken cancellationToken)
        => Task.Run(
            async () =>
            {
                var pathTask = flying ? this.FindFarmingFlightAsync(start, destination, cancellationToken) : this.movementIpc.PathfindCancelable(start, destination, false, cancellationToken);
                if (pathTask is null)
                {
                    return [];
                }

                return await pathTask.WaitAsync(TimeSpan.FromSeconds(12), cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);

    private Task<List<Vector3>> QueueCombinedPathRequest(Vector3 start, Vector3 destination, float landingDistance, bool currentlyAirborne, CancellationToken cancellationToken)
        => Task.Run(
            () => this.BuildCombinedPathAsync(start, destination, landingDistance, currentlyAirborne, cancellationToken),
            cancellationToken);

}
