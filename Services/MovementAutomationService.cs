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
using Lumina.Excel.Sheets;
using iFate.Windows;

namespace iFate.Services;

internal sealed class MovementAutomationService : IDisposable
{
    private readonly MainWindow mainWindow;
    
    public MovementAutomationService(ServiceContainer services)
    {
        this.mainWindow = services.GetRequiredService<MainWindow>();
        this.movementIpc = new MovementIpc(
            new DefaultIpcProvider(services.GetRequiredService<IDalamudPluginInterface>()),
            new DefaultPluginLogAdapter(services.GetRequiredService<IPluginLog>()));
    }
    
    public void Dispose()
    {
        this.DisposeMovementController();
    }

    internal static readonly ConditionFlag InFlightCondition = (ConditionFlag)77;

    internal static readonly ConditionFlag DivingCondition = (ConditionFlag)81;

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

    internal MovementIpc movementIpc;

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
            this.UpdateManualDismountSuppression();
            this.RefreshRouteMountChoices();
            this.UpdateActiveRouteSnapshot();
            if (!this.mainWindow.ValidateAutomationRouteAndArrivalContext())
            {
                return;
            }

            if (this.activeArrival is not null)
            {
                this.ProcessArrivalFinalization();
            }
            else
            {
                this.mainWindow.ProcessFateInteractionAutomation();
            }

            if (this.ProcessPendingRouteTeleport())
            {
                return;
            }

            this.ProcessNavigationState();
            if (this.TryCompleteActiveRoute())
            {
                return;
            }

            this.TryMaintainSprintWhileRouting();

            this.ApplyNavigationWatchdog();
            this.EnsureRouteNavigation();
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

