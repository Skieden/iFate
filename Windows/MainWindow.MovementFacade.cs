﻿using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Fates;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private MainWindowAutomationServices? automationServices;

    internal MovementAutomationService MovementAutomation => this.automationServices?.MovementAutomation ?? throw new InvalidOperationException("Movement automation has not been bound.");
    internal RoutePlannerService RoutePlanner => this.automationServices?.RoutePlanner ?? throw new InvalidOperationException("Route planner has not been bound.");
    internal SightingsService Sightings => this.automationServices?.Sightings ?? throw new InvalidOperationException("Sightings service has not been bound.");
    internal NativeCombatService NativeCombat => this.automationServices?.NativeCombat ?? throw new InvalidOperationException("Native combat service has not been bound.");

    internal void BindAutomationServices(MainWindowAutomationServices services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (this.automationServices is not null)
        {
            throw new InvalidOperationException("Automation services have already been bound.");
        }

        this.automationServices = services;
        this.framework.Update += this.OnFrameworkUpdate;
    }

    internal MovementIpc movementIpc => this.MovementAutomation.movementIpc;

    private void UpdateMovementController()
    {
        this.MovementAutomation.UpdateMovementController();
    }

    private void DisposeMovementController()
    {
        this.MovementAutomation.DisposeMovementController();
    }

    private void UpdateManualDismountSuppression()
    {
        this.MovementAutomation.UpdateManualDismountSuppression();
    }

    private void StartRouteToFate(FateViewModel fate, ActivityJournalOrigin origin = ActivityJournalOrigin.Manual, string trigger = "Route requested")
    {
        this.MovementAutomation.StartRouteToFate(fate, origin, trigger);
    }

    private void StartRouteToPosition(string key, uint territoryTypeRowId, Vector3 destination, string name, ActivityJournalOrigin origin = ActivityJournalOrigin.Manual, string trigger = "Route requested")
    {
        this.MovementAutomation.StartRouteToPosition(key, territoryTypeRowId, destination, name, origin, trigger);
    }

    private MovementAutomationService.RouteStartPlan AssessRouteStartPlan(FateViewModel fate)
    {
        return this.MovementAutomation.AssessRouteStartPlan(fate);
    }

    private MovementAutomationService.RouteStartPlan AssessRouteStartPlan(uint territoryTypeRowId, Vector3 destination)
    {
        return this.MovementAutomation.AssessRouteStartPlan(territoryTypeRowId, destination);
    }

    private bool TryBeginRouteTeleport(MovementAutomationService.RouteStartPlan routePlan)
    {
        return this.MovementAutomation.TryBeginRouteTeleport(routePlan);
    }

    private bool ProcessPendingRouteTeleport()
    {
        return this.MovementAutomation.ProcessPendingRouteTeleport();
    }

    private void StopRouteFromUi()
    {
        this.MovementAutomation.StopRouteFromUi();
    }

    private void StopEverythingFromUi(string reason = "Stop requested from UI")
    {
        this.MovementAutomation.StopEverythingFromUi(reason);
    }

    private void EmitStopSnapshot(string source)
    {
        this.MovementAutomation.EmitStopSnapshot(source);
    }

    public void TriggerStopSnapshot(string source = "manual")
    {
        this.MovementAutomation.TriggerStopSnapshot(source);
    }

    private bool ShouldMountForRoute(Vector3 destination, bool preferMount = false)
    {
        return this.MovementAutomation.ShouldMountForRoute(destination, preferMount);
    }

    private float GetMountDistanceThreshold()
    {
        return this.MovementAutomation.GetMountDistanceThreshold();
    }

    private float GetFlightDistanceThreshold()
    {
        return this.MovementAutomation.GetFlightDistanceThreshold();
    }

    private float GetOnFootFlightDistanceThreshold()
    {
        return this.MovementAutomation.GetOnFootFlightDistanceThreshold();
    }

    private float GetShortRouteMountBypassDistance()
    {
        return this.MovementAutomation.GetShortRouteMountBypassDistance();
    }

    private DateTime MarkActiveRouteMountWait(DateTime startedUtc)
    {
        return this.MovementAutomation.MarkActiveRouteMountWait(startedUtc);
    }

    private void ResetActiveRouteMountWait()
    {
        this.MovementAutomation.ResetActiveRouteMountWait();
    }

    private bool ShouldBypassMountUpForShortRoute(IReadOnlyList<Vector3> path, out float routeDistance)
    {
        return this.MovementAutomation.ShouldBypassMountUpForShortRoute(path, out routeDistance);
    }

    private void TryRunConfiguredLifestreamCommand()
    {
        this.MovementAutomation.TryRunConfiguredLifestreamCommand();
    }

    private void RefreshRouteMountChoices()
    {
        this.MovementAutomation.RefreshRouteMountChoices();
    }

    private void UpdateActiveRouteSnapshot()
    {
        this.MovementAutomation.UpdateActiveRouteSnapshot();
    }

    private void EnsureRouteNavigation()
    {
        this.MovementAutomation.EnsureRouteNavigation();
    }

    private MovementAutomationService.RouteQueueAttemptResult TryQueueRouteNavigation(Vector3 destination, string? deferredStatusMessage = null)
    {
        return this.MovementAutomation.TryQueueRouteNavigation(destination, deferredStatusMessage);
    }

    private void ProcessNavigationState()
    {
        this.MovementAutomation.ProcessNavigationState();
    }

    private bool TryCompleteActiveRoute()
    {
        return this.MovementAutomation.TryCompleteActiveRoute();
    }

    private void ProcessArrivalFinalization()
    {
        this.MovementAutomation.ProcessArrivalFinalization();
    }

    private void ApplyNavigationWatchdog()
    {
        this.MovementAutomation.ApplyNavigationWatchdog();
    }

    private bool TryHandleWaypointStagnation(Vector3 playerPosition)
    {
        return this.MovementAutomation.TryHandleWaypointStagnation(playerPosition);
    }

    private void StopMovementInternal(bool clearRoute)
    {
        this.MovementAutomation.StopMovementInternal(clearRoute);
    }

    private void ForceStopAllCombatEngines()
    {
        this.MovementAutomation.ForceStopAllCombatEngines();
    }

    internal void EnsureStopMovement(string caller)
    {
        this.MovementAutomation.EnsureStopMovement(caller);
    }

    private bool TryDeferActiveRouteRetry(Vector3 destination, string statusMessage, bool logWarning = true)
    {
        return this.MovementAutomation.TryDeferActiveRouteRetry(destination, statusMessage, logWarning);
    }

    private void ResetRouteRetryBackoff()
    {
        this.MovementAutomation.ResetRouteRetryBackoff();
    }

    private void ClearRouteStallHistory()
    {
        this.MovementAutomation.ClearRouteStallHistory();
    }

    private int RegisterRouteStall()
    {
        return this.MovementAutomation.RegisterRouteStall();
    }

    private void DisableAutoMove()
    {
        this.MovementAutomation.DisableAutoMove();
    }

    internal bool TryExecuteGameCommand(string command)
    {
        return this.MovementAutomation.TryExecuteGameCommand(command);
    }

    private bool TryJumpForUnstuck(string statusMessage)
    {
        return this.MovementAutomation.TryJumpForUnstuck(statusMessage);
    }

    private void ResetNavigationWork(bool forceStopPlayback = false)
    {
        this.MovementAutomation.ResetNavigationWork(forceStopPlayback);
    }

    private bool TryStartWaypointPlayback(IReadOnlyList<Vector3> waypoints, bool flying, string context)
    {
        return this.MovementAutomation.TryStartWaypointPlayback(waypoints, flying, context);
    }

    private bool TryStartSimpleMoveFallback(Vector3 destination, bool flying, string statusMessage)
    {
        return this.MovementAutomation.TryStartSimpleMoveFallback(destination, flying, statusMessage);
    }

    private bool TryQueueGroundRouteFallback(Vector3 playerPosition, Vector3 destination)
    {
        return this.MovementAutomation.TryQueueGroundRouteFallback(playerPosition, destination);
    }

    private float ResolveFateArrivalThreshold(IFate? liveFate)
    {
        return this.MovementAutomation.ResolveFateArrivalThreshold(liveFate);
    }

    private float ResolveLiveFateInteriorRadius(IFate liveFate)
    {
        return this.MovementAutomation.ResolveLiveFateInteriorRadius(liveFate);
    }

    private float ResolveLiveFateLandingRadius(IFate liveFate)
    {
        return this.MovementAutomation.ResolveLiveFateLandingRadius(liveFate);
    }

    private Vector3 ResolveLiveFateRouteDestination(IFate liveFate)
    {
        return this.MovementAutomation.ResolveLiveFateRouteDestination(liveFate);
    }

    private async Task<List<Vector3>> BuildCombinedPathAsync(Vector3 playerPosition, Vector3 destination, float landingDistance, bool currentlyFlying, CancellationToken cancellationToken)
    {
        return await this.MovementAutomation.BuildCombinedPathAsync(playerPosition, destination, landingDistance, currentlyFlying, cancellationToken);
    }

    private Vector3 ResolveGroundedRouteStartPosition(Vector3 playerPosition, bool currentlyAirborne)
    {
        return this.MovementAutomation.ResolveGroundedRouteStartPosition(playerPosition, currentlyAirborne);
    }

    private string DescribeRouteMode(
        float horizontalDistance,
        float mountDistanceThreshold,
        float flightDistanceThreshold,
        bool canMount,
        bool flightEligible,
        string flightReason,
        bool flying,
        bool mountingUp,
        bool directOnly,
        float landingDistance)
    {
        return this.MovementAutomation.DescribeRouteMode(horizontalDistance, mountDistanceThreshold, flightDistanceThreshold, canMount, flightEligible, flightReason, flying, mountingUp, directOnly, landingDistance);
    }

    private bool ShouldFly(Vector3 destination, float horizontalDistance, out string reason)
    {
        return this.MovementAutomation.ShouldFly(destination, horizontalDistance, out reason);
    }

    private void TryTriggerSprintIfNeeded(IReadOnlyList<Vector3> waypoints, bool flying)
    {
        this.MovementAutomation.TryTriggerSprintIfNeeded(waypoints, flying);
    }

    private bool TryUseSprint()
    {
        return this.MovementAutomation.TryUseSprint();
    }

    private void TryMaintainSprintWhileRouting()
    {
        this.MovementAutomation.TryMaintainSprintWhileRouting();
    }

    private void HardResetAutomationStateAfterStop()
    {
        this.MovementAutomation.HardResetAutomationStateAfterStop();
    }

    private bool CanMount()
    {
        return this.MovementAutomation.CanMount();
    }

    private bool TryMountUp()
    {
        return this.MovementAutomation.TryMountUp();
    }

    private bool TryDismount()
    {
        return this.MovementAutomation.TryDismount();
    }

    private bool IsMountUnlocked(uint mountId)
    {
        return this.MovementAutomation.IsMountUnlocked(mountId);
    }

    private bool IsMounted()
    {
        return this.MovementAutomation.IsMounted();
    }

    internal bool IsMountedOrMounting()
    {
        return this.MovementAutomation.IsMountedOrMounting();
    }

    private bool IsMountingTransitionActive()
    {
        return this.MovementAutomation.IsMountingTransitionActive();
    }

    internal bool IsInFlight()
    {
        return this.MovementAutomation.IsInFlight();
    }

    internal bool IsDiving()
    {
        return this.MovementAutomation.IsDiving();
    }

}
