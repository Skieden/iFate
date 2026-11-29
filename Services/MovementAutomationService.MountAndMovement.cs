using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using iFate.Services;
using iFate.Services.Combat;
using iFate.Windows;
using Lumina.Excel.Sheets;

namespace iFate.Services;

partial class MovementAutomationService
{
    internal bool ShouldMountForRoute(Vector3 destination, bool preferMount = false)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        if (this.mainWindow.configuration.ForceWalking)
        {
            return false;
        }

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return false;
        }

        var horizontalDistance = Vector2.Distance(localPlayer.Position.ToVector2(), destination.ToVector2());
        return horizontalDistance >= this.GetMountDistanceThreshold()
            || preferMount && horizontalDistance >= ShortRouteMountBypassMinimumDistance;
    }

    internal float GetMountDistanceThreshold()
        => Math.Max(5f, this.mainWindow.configuration.MountUpDistance);

    internal float GetFlightDistanceThreshold()
        => Math.Max(5f, this.mainWindow.configuration.FlightBiasDistance);

    internal float GetOnFootFlightDistanceThreshold()
        => Math.Max(this.GetFlightDistanceThreshold(), this.GetMountDistanceThreshold());

    internal float GetShortRouteMountBypassDistance()
        => Math.Max(ShortRouteMountBypassMinimumDistance, this.GetMountDistanceThreshold() * 2f);

    internal DateTime MarkActiveRouteMountWait(DateTime startedUtc)
    {
        if (this.activeRoute is not { } activeRoute)
        {
            return startedUtc;
        }

        if (activeRoute.MountUnavailableSinceUtc != DateTime.MinValue)
        {
            return activeRoute.MountUnavailableSinceUtc;
        }

        this.activeRoute = activeRoute with { MountUnavailableSinceUtc = startedUtc };
        return startedUtc;
    }

    internal void ResetActiveRouteMountWait()
    {
        if (this.activeRoute is not { } activeRoute || activeRoute.MountUnavailableSinceUtc == DateTime.MinValue)
        {
            return;
        }

        this.activeRoute = activeRoute with { MountUnavailableSinceUtc = DateTime.MinValue };
    }

    internal bool ShouldBypassMountUpForShortRoute(IReadOnlyList<Vector3> path, out float routeDistance)
    {
        routeDistance = 0f;

        if (this.activeRoute?.Kind == RouteAutomationKind.Fate)
        {
            return false;
        }

        if (!this.mainWindow.configuration.MoveWhileMounting
            || !this.routeNavigation.MountingUp
            || this.IsMounted()
            || this.IsDiving())
        {
            return false;
        }

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return false;
        }

        routeDistance = CalculateRemainingRouteDistance(localPlayer.Position, path);
        return routeDistance <= this.GetShortRouteMountBypassDistance();
    }

    internal void TryRunConfiguredLifestreamCommand()
    {
        using var activityScope = this.mainWindow.PushActivityContext(ActivityJournalOrigin.Manual, "Lifestream");
        this.mainWindow.RecordManualActivity("Lifestream", "Run command requested", this.mainWindow.configuration.LifestreamCommand);
        if (string.IsNullOrWhiteSpace(this.mainWindow.configuration.LifestreamCommand))
        {
            this.mainWindow.SetRouteActionStatus("No Lifestream command is set.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (this.movementIpc.ExecuteLifestreamCommand(this.mainWindow.configuration.LifestreamCommand))
        {
            this.mainWindow.SetRouteActionStatus("Ran the configured Lifestream command.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
        }
        else
        {
            this.mainWindow.SetRouteActionStatus("I couldn't run the Lifestream command.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
        }
    }

    internal void RefreshRouteMountChoices()
    {
        if ((DateTime.UtcNow - this.lastRouteMountRefreshUtc).TotalSeconds < 5d)
        {
            return;
        }

        this.lastRouteMountRefreshUtc = DateTime.UtcNow;
        this.routeMountChoices.Clear();
        this.routeMountChoices.Add(new RouteMountChoice(0, "Mount roulette"));

        var mountSheet = this.mainWindow.dataManager.GetExcelSheet<Mount>();
        if (mountSheet is null)
        {
            return;
        }

        foreach (var mount in mountSheet)
        {
            if (mount.RowId == 0 || !this.mainWindow.unlockState.IsMountUnlocked(mount))
            {
                continue;
            }

            var name = FateDisplayHelpers.ExtractSheetText(mount, "Singular", "Name");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            this.routeMountChoices.Add(new RouteMountChoice(mount.RowId, name));
        }

        var sortedChoices = this.routeMountChoices
            .Skip(1)
            .OrderBy(choice => choice.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        this.routeMountChoices.RemoveRange(1, Math.Max(0, this.routeMountChoices.Count - 1));
        this.routeMountChoices.AddRange(sortedChoices);

        if (this.mainWindow.configuration.RouteMountRowId != 0 && this.routeMountChoices.All(choice => choice.RowId != this.mainWindow.configuration.RouteMountRowId))
        {
            this.mainWindow.configuration.RouteMountRowId = 0;
            this.mainWindow.configuration.Save();
        }
    }

    internal void StopMovementInternal(bool clearRoute)
    {
        if (clearRoute) this.navigationProgressDeadline.Reset();
        this.landingRecovery.Reset();
        this.alternativeLandingOwned = false;
        this.ResetNavigationWork(forceStopPlayback: true);
        this.ResetRouteRetryBackoff();
        this.ClearRouteStallHistory();
        this.DisableAutoMove();
        this.lastArrivalLandingRequestUtc = DateTime.MinValue;
        this.lastArrivalLandingPoint = Vector3.Zero;
        if (clearRoute)
        {
            if (this.mainWindow.activeFateInteraction is { } interaction && (interaction.BossModCombatActive || interaction.WrathComboCombatActive || interaction.RotationSolverCombatActive || interaction.NativeCombatActive))
            {
                this.mainWindow.StopAnyCombatSession(interaction, null, clearInteraction: false);
            }

            if (this.mainWindow.activeFateInteraction is { } clearedInteraction)
            {
                try
                {
                    this.mainWindow.FinalizeCombatLearningAttempt(clearedInteraction, completed: false, DateTime.UtcNow);
                }
                catch (InvalidOperationException)
                {
                    // Unload/reload disposal can run off the main thread; skip learning persistence there.
                }
            }

            // Forcefully clear all combat engine state and pending actions
            this.ForceStopAllCombatEngines();

            this.activeRoute = null;
            this.activeArrival = null;
            this.mainWindow.activeFateInteraction = null;
            this.activeRouteTeleport = null;
        }
    }

    internal void ForceStopAllCombatEngines()
    {
        if (this.mainWindow.activeFateInteraction is not { } interaction)
        {
            return;
        }

        // Stop any remaining combat sessions or automation in all engines
        // (Extend this as needed for other engines)
        try { this.mainWindow.StopNativeCombatSession(interaction, "Force stop (UI)", true); } catch { }
        try { this.mainWindow.StopWrathComboCombatSession(interaction, "Force stop (UI)", true); } catch { }
        try { this.mainWindow.StopRotationSolverCombatSession(interaction, "Force stop (UI)", true); } catch { }
        try { this.mainWindow.StopBossModCombatSession(interaction, "Force stop (UI)", true); } catch { }
    }

    internal void EnsureStopMovement(string caller)
    {
        var now = DateTime.UtcNow;
        if ((now - this.lastMovementStopUtc).TotalMilliseconds < 250d)
        {
            return;
        }

        this.lastMovementStopUtc = now;
        try
        {
            var __movementStopResult = this.movementIpc.StopPath();
            try { this.mainWindow.pluginLog?.Information("MovementIpc.StopPath called from {0}: result={1}", caller ?? "MainWindow.Movement", __movementStopResult); } catch { }
        }
        catch (Exception ex)
        {
            try { this.mainWindow.pluginLog?.Warning(ex, "MovementIpc.StopPath threw in {0}", caller ?? "MainWindow.Movement"); } catch { }
        }
    }

    internal void DisableAutoMove()
    {
        try
        {
            if (!this.TryExecuteGameCommand("/automove off"))
            {
                this.mainWindow.pluginLog?.Warning("Failed to dispatch /automove off while stopping movement.");
            }
        }
        catch (Exception ex)
        {
            this.mainWindow.pluginLog?.Warning(ex, "Failed to disable auto-move while stopping movement.");
        }
    }

    internal bool TryExecuteGameCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command) || !command.StartsWith('/'))
        {
            return false;
        }

        try
        {
            return ClientInterop.TryExecuteGameCommand(command);
        }
        catch (Exception ex)
        {
            this.mainWindow.pluginLog?.Warning(ex, "Failed to dispatch game command {Command}.", command);
            return false;
        }
    }

    internal float ResolveFateArrivalThreshold(IFate? liveFate)
        => liveFate is null
            ? MathF.Max(FateInteriorArrivalRadiusMin, MathF.Min(FateInteriorArrivalRadiusMax, this.mainWindow.configuration.LandingDistance + 2f))
            : this.ResolveLiveFateInteriorRadius(liveFate);

    internal float ResolveLiveFateInteriorRadius(IFate liveFate)
        => Math.Clamp(liveFate.Radius * FateInteriorArrivalRadiusFactor, FateInteriorArrivalRadiusMin, FateInteriorArrivalRadiusMax);

    internal float ResolveLiveFateLandingRadius(IFate liveFate)
    {
        var configuredLandingDistance = Math.Max(0f, this.mainWindow.configuration.LandingDistance);
        return configuredLandingDistance <= 0f
            ? 0f
            : MathF.Min(configuredLandingDistance, this.ResolveLiveFateInteriorRadius(liveFate));
    }

    internal Vector3 ResolveLiveFateRouteDestination(IFate liveFate)
        => this.movementIpc.NearestPoint(liveFate.Position, this.ResolveLiveFateInteriorRadius(liveFate), RoutePathStartSnapVerticalRadius)
            ?? this.movementIpc.PointOnFloor(liveFate.Position, allowUnlandable: false, verticalSearch: RoutePathStartSnapVerticalRadius)
            ?? liveFate.Position;

    internal async Task<List<Vector3>> BuildCombinedPathAsync(Vector3 playerPosition, Vector3 destination, float landingDistance, bool currentlyFlying, CancellationToken cancellationToken)
    {
        var groundStart = this.ResolveGroundedRouteStartPosition(playerPosition, currentlyFlying);
        var groundPathTask = this.movementIpc.PathfindCancelable(groundStart, destination, flying: false, cancellationToken);
        if (groundPathTask is null)
        {
            return [];
        }

        var groundPath = await groundPathTask.WaitAsync(TimeSpan.FromSeconds(12), cancellationToken).ConfigureAwait(false);
        if (groundPath.Count < 2)
        {
            return [];
        }

        var splitIndex = FindLandingSegmentIndex(groundPath, destination, landingDistance);
        if (splitIndex < 0 || splitIndex >= groundPath.Count - 1)
        {
            return [];
        }

        var landingProbe = FindPointAtRadius(groundPath[splitIndex], groundPath[splitIndex + 1], destination, landingDistance);
        var landingPoint = this.movementIpc.NearestPoint(landingProbe, landingDistance, 10f);
        if (landingPoint is null || Math.Abs(destination.Y - landingPoint.Value.Y) > 10f)
        {
            return [];
        }

        var flyingStart = currentlyFlying ? playerPosition : groundStart;
        var flyingPathTask = this.FindFarmingFlightAsync(flyingStart, landingPoint.Value, cancellationToken);
        if (flyingPathTask is null)
        {
            return [];
        }

        var flyingPath = await flyingPathTask.WaitAsync(TimeSpan.FromSeconds(12), cancellationToken).ConfigureAwait(false);
        if (flyingPath.Count == 0)
        {
            return [];
        }

        if (flyingPath.Count > 1 && Vector3.DistanceSquared(flyingPath[^1], flyingPath[^2]) < 0.01f)
        {
            flyingPath.RemoveAt(flyingPath.Count - 1);
        }

        var landingMarker = flyingPath[^1];
        var combinedPath = new List<Vector3>(flyingPath.Count + groundPath.Count - splitIndex + 1);
        combinedPath.AddRange(flyingPath);
        combinedPath.AddRange(groundPath.Skip(splitIndex + 1));
        combinedPath.Add(landingMarker);
        return combinedPath;
    }

    internal Vector3 ResolveGroundedRouteStartPosition(Vector3 playerPosition, bool currentlyAirborne)
    {
        if (currentlyAirborne)
        {
            return this.movementIpc.PointOnFloor(playerPosition, allowUnlandable: false, verticalSearch: RoutePathStartSnapVerticalRadius)
                ?? this.movementIpc.NearestPoint(playerPosition, RoutePathStartSnapHorizontalRadius, RoutePathStartSnapVerticalRadius)
                ?? playerPosition;
        }

        return this.movementIpc.PointOnFloor(playerPosition, allowUnlandable: false, verticalSearch: RoutePathStartSnapVerticalRadius)
            ?? this.movementIpc.NearestPoint(playerPosition, RoutePathStartSnapHorizontalRadius, RoutePathStartSnapVerticalRadius)
            ?? playerPosition;
    }

    internal string DescribeRouteMode(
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
        if (!flying)
        {
            if (!flightEligible)
            {
                return flightReason;
            }

            if (!this.IsMounted())
            {
                return $"ground-only: mount unavailable at queue time (distance={horizontalDistance:0.0}, mountThreshold={mountDistanceThreshold:0.0}, flightThreshold={flightDistanceThreshold:0.0}, canMount={canMount})";
            }

            return "ground-only: flight route unavailable after queue evaluation";
        }

        if (mountingUp)
        {
            return "flight queued: waiting for mount-up";
        }

        if (this.IsDiving())
        {
            return "flight queued: already diving";
        }

        if (this.IsInFlight())
        {
            return directOnly ? "flight queued: already airborne (direct path)" : "flight queued: already airborne";
        }

        if (this.IsMounted())
        {
            if (directOnly && landingDistance <= 0f)
            {
                return "flight queued: mounted (landing handoff disabled)";
            }

            return "flight queued: mounted";
        }

        return flightReason;
    }

    internal bool ShouldFly(Vector3 destination, float horizontalDistance, out string reason)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        if (this.IsInFlight() || this.IsDiving())
        {
            reason = "flight queued: already airborne";
            return true;
        }

        if (this.mainWindow.configuration.ForceWalking)
        {
            reason = "ground-only: force walking enabled";
            return false;
        }

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            reason = "ground-only: local player unavailable";
            return false;
        }

        var flightDistanceThreshold = this.GetFlightDistanceThreshold();
        var effectiveFlightDistanceThreshold = this.IsMountedOrMounting()
            ? flightDistanceThreshold
            : this.GetOnFootFlightDistanceThreshold();
        var territorySheet = this.mainWindow.dataManager.GetExcelSheet<TerritoryType>();
        if (territorySheet is null)
        {
            reason = "ground-only: territory data unavailable";
            return false;
        }

        var territory = territorySheet.GetRow(this.mainWindow.clientState.TerritoryType);
        if (territory.RowId != this.mainWindow.clientState.TerritoryType || territory.AetherCurrentCompFlgSet.RowId == 0)
        {
            if (horizontalDistance < effectiveFlightDistanceThreshold && !this.IsInFlight() && !this.IsDiving())
            {
                reason = $"ground-only: distance {horizontalDistance:0.0} below flight threshold {effectiveFlightDistanceThreshold:0.0}";
                return false;
            }

            reason = "ground-only: current territory does not support flight";
            return false;
        }

        if (!ClientInterop.IsPlayerStateAvailable())
        {
            reason = "ground-only: player state unavailable";
            return false;
        }

        var unlocked = ClientInterop.IsAetherCurrentZoneComplete(territory.AetherCurrentCompFlgSet.RowId);
        if (horizontalDistance < effectiveFlightDistanceThreshold && !this.IsInFlight() && !this.IsDiving())
        {
            reason = $"ground-only: distance {horizontalDistance:0.0} below flight threshold {effectiveFlightDistanceThreshold:0.0}";
            return false;
        }

        if (unlocked)
        {
            reason = "flight queued: zone flight unlocked";
            return true;
        }

        reason = "ground-only: flight not unlocked in current territory";
        return false;
    }

    internal void TryTriggerSprintIfNeeded(IReadOnlyList<Vector3> waypoints, bool flying)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        if (flying || waypoints.Count == 0 || this.routeNavigation.MountingUp || this.IsMountedOrMounting() || this.IsInFlight() || this.IsDiving())
        {
            return;
        }

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return;
        }

        var remainingDistance = CalculateRemainingRouteDistance(localPlayer.Position, waypoints);
        if (remainingDistance < GetSprintDistanceThreshold())
        {
            return;
        }

        if (this.TryUseSprint())
        {
            this.mainWindow.pluginLog?.Information("Triggered Sprint for route playback; remainingDistance={Distance}", remainingDistance);
        }
    }

    private static float CalculateRemainingRouteDistance(Vector3 start, IReadOnlyList<Vector3> waypoints)
    {
        var totalDistance = 0f;
        var current = start;
        foreach (var waypoint in waypoints)
        {
            totalDistance += Vector3.Distance(current, waypoint);
            current = waypoint;
        }

        return totalDistance;
    }

    private static float GetSprintDistanceThreshold()
    {
        var id = ClientInterop.GetCurrentTerritoryIntendedUseId();
        if (id < 0) return 30f;

        return id switch
        {
            0 or 7 or 13 or 14 or 15 or 19 or 23 or 29 => 30f,
            _ => 100f,
        };
    }

    internal bool TryUseSprint()
    {
        return ClientInterop.IsActionReady(ActionType.GeneralAction, 4)
            && ClientInterop.UseAction(ActionType.GeneralAction, 4);
    }

    internal void TryMaintainSprintWhileRouting()
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        if (this.activeRoute is null
            || this.activeArrival is not null
            || this.activeRouteTeleport is not null
            || this.routeNavigation.MountingUp
            || this.routeNavigation.Flying
            || this.IsMountedOrMounting()
            || this.IsInFlight()
            || this.IsDiving())
        {
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - this.lastSprintAttemptUtc).TotalSeconds < 2d)
        {
            return;
        }

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return;
        }

        var waypoints = this.movementIpc.ListWaypoints();
        var remainingDistance = waypoints.Count > 0
            ? CalculateRemainingRouteDistance(localPlayer.Position, waypoints)
            : Vector3.Distance(localPlayer.Position, this.activeRoute.Destination);
        if (remainingDistance < GetSprintDistanceThreshold())
        {
            return;
        }

        this.lastSprintAttemptUtc = now;
        if (this.TryUseSprint())
        {
            this.mainWindow.pluginLog?.Information("Triggered Sprint during active route; remainingDistance={Distance}", remainingDistance);
        }
    }

    internal void HardResetAutomationStateAfterStop()
    {
        // Hard-clear all automation state so nothing can silently re-arm from stale in-memory flags.
        this.activeRoute = null;
        this.activeArrival = null;
        this.activeRouteTeleport = null;
        this.mainWindow.activeFateInteraction = null;
        this.mainWindow.pendingPostFateMount = null;
        this.mainWindow.pendingFateChainContinuation = null;

        this.ResetNavigationWork(forceStopPlayback: true);
        this.ResetRouteRetryBackoff();
        this.ClearRouteStallHistory();
        this.suppressAutoMountForCurrentRoute = false;
        this.lastRouteKickUtc = DateTime.MinValue;
        this.lastNavigationProgressUtc = DateTime.MinValue;
        this.lastArrivalActionUtc = DateTime.MinValue;
        this.lastArrivalLandingRequestUtc = DateTime.MinValue;
        this.lastArrivalLandingPoint = Vector3.Zero;
        this.lastDeferredRouteRetryWarningUtc = DateTime.MinValue;
        this.lastDeferredRouteRetryStatusUtc = DateTime.MinValue;

        this.mainWindow.ClearAutomationSafetyLockout();
    }

    internal bool CanMount()
    {
        return ClientInterop.IsActionReady(ActionType.Mount, 0);
    }

    internal bool TryMountUp()
    {
        if (this.IsMountedOrMounting())
        {
            return true;
        }

        if (this.suppressAutoMountForCurrentRoute)
        {
            return false;
        }

        var preferredMount = this.mainWindow.configuration.RouteMountRowId;
        if (preferredMount > 0
            && this.IsMountUnlocked(preferredMount)
            && ClientInterop.IsActionReady(ActionType.Mount, preferredMount))
        {
            return ClientInterop.UseAction(ActionType.Mount, preferredMount);
        }

        return ClientInterop.IsActionReady(ActionType.GeneralAction, 24)
            && ClientInterop.UseAction(ActionType.GeneralAction, 24);
    }

    internal bool TryDismount()
    {
        if (!this.IsMounted())
        {
            return true;
        }

        if (ClientInterop.IsActionReady(ActionType.GeneralAction, 23)
            && ClientInterop.UseAction(ActionType.GeneralAction, 23))
        {
            return true;
        }

        return ClientInterop.UseAction(ActionType.GeneralAction, 23);
    }

    internal bool IsMountUnlocked(uint mountId)
    {
        return ClientInterop.IsMountUnlocked(mountId);
    }

    internal bool IsMounted()
        => this.mainWindow.condition[ConditionFlag.Mounted] || this.mainWindow.condition[ConditionFlag.RidingPillion];

    internal bool IsMountedOrMounting()
        => this.IsMounted()
           || this.mainWindow.condition[ConditionFlag.Mounting]
           || this.mainWindow.condition[ConditionFlag.Mounting71]
           || this.mainWindow.condition[ConditionFlag.MountOrOrnamentTransition];

    internal bool IsMountingTransitionActive()
        => this.mainWindow.condition[ConditionFlag.Mounting]
           || this.mainWindow.condition[ConditionFlag.Mounting71]
           || this.mainWindow.condition[ConditionFlag.MountOrOrnamentTransition];

    internal bool IsInFlight()
        => this.mainWindow.condition[ConditionFlag.InFlight];

    internal bool IsDiving()
        => this.mainWindow.condition[ConditionFlag.Diving];

}
