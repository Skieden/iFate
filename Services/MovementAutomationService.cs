using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using iFate.Services;
using iFate.Services.Combat;
using iFate.Windows;
using Lumina.Excel.Sheets;

namespace iFate.Services;

internal sealed partial class MovementAutomationService : IDisposable
{
    private readonly MainWindow mainWindow;
    internal MovementIpc movementIpc;

    public MovementAutomationService(MainWindow mainWindow, IDalamudPluginInterface pluginInterface, IPluginLog pluginLog)
    {
        this.mainWindow = mainWindow;
        this.movementIpc = new MovementIpc(
            new DefaultIpcProvider(pluginInterface),
            new DefaultPluginLogAdapter(pluginLog));
    }

    public void Dispose()
    {
        this.DisposeMovementController();
    }

    internal const float FateArrivalDistance = 20f;

    internal const float FateInteriorArrivalRadiusFactor = 0.25f;

    internal const float FateInteriorArrivalRadiusMin = 4f;

    internal const float FateInteriorArrivalRadiusMax = 8f;

    internal const float RouteStartupGraceSeconds = 6f;

    internal const float ArrivalActionCooldownSeconds = 1f;

    internal const double ArrivalLandingRetrySeconds = 3d;

    internal const float RouteTeleportMinDirectDistance = 300f;

    internal const float RouteTeleportMinSavings = 150f;

    internal const float RouteTeleportCompletionDistance = 90f;

    internal const float RouteTeleportMinEfficiencyRatio = 1.35f;

    internal const double RouteTeleportTimeoutSeconds = 12d;

    internal const double RouteTeleportMountWaitSeconds = 12d;

    internal const float RoutePathStartSnapHorizontalRadius = 6f;

    internal const float RoutePathStartSnapVerticalRadius = 15f;

    internal const float WaypointProgressThreshold = 0.5f;

    internal const double WaypointProgressWindowMilliseconds = 500d;

    internal const double WaypointRestartGraceSeconds = 5d;

    internal const double RouteRetryBaseDelaySeconds = 1.25d;

    internal const double RouteRetryStepDelaySeconds = 0.75d;

    internal const double RouteRetryMaxDelaySeconds = 4d;

    internal const double RouteRetryWarningCooldownSeconds = 6d;

    internal const double RouteRetryStatusCooldownSeconds = 1.5d;

    internal const double RouteUnstuckJumpCooldownSeconds = 6d;

    internal const double RouteRepeatedStallWindowSeconds = 12d;

    internal const int RouteRepeatedStallSimpleMoveThreshold = 2;

    internal const float ShortRouteMountBypassMinimumDistance = 35f;

    internal readonly List<RouteMountChoice> routeMountChoices = [];

    internal DateTime lastRouteMountRefreshUtc = DateTime.MinValue;

    internal RouteNavigationState routeNavigation = new();

    internal ActiveRouteState? activeRoute;

    internal ActiveArrivalState? activeArrival;

    internal RouteTeleportState? activeRouteTeleport;

    internal DateTime lastRouteKickUtc = DateTime.MinValue;

    internal Vector3 lastNavigationProgressPosition = Vector3.Zero;

    internal DateTime lastNavigationProgressUtc = DateTime.MinValue;

    internal DateTime lastArrivalActionUtc = DateTime.MinValue;

    internal DateTime lastArrivalLandingRequestUtc = DateTime.MinValue;

    internal Vector3 lastArrivalLandingPoint = Vector3.Zero;

    internal DateTime deferredRouteRetryUtc = DateTime.MinValue;

    internal DateTime lastDeferredRouteRetryWarningUtc = DateTime.MinValue;

    internal DateTime lastDeferredRouteRetryStatusUtc = DateTime.MinValue;

    internal DateTime lastUnstuckJumpUtc = DateTime.MinValue;
    internal DateTime lastMovementStopUtc = DateTime.MinValue;

    internal DateTime lastRouteStallUtc = DateTime.MinValue;

    internal DateTime lastSprintAttemptUtc = DateTime.MinValue;

    internal int deferredRouteRetryCount;

    internal int recentRouteStallCount;

    internal bool suppressAutoMountForCurrentRoute;

    internal bool wasMountedLastFrame;

    internal void UpdateMovementController()
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(12d);