    internal void StartRouteToFate(MainWindow.FateViewModel fate, ActivityJournalOrigin origin = ActivityJournalOrigin.Manual, string trigger = "Route requested")
    {
        using var activityScope = this.mainWindow.PushActivityContext(origin, "Routing", fate.Key, fate.Name);
        this.mainWindow.RecordActivity(origin, "Routing", trigger, $"Preparing route to {fate.Name} in {fate.ZoneName}; distance={fate.Distance:0.0}, urgency={fate.UrgencyLabel}, type={fate.FateTypeLabel}.", fate.Key, fate.Name);
        this.mainWindow.ClearAutomationSafetyLockout();

        var playerLevel = this.mainWindow.GetCurrentPlayerLevel();
        if (this.mainWindow.configuration.EnforcePlayerLevelRequirementForFates
            && !this.mainWindow.IsFateEligibleForPlayerLevel(fate, playerLevel))
        {
            this.mainWindow.SetRouteActionStatus(
                $"Blocked: {fate.Name} requires level {fate.MinLevel}, but your current level is {playerLevel}.",
                new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        var liveFate = this.mainWindow.GetLiveFateByKey(fate.Key);
        if (this.mainWindow.clientState.TerritoryType == fate.TerritoryTypeRowId && liveFate is null)
        {
            this.mainWindow.SetRouteActionStatus($"{fate.Name} dropped off the live list.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (!this.mainWindow.configuration.UseNavigation)
        {
            this.mainWindow.SetRouteActionStatus("Navigation is off in Controls.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (!this.movementIpc.IsVnavmeshReady())
        {
            this.mainWindow.SetRouteActionStatus("vnavmesh isn't ready yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            this.mainWindow.SetRouteActionStatus("Your position hasn't loaded yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (this.mainWindow.IsTeleportOperationActive(out var busyDetail))
        {
            this.mainWindow.RecordActivity(origin, "Routing", "Route blocked by active teleport", busyDetail, fate.Key, fate.Name);
            this.mainWindow.SetRouteActionStatus(busyDetail, new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        var routePlan = this.AssessRouteStartPlan(fate);
        if (routePlan.Mode == RouteStartMode.Unreachable)
        {
            this.mainWindow.SetRouteActionStatus($"{fate.Name} is in another zone, and I couldn't find an unlocked aetheryte for it.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        this.ResetNavigationWork();
        this.activeArrival = null;
        if (this.mainWindow.activeFateInteraction is { } activeInteraction)
        {
            this.mainWindow.FinalizeCombatLearningAttempt(activeInteraction, completed: false, DateTime.UtcNow);
        }

        this.mainWindow.activeFateInteraction = null;
        this.activeRouteTeleport = null;
        this.activeRoute = new ActiveRouteState(
            fate.Key,
            fate.Name,
            fate.TerritoryTypeRowId,
            liveFate is not null ? this.ResolveLiveFateRouteDestination(liveFate) : fate.Position,
            DateTime.UtcNow,
            RouteAutomationKind.Fate,
            DateTime.MinValue);
        this.suppressAutoMountForCurrentRoute = false;
        this.ResetRouteRetryBackoff();
        this.ClearRouteStallHistory();
        this.lastRouteKickUtc = DateTime.MinValue;
        this.lastNavigationProgressPosition = localPlayer.Position;
        this.lastNavigationProgressUtc = DateTime.UtcNow;

        if (this.mainWindow.pendingPostFateMount is not null && !this.IsMounted())
        {
            this.mainWindow.SetRouteActionStatus($"Still finishing the post-fate mount before heading to {fate.Name}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        if (routePlan.UseTeleport && routePlan.TeleportHint is not null)
        {
            if (this.mainWindow.IsAtRouteAetheryte(routePlan.TeleportHint))
            {
                this.mainWindow.SetRouteActionStatus($"Already at {routePlan.TeleportHint.Name}; heading to {fate.Name} from here.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            }
            else if (this.TryBeginRouteTeleport(routePlan))
            {
                return;
            }

            if (routePlan.Mode == RouteStartMode.TeleportRequired)
            {
                this.activeRoute = null;
                this.mainWindow.SetRouteActionStatus($"Couldn't start the teleport to {routePlan.TeleportHint.Name}, so I canceled the route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                return;
            }

            this.mainWindow.SetRouteActionStatus($"Couldn't start the teleport to {routePlan.TeleportHint.Name}, so I'm heading out from here instead.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }
        else
        {
            this.mainWindow.SetRouteActionStatus($"Heading to {fate.Name}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
        }

        this.EnsureRouteNavigation();
    }

    internal void StartRouteToPosition(string key, uint territoryTypeRowId, Vector3 destination, string name, ActivityJournalOrigin origin = ActivityJournalOrigin.Manual, string trigger = "Route requested")
    {
        using var activityScope = this.mainWindow.PushActivityContext(origin, "Routing", key, name);
        this.mainWindow.RecordActivity(origin, "Routing", trigger, $"Preparing route to {name} in territory {territoryTypeRowId}.", key, name);
        this.mainWindow.ClearAutomationSafetyLockout();

        if (!this.mainWindow.configuration.UseNavigation)
        {
            this.mainWindow.SetRouteActionStatus("Navigation is off in Controls.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (!this.movementIpc.IsVnavmeshReady())
        {
            this.mainWindow.SetRouteActionStatus("vnavmesh isn't ready yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            this.mainWindow.SetRouteActionStatus("Your position hasn't loaded yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (this.mainWindow.IsTeleportOperationActive(out var busyDetail))
        {
            this.mainWindow.RecordActivity(origin, "Routing", "Route blocked by active teleport", busyDetail, key, name);
            this.mainWindow.SetRouteActionStatus(busyDetail, new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        var routePlan = this.AssessRouteStartPlan(territoryTypeRowId, destination);
        if (routePlan.Mode == RouteStartMode.Unreachable)
        {
            this.mainWindow.SetRouteActionStatus($"{name} is in another zone, and I couldn't find an unlocked aetheryte for it.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        this.ResetNavigationWork();
        this.activeArrival = null;
        if (this.mainWindow.activeFateInteraction is { } activeInteraction)
        {
            this.mainWindow.FinalizeCombatLearningAttempt(activeInteraction, completed: false, DateTime.UtcNow);
        }

        this.mainWindow.activeFateInteraction = null;
        this.activeRouteTeleport = null;
        this.activeRoute = new ActiveRouteState(
            key,
            name,
            territoryTypeRowId,
            destination,
            DateTime.UtcNow,
            RouteAutomationKind.Fate,
            DateTime.MinValue);
        this.suppressAutoMountForCurrentRoute = false;
        this.ResetRouteRetryBackoff();
        this.ClearRouteStallHistory();
        this.lastRouteKickUtc = DateTime.MinValue;
        this.lastNavigationProgressPosition = localPlayer.Position;
        this.lastNavigationProgressUtc = DateTime.UtcNow;

        if (this.mainWindow.pendingPostFateMount is not null && !this.IsMounted())
        {
            this.mainWindow.SetRouteActionStatus($"Still finishing the post-fate mount before heading to {name}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        if (routePlan.UseTeleport && routePlan.TeleportHint is not null)
        {
            if (this.mainWindow.IsAtRouteAetheryte(routePlan.TeleportHint))
            {
                this.mainWindow.SetRouteActionStatus($"Already at {routePlan.TeleportHint.Name}; heading to {name} from here.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            }
            else if (this.TryBeginRouteTeleport(routePlan))
            {
                return;
            }

            if (routePlan.Mode == RouteStartMode.TeleportRequired)
            {
                this.activeRoute = null;
                this.mainWindow.SetRouteActionStatus($"Couldn't start the teleport to {routePlan.TeleportHint.Name}, so I canceled the route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                return;
            }

            this.mainWindow.SetRouteActionStatus($"Couldn't start the teleport to {routePlan.TeleportHint.Name}, so I'm heading out from here instead.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }
        else
        {
            this.mainWindow.SetRouteActionStatus($"Heading to {name}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
        }

        this.EnsureRouteNavigation();
    }

    internal RouteStartPlan AssessRouteStartPlan(MainWindow.FateViewModel fate)
        => this.AssessRouteStartPlan(fate.TerritoryTypeRowId, fate.Position);

    internal RouteStartPlan AssessRouteStartPlan(uint territoryTypeRowId, Vector3 destination)
    {
        var nearestAetheryte = this.mainWindow.GetNearestAetheryteHint(territoryTypeRowId, destination);
        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return new RouteStartPlan(RouteStartMode.Direct, nearestAetheryte, 0f, nearestAetheryte?.WorldDistance ?? 0f);
        }

        var playerWorld = new Vector2(localPlayer.Position.X, localPlayer.Position.Z);
        var destinationWorld = new Vector2(destination.X, destination.Z);
        var directDistance = Vector2.Distance(playerWorld, destinationWorld);
        if (this.mainWindow.clientState.TerritoryType != territoryTypeRowId)
        {
            return nearestAetheryte is null
                ? new RouteStartPlan(RouteStartMode.Unreachable, null, directDistance, 0f)
                : new RouteStartPlan(RouteStartMode.TeleportRequired, nearestAetheryte, directDistance, nearestAetheryte.WorldDistance);
        }

        if (nearestAetheryte is null)
        {
            return new RouteStartPlan(RouteStartMode.Direct, null, directDistance, 0f);
        }

        var savings = directDistance - nearestAetheryte.WorldDistance;
        var efficiencyRatio = nearestAetheryte.WorldDistance <= 1f ? float.MaxValue : directDistance / nearestAetheryte.WorldDistance;
        var shouldTeleport = directDistance >= RouteTeleportMinDirectDistance
            && savings >= RouteTeleportMinSavings
            && efficiencyRatio >= RouteTeleportMinEfficiencyRatio
            && !this.mainWindow.IsAtRouteAetheryte(nearestAetheryte);

        return new RouteStartPlan(
            shouldTeleport ? RouteStartMode.TeleportPreferred : RouteStartMode.Direct,
            nearestAetheryte,
            directDistance,
            nearestAetheryte.WorldDistance);
    }

    internal bool TryBeginRouteTeleport(RouteStartPlan routePlan)
    {
        if (this.activeRoute is null || routePlan.TeleportHint is null)
        {
            return false;
        }

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return false;
        }

        this.ResetNavigationWork();
        this.activeRouteTeleport = new RouteTeleportState(
            routePlan.TeleportHint,
            DateTime.MinValue,
            localPlayer.Position,
            routePlan.Mode == RouteStartMode.TeleportRequired,
            null);
        this.mainWindow.SetRouteActionStatus(
            routePlan.Mode == RouteStartMode.TeleportRequired
                ? $"Mounting up before teleporting to {routePlan.TeleportHint.Name}, then heading to {this.activeRoute.FateName}."
                : $"Mounting up before teleporting to {routePlan.TeleportHint.Name}; it's the quickest way to {this.activeRoute.FateName}.",
            new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true;
    }

    internal bool ProcessPendingRouteTeleport()
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        if (this.activeRoute is null || this.activeRouteTeleport is null)
        {
            this.activeRouteTeleport = null;
            return false;
        }

        var localPlayer = this.mainWindow.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return true;
        }

        if (this.activeRouteTeleport.StartedUtc == DateTime.MinValue)
        {
            var aetheryteName = this.activeRouteTeleport.TeleportHint.Name;
            if (!this.IsMounted())
            {
                if (!this.IsMountedOrMounting() && this.CanMount())
                {
                    this.TryMountUp();
                }

                this.mainWindow.SetRouteActionStatus($"Mounting up before teleporting to {aetheryteName}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                return true;
            }

            var localPlayerPosition = localPlayer.Position;
            this.activeRouteTeleport = this.activeRouteTeleport with
            {
                // Start timeout window as soon as we're ready and attempting the teleport,
                // even if the external teleport plugin doesn't accept the command yet.
                StartedUtc = DateTime.UtcNow,
                StartPosition = localPlayerPosition,
            };

            if (!this.mainWindow.TryTeleportToAetheryte(this.activeRouteTeleport.TeleportHint))
            {
                this.mainWindow.SetRouteActionStatus($"Waiting to teleport to {aetheryteName}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                return true;
            }

            this.mainWindow.SetRouteActionStatus($"Teleporting to {aetheryteName} now that you're mounted.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return true;
        }

        var sameTerritoryAsTarget = this.mainWindow.clientState.TerritoryType == this.activeRoute.TerritoryTypeRowId;
        var playerWorld = new Vector2(localPlayer.Position.X, localPlayer.Position.Z);
        var nearPlannedAetheryte = sameTerritoryAsTarget
            && Vector2.Distance(playerWorld, this.activeRouteTeleport.TeleportHint.WorldPosition) <= RouteTeleportCompletionDistance;
        var movedFarEnough = sameTerritoryAsTarget
            && Vector3.Distance(localPlayer.Position, this.activeRouteTeleport.StartPosition) >= RouteTeleportCompletionDistance;
        if ((this.activeRouteTeleport.RequiredForRoute && sameTerritoryAsTarget) || nearPlannedAetheryte || movedFarEnough)
        {
            var aetheryteName = this.activeRouteTeleport.TeleportHint.Name;
            var fateName = this.activeRoute.FateName;
            var completedTeleport = this.activeRouteTeleport.CompletedUtc is null
                ? this.activeRouteTeleport with { CompletedUtc = DateTime.UtcNow }
                : this.activeRouteTeleport;
            this.activeRouteTeleport = completedTeleport;

            if (this.IsMountedOrMounting() || this.CanMount())
            {
                this.ResetActiveRouteMountWait();
            }

            var horizontalDistance = Vector2.Distance(localPlayer.Position.ToVector2(), this.activeRoute.Destination.ToVector2());
            var shouldMountForGroundRoute = this.ShouldMountForRoute(this.activeRoute.Destination, false);
            var flightEligible = this.ShouldFly(this.activeRoute.Destination, horizontalDistance, out _);
            if (flightEligible || shouldMountForGroundRoute)
            {
                var completedAt = completedTeleport.CompletedUtc ?? DateTime.UtcNow;
                var mountWaitStartedUtc = this.MarkActiveRouteMountWait(completedAt);
                var waitedSeconds = (DateTime.UtcNow - mountWaitStartedUtc).TotalSeconds;
                var waitReason = flightEligible
                    ? $"Made it to {aetheryteName}; waiting for mount availability before flying to {fateName}."
                    : $"Made it to {aetheryteName}; waiting for mount availability before heading to {fateName}.";
                var retryReason = flightEligible
                    ? $"Made it to {aetheryteName}; trying the mount again before taking off for {fateName}."
                    : $"Made it to {aetheryteName}; trying the mount again before heading to {fateName}.";
                var mountReason = flightEligible
                    ? $"Made it to {aetheryteName}; mounting up before flying to {fateName}."
                    : $"Made it to {aetheryteName}; mounting up before heading to {fateName}.";

                if (!this.IsMountedOrMounting())
                {
                    if (!this.CanMount())
                    {
                        if (waitedSeconds < RouteTeleportMountWaitSeconds)
                        {
                            this.mainWindow.SetRouteActionStatus(waitReason, new Vector4(0.84f, 0.76f, 0.50f, 1f));
                            return true;
                        }

                        if (this.activeRoute.Kind == RouteAutomationKind.Fate)
                        {
                            this.mainWindow.SetRouteActionStatus(
                                flightEligible
                                    ? $"Made it to {aetheryteName}, but mount is still unavailable, so I'm waiting before flying to {fateName}."
                                    : $"Made it to {aetheryteName}, but mount is still unavailable, so I'm waiting before heading to {fateName}.",
                                new Vector4(0.84f, 0.76f, 0.50f, 1f));
                            return true;
                        }

                        this.activeRouteTeleport = null;
                        this.lastRouteKickUtc = DateTime.MinValue;
                        this.lastNavigationProgressPosition = localPlayer.Position;
                        this.lastNavigationProgressUtc = DateTime.UtcNow;
                        this.mainWindow.SetRouteActionStatus(
                            flightEligible
                                ? $"Made it to {aetheryteName}, but mount is still unavailable, so I'm continuing to {fateName} on foot."
                                : $"Made it to {aetheryteName}, but mount is still unavailable, so I'm heading to {fateName} on foot.",
                            new Vector4(0.84f, 0.76f, 0.50f, 1f));
                        return false;
                    }
                    else
                    {
                        if (!this.TryMountUp())
                        {
                            this.mainWindow.SetRouteActionStatus(retryReason, new Vector4(0.84f, 0.76f, 0.50f, 1f));
                            return true;
                        }

                        if (!this.mainWindow.configuration.MoveWhileMounting && !this.IsMounted())
                        {
                            this.mainWindow.SetRouteActionStatus(mountReason, new Vector4(0.84f, 0.76f, 0.50f, 1f));
                            return true;
                        }
                    }
                }
            }

            this.activeRouteTeleport = null;
            this.lastRouteKickUtc = DateTime.MinValue;
            this.lastNavigationProgressPosition = localPlayer.Position;
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            this.mainWindow.SetRouteActionStatus($"Made it to {aetheryteName}; heading to {fateName}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            return false;
        }

        if ((DateTime.UtcNow - this.activeRouteTeleport.StartedUtc).TotalSeconds < RouteTeleportTimeoutSeconds)
        {
            return true;
        }

        var failedAetheryteName = this.activeRouteTeleport.TeleportHint.Name;
        var teleportWasRequired = this.activeRouteTeleport.RequiredForRoute;
        this.activeRouteTeleport = null;
        this.lastRouteKickUtc = DateTime.MinValue;

        if (teleportWasRequired)
        {
            this.StopMovementInternal(clearRoute: true);
            this.mainWindow.SetRouteActionStatus($"The teleport to {failedAetheryteName} never finished, so I canceled the route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return true;
        }

        this.mainWindow.SetRouteActionStatus($"The teleport to {failedAetheryteName} never finished, so I'm heading out from here instead.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return false;
    }

    internal void StopRouteFromUi()
    {
        this.StopEverythingFromUi("Stop requested from UI (route)");
    }

    internal void StopEverythingFromUi(string reason = "Stop requested from UI")
    {
        try
        {
            using var activity = this.mainWindow.PushActivityContext(ActivityJournalOrigin.Manual, "Stop");
            this.mainWindow.RecordManualActivity("Stop", reason);

            var hadContinuous = this.mainWindow.DisableContinuousFateAutomation();
            this.mainWindow.pluginLog?.Information("GlobalStop: DisableContinuousFateAutomation returned {HadContinuous}", hadContinuous);

            this.mainWindow.ClearPendingPostFateMount();
            this.mainWindow.pendingFateChainContinuation = null;
            this.mainWindow.pluginLog?.Information("GlobalStop: Cleared pending post-fate mount and fate chain continuation");

            // Stop periodic audit if running
            try { this.mainWindow.selfAuditService?.StopPeriodicAudit(); this.mainWindow.pluginLog?.Information("GlobalStop: Stopped self-audit service"); } catch (Exception ex) { this.mainWindow.pluginLog?.Warning(ex, "GlobalStop: selfAuditService.StopPeriodicAudit threw"); }

            // Forcefully stop combat engines and movement
            try { this.ForceStopAllCombatEngines(); this.mainWindow.pluginLog?.Information("GlobalStop: ForceStopAllCombatEngines completed"); } catch (Exception ex) { this.mainWindow.pluginLog?.Warning(ex, "GlobalStop: ForceStopAllCombatEngines threw"); }
            try { this.StopMovementInternal(clearRoute: true); this.mainWindow.pluginLog?.Information("GlobalStop: StopMovementInternal(clearRoute:true) completed"); } catch (Exception ex) { this.mainWindow.pluginLog?.Warning(ex, "GlobalStop: StopMovementInternal threw"); }
            try { this.EnsureStopMovement("StopEverythingFromUi"); this.mainWindow.pluginLog?.Information("GlobalStop: EnsureStopMovement invoked"); } catch (Exception ex) { this.mainWindow.pluginLog?.Warning(ex, "GlobalStop: EnsureStopMovement threw"); }
            try { _ = this.TryExecuteGameCommand("/qst stop"); this.mainWindow.pluginLog?.Information("GlobalStop: issued /qst stop"); } catch (Exception ex) { this.mainWindow.pluginLog?.Warning(ex, "GlobalStop: /qst stop threw"); }
            try { this.movementIpc.CancelAllPathfinds(); this.mainWindow.pluginLog?.Information("GlobalStop: CancelAllPathfinds invoked"); } catch (Exception ex) { this.mainWindow.pluginLog?.Warning(ex, "GlobalStop: CancelAllPathfinds threw"); }
            try { _ = this.movementIpc.AbortLifestream(); this.mainWindow.pluginLog?.Information("GlobalStop: AbortLifestream invoked"); } catch (Exception ex) { this.mainWindow.pluginLog?.Warning(ex, "GlobalStop: AbortLifestream threw"); }
            try { this.HardResetAutomationStateAfterStop(); this.mainWindow.pluginLog?.Information("GlobalStop: HardResetAutomationStateAfterStop completed"); } catch (Exception ex) { this.mainWindow.pluginLog?.Warning(ex, "GlobalStop: HardResetAutomationStateAfterStop threw"); }

            this.mainWindow.SetRouteActionStatus(
                hadContinuous ? "Stopped everything; continuous FATE automation is off." : "Stopped everything.",
                new Vector4(0.92f, 0.42f, 0.42f, 1f));
            this.mainWindow.UpdateAutomationStageSnapshot();

            // Emit a structured telemetry snapshot so runtime logs can be used to assert all subsystems are stopped
            try { this.EmitStopTelemetrySnapshot(reason); } catch (Exception ex) { this.mainWindow.pluginLog?.Warning(ex, "GlobalStop: EmitStopTelemetrySnapshot threw"); }
        }
        catch (Exception ex)
        {
            this.mainWindow.pluginLog?.Warning(ex, "StopEverythingFromUi threw");
        }
    }

    internal void EmitStopTelemetrySnapshot(string source)
    {
        var activeRouteKey = this.activeRoute?.FateKey ?? "<null>";
        var activeArrivalKey = this.activeArrival?.FateKey ?? "<null>";
        var activeFateKey = this.mainWindow.activeFateInteraction?.FateKey ?? "<null>";
        var pendingPostMount = this.mainWindow.pendingPostFateMount is not null;
        var pendingChain = this.mainWindow.pendingFateChainContinuation is not null;
        var continuous = this.mainWindow.configuration?.EnableContinuousFateAutomation ?? false;

        this.mainWindow.pluginLog?.Information(
            "StopSnapshot {Source}: activeRoute={ActiveRoute} activeArrival={ActiveArrival} activeFateInteraction={ActiveFate} pendingPostFateMount={PendingPost} pendingFateChainContinuation={PendingChain} continuousAutomation={Continuous}",
            source,
            activeRouteKey,
            activeArrivalKey,
            activeFateKey,
            pendingPostMount,
            pendingChain,
            continuous);
    }

    // Public helper to allow external triggers (commands/tests) to emit the stop snapshot
    public void TriggerStopSnapshot(string source = "manual")
    {
        try
        {
            this.mainWindow.RecordManualActivity("StopSnapshot", "Triggered stop snapshot via command", source);
            this.EmitStopTelemetrySnapshot(source);
            try { this.mainWindow.ShowToast("Stop snapshot emitted.", 2000, new Vector4(0.2f, 0.6f, 1f, 1f)); } catch { }
        }
        catch (Exception ex)
        {
            this.mainWindow.pluginLog?.Warning(ex, "TriggerStopSnapshot threw");
        }
    }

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

        this.ResetNavigationWork();

        var horizontalDistance = Vector2.Distance(localPlayer.Position.ToVector2(), destination.ToVector2());
        var mountDistanceThreshold = this.GetMountDistanceThreshold();
        var flightDistanceThreshold = this.GetFlightDistanceThreshold();
        var mountRequiredForFateRoute = this.activeRoute?.Kind == RouteAutomationKind.Fate;
        var routeMountSatisfied = this.IsMounted() || this.IsInFlight() || this.IsDiving();
        if (mountRequiredForFateRoute && !routeMountSatisfied)
        {
            if (!this.IsMountedOrMounting())
            {
                if (!this.CanMount())
                {
                    if (this.TryDeferActiveRouteRetry(destination, "Waiting for mount availability before routing to the FATE.", logWarning: false))
                    {
                        return RouteQueueAttemptResult.Deferred;
                    }

                    this.mainWindow.SetRouteActionStatus("Waiting for mount availability before routing to the FATE.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                    return RouteQueueAttemptResult.Failed;
                }

                if (!this.TryMountUp())
                {
                    this.mainWindow.SetRouteActionStatus("Trying to mount up before routing to the FATE.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                    return RouteQueueAttemptResult.Failed;
                }
            }

            this.mainWindow.SetRouteActionStatus("Mounting up before routing to the FATE.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return RouteQueueAttemptResult.Failed;
        }
        var canMount = this.CanMount();
        if (canMount || this.IsMountedOrMounting())
        {
            this.ResetActiveRouteMountWait();
        }

        var shouldMount = this.ShouldMountForRoute(destination, false) && canMount;
        var flightEligible = this.ShouldFly(destination, horizontalDistance, out var flightReason);
        var shouldFly = flightEligible;
        var currentlyAirborne = this.IsInFlight() || this.IsDiving();

        if (flightEligible && !this.IsMounted() && !this.IsDiving())
        {
            if (!this.IsMountedOrMounting() && !canMount)
            {
                var mountWaitStartedUtc = this.MarkActiveRouteMountWait(DateTime.UtcNow);
                if ((DateTime.UtcNow - mountWaitStartedUtc).TotalSeconds < RouteTeleportMountWaitSeconds)
                {
                    if (this.TryDeferActiveRouteRetry(destination, "I'd rather fly this route, but your mount isn't ready yet.", logWarning: false))
                    {
                        return RouteQueueAttemptResult.Deferred;
                    }

                    this.mainWindow.SetRouteActionStatus("I'd rather fly this route, but your mount isn't ready yet.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                    return RouteQueueAttemptResult.Failed;
                }

                shouldFly = false;
                flightEligible = false;
                flightReason = $"ground-only: mount unavailable after waiting {RouteTeleportMountWaitSeconds:0}s";
                if (mountRequiredForFateRoute)
                {
                    if (this.TryDeferActiveRouteRetry(destination, "Mount is still unavailable; waiting before routing to the FATE.", logWarning: false))
                    {
                        return RouteQueueAttemptResult.Deferred;
                    }

                    this.mainWindow.SetRouteActionStatus("Mount is still unavailable; waiting before routing to the FATE.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                    return RouteQueueAttemptResult.Failed;
                }

                this.mainWindow.SetRouteActionStatus("Mount stayed unavailable, so I'm continuing on foot.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            }

            if (!this.IsMountedOrMounting())
            {
                if (!this.TryMountUp())
                {
                    this.mainWindow.SetRouteActionStatus("Still trying to mount up before we take off.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                    return RouteQueueAttemptResult.Failed;
                }

                if (!this.mainWindow.configuration.MoveWhileMounting && !this.IsMounted())
                {
                    this.mainWindow.SetRouteActionStatus("Mounting up before takeoff.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                    return RouteQueueAttemptResult.Failed;
                }
            }
        }

        if (!flightEligible && !this.IsMounted() && shouldMount)
        {
            if (!this.TryMountUp() && !this.mainWindow.configuration.MoveWhileMounting)
            {
                this.mainWindow.SetRouteActionStatus("Couldn't get a mount for this route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                return RouteQueueAttemptResult.Failed;
            }

            if (!this.mainWindow.configuration.MoveWhileMounting && !this.IsMounted())
            {
                return RouteQueueAttemptResult.Failed;
            }
        }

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
        Task<List<Vector3>>? task;
        using (this.mainWindow.ProfileRuntimeScope("TryQueueRouteNavigation.PathRequest", 8d, $"flying={shouldFly}, directOnly={directOnly}", reportWarning: false))
        {
            task = directOnly
            ? this.movementIpc.PathfindCancelable(pathStart, destination, shouldFly, cancellation.Token)
            : this.BuildCombinedPathAsync(localPlayer.Position, destination, landingDistance, currentlyAirborne, cancellation.Token);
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

        return RouteQueueAttemptResult.Queued;
    }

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
                var retryTask = this.movementIpc.PathfindCancelable(localPlayer.Position, this.routeNavigation.Destination, this.routeNavigation.Flying, retryCancellation.Token);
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

        if (this.movementIpc.IsPathRunning() || this.movementIpc.IsSimpleMovePathfindInProgress())
        {
            this.mainWindow.SetRouteActionStatus($"Near {this.activeArrival.FateName}; coming in to land.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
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

    internal void ApplyNavigationWatchdog()
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        if (this.activeRoute is null)
        {
            this.ClearRouteStallHistory();
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            this.lastNavigationProgressPosition = this.mainWindow.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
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

    internal void StopMovementInternal(bool clearRoute)
    {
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

    // Ensures all combat engine state and pending actions are forcefully stopped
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
        var retryTask = this.movementIpc.PathfindCancelable(groundStart, destination, flying: false, retryCancellation.Token);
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

        var groundPath = await groundPathTask.ConfigureAwait(false);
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
        var flyingPathTask = this.movementIpc.PathfindCancelable(flyingStart, landingPoint.Value, flying: true, cancellationToken);
        if (flyingPathTask is null)
        {
            return [];
        }

        var flyingPath = await flyingPathTask.ConfigureAwait(false);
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
            && this.routeMountChoices.Any(choice => choice.RowId == preferredMount)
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

        return ClientInterop.IsActionReady(ActionType.GeneralAction, 23)
            && ClientInterop.UseAction(ActionType.GeneralAction, 23);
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
        => this.mainWindow.condition[InFlightCondition];

    internal bool IsDiving()
        => this.mainWindow.condition[DivingCondition];

    private static List<Vector3> TrimWaypointsNearPlayer(List<Vector3> waypoints, Vector3 playerPosition)
    {
        if (waypoints.Count == 0)
        {
            return waypoints;
        }

        var trimmed = waypoints
            .SkipWhile(point => Vector2.DistanceSquared(playerPosition.ToVector2(), point.ToVector2()) < 16f)
            .ToList();
        return trimmed.Count > 0 ? trimmed : waypoints;
    }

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

    internal sealed record RouteTeleportState(AetheryteRouteHint TeleportHint, DateTime StartedUtc, Vector3 StartPosition, bool RequiredForRoute, DateTime? CompletedUtc);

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