        if (!this.mainWindow.clientState.IsLoggedIn)
        {
            this.StopMovementInternal(clearRoute: true);
            this.mainWindow.UpdateAutomationStageSnapshot();
            return;
        }

        if (this.mainWindow.IsAutomationSafetyLockoutActive())
        {
            this.mainWindow.UpdateAutomationStageSnapshot();
            return;
        }

        if (this.mainWindow.pendingPostFateMount is not null)
        {
            this.mainWindow.UpdateAutomationStageSnapshot();
            return;
        }

        try
        {
            using (this.mainWindow.ProfileRuntimeScope("UpdateMovementController.UpdateManualDismountSuppression", 5d, reportWarning: false))
            {
                this.UpdateManualDismountSuppression();
            }


            using (this.mainWindow.ProfileRuntimeScope("UpdateMovementController.UpdateActiveRouteSnapshot", 5d, reportWarning: false))
            {
                this.UpdateActiveRouteSnapshot();
            }

            bool hasValidContext;
            using (this.mainWindow.ProfileRuntimeScope("UpdateMovementController.ValidateAutomationRouteAndArrivalContext", 5d))
            {
                hasValidContext = this.mainWindow.ValidateAutomationRouteAndArrivalContext();
            }

            if (!hasValidContext)
            {
                return;
            }

            if (this.activeArrival is not null)
            {
                using (this.mainWindow.ProfileRuntimeScope("UpdateMovementController.ProcessArrivalFinalization", 8d))
                {
                    this.ProcessArrivalFinalization();
                }
            }
            else
            {
                using (this.mainWindow.ProfileRuntimeScope("UpdateMovementController.ProcessFateInteractionAutomation", 8d))
                {
                    this.mainWindow.ProcessFateInteractionAutomation();
                }
            }

            bool processedRouteTeleport;
            using (this.mainWindow.ProfileRuntimeScope("UpdateMovementController.ProcessPendingRouteTeleport", 8d))
            {
                processedRouteTeleport = this.ProcessPendingRouteTeleport();
            }

            if (processedRouteTeleport)
            {
                return;
            }

            using (this.mainWindow.ProfileRuntimeScope("UpdateMovementController.ProcessNavigationState", 8d))
            {
                this.ProcessNavigationState();
            }

            bool completedRoute;
            using (this.mainWindow.ProfileRuntimeScope("UpdateMovementController.TryCompleteActiveRoute", 8d))
            {
                completedRoute = this.TryCompleteActiveRoute();
            }

            if (completedRoute)
            {
                return;
            }

            using (this.mainWindow.ProfileRuntimeScope("UpdateMovementController.TryMaintainSprintWhileRouting", 8d))
            {
                this.TryMaintainSprintWhileRouting();
            }

            using (this.mainWindow.ProfileRuntimeScope("UpdateMovementController.ApplyNavigationWatchdog", 8d))
            {
                this.ApplyNavigationWatchdog();
            }

            using (this.mainWindow.ProfileRuntimeScope("UpdateMovementController.EnsureRouteNavigation", 8d))
            {
                this.EnsureRouteNavigation();
            }
        }
        finally
        {
            this.mainWindow.UpdateAutomationStageSnapshot();
        }
    }

    internal void DisposeMovementController()
    {
        this.StopMovementInternal(clearRoute: true);
    }

    internal void UpdateManualDismountSuppression()
    {
        var mountedNow = this.IsMounted();
        if (this.wasMountedLastFrame
            && !mountedNow
            && this.activeRoute is not null
            && !this.IsMountingTransitionActive())
        {
            this.suppressAutoMountForCurrentRoute = true;
            this.mainWindow.SetRouteActionStatus("Manual dismount detected; auto-mount is paused for this route.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }

        this.wasMountedLastFrame = mountedNow;
    }










    // Public helper to allow external triggers (commands/tests) to emit the stop snapshot




















    // Ensures all combat engine state and pending actions are forcefully stopped


























    private static void RemoveWaypointsBehindPlayer(List<Vector3> waypoints, Vector3 playerPosition)
    {
        if (waypoints.Count < 2)
        {
            return;
        }

        var finalPoint = waypoints[^1];
        var routeDirection = new Vector3(finalPoint.X - playerPosition.X, 0f, finalPoint.Z - playerPosition.Z);
        if (routeDirection.LengthSquared() < 1f)
        {
            return;
        }

        routeDirection = Vector3.Normalize(routeDirection);
        var firstAheadIndex = 0;
        while (firstAheadIndex < waypoints.Count)
        {
            var candidate = new Vector3(waypoints[firstAheadIndex].X - playerPosition.X, 0f, waypoints[firstAheadIndex].Z - playerPosition.Z);
            if (Vector3.Dot(routeDirection, candidate) > 0f)
            {
                break;
            }

            firstAheadIndex++;
        }

        if (firstAheadIndex > 0 && firstAheadIndex < waypoints.Count)
        {
            waypoints.RemoveRange(0, firstAheadIndex);
        }
    }

    private static int FindLandingSegmentIndex(IReadOnlyList<Vector3> path, Vector3 destination, float landingDistance)
    {
        var limitSquared = landingDistance * landingDistance;
        for (var index = path.Count - 2; index >= 0; index--)
        {
            if (Vector3.DistanceSquared(path[index], destination) > limitSquared)
            {
                return index;
            }
        }

        return -1;
    }

    private static Vector3 FindPointAtRadius(Vector3 start, Vector3 end, Vector3 center, float radius)
    {
        var segment = (end - start).ToVector2();
        var offset = (start - center).ToVector2();
        var a = Vector2.Dot(segment, segment);
        var b = 2f * Vector2.Dot(offset, segment);
        var c = Vector2.Dot(offset, offset) - (radius * radius);
        var discriminant = (b * b) - (4f * a * c);
        if (discriminant < 0f || Math.Abs(a) < float.Epsilon)
        {
            return start;
        }

        var root = MathF.Sqrt(discriminant);
        var t1 = (-b - root) / (2f * a);
        var t2 = (-b + root) / (2f * a);
        var t = t1 is >= 0f and <= 1f ? t1 : t2;
        return start + ((end - start) * t);
    }

    internal sealed record ActiveRouteState(string FateKey, string FateName, uint TerritoryTypeRowId, Vector3 Destination, DateTime LastLiveFateUtc, RouteAutomationKind Kind, DateTime MountUnavailableSinceUtc);

    internal sealed record ActiveArrivalState(string FateKey, string FateName, uint TerritoryTypeRowId, Vector3 Destination, DateTime LastLiveFateUtc);

    internal sealed record RouteStartPlan(RouteStartMode Mode, AetheryteRouteHint? TeleportHint, float DirectDistance, float TeleportDistance)
    {
        public bool UseTeleport => Mode is RouteStartMode.TeleportRequired or RouteStartMode.TeleportPreferred;
    }

    internal sealed record RouteTeleportState(AetheryteRouteHint TeleportHint, DateTime StartedUtc, Vector3 StartPosition, bool RequiredForRoute, DateTime? CompletedUtc)
    {
        public DateTime RequestedUtc { get; init; } = DateTime.UtcNow;
        public DateTime LastAttemptUtc { get; init; } = DateTime.MinValue;
    }

    internal sealed record RouteMountChoice(uint RowId, string Name);

    internal enum RouteStartMode
    {
        Direct,
        TeleportPreferred,
        TeleportRequired,
        Unreachable,
    }

    internal enum RouteAutomationKind
    {
        Fate,
        Position,
    }

    internal enum RouteNavigationStage
    {
        Combined,
        FallbackDirect,
        FallbackGround,
        Done,
    }

    internal enum RouteQueueAttemptResult
    {
        Queued,
        Deferred,
        Failed,
    }

    internal sealed class RouteNavigationState
    {
        public Task<List<Vector3>>? Task { get; set; }

        public CancellationTokenSource? Cancellation { get; set; }

        public Vector3 Destination { get; set; }

        public bool Flying { get; set; }

        public bool MountingUp { get; set; }

        public bool Direct { get; set; }

        public bool UsesSimpleMove { get; set; }

        public RouteNavigationStage Stage { get; set; } = RouteNavigationStage.Done;

        public int LandSwitchWaypointCount { get; set; }

        public DateTime PlaybackStartedUtc { get; set; }

        public Vector3? LastObservedWaypoint { get; set; }

        public float LastObservedWaypointDistance2D { get; set; }

        public DateTime LastObservedWaypointUtc { get; set; }

        public int RecalculationCount { get; set; }
    }
}
