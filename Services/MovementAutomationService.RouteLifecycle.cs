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

        if (!fate.CanRoute || (liveFate is not null
            && !FateLifecyclePolicy.CanRoute((byte)liveFate.State, liveFate.Progress, liveFate.TimeRemaining)))
        {
            this.mainWindow.SetRouteActionStatus($"{fate.Name} is ending, expired or unavailable; route not started.", new Vector4(.92f,.42f,.42f,1));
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

        this.ResetNavigationWork(forceStopPlayback: true);
        this.activeArrival = null;
        if (this.mainWindow.activeFateInteraction is { } activeInteraction)
        {
            this.mainWindow.StopAnyCombatSession(activeInteraction, null, clearInteraction: false);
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

        this.ResetNavigationWork(forceStopPlayback: true);
        this.activeArrival = null;
        if (this.mainWindow.activeFateInteraction is { } activeInteraction)
        {
            this.mainWindow.StopAnyCombatSession(activeInteraction, null, clearInteraction: false);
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
            RouteAutomationKind.Position,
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

        if (nearestAetheryte is null || this.mainWindow.UseFarmingEconomyTravel)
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

        this.ResetNavigationWork(forceStopPlayback: true);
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
            var now = DateTime.UtcNow;
            if ((now - this.activeRouteTeleport.RequestedUtc).TotalSeconds >= RouteTeleportTimeoutSeconds)
            {
                var required = this.activeRouteTeleport.RequiredForRoute;
                this.activeRouteTeleport = null;
                if (required) this.StopMovementInternal(clearRoute: true);
                this.mainWindow.SetRouteActionStatus("Teleport could not start before its deadline.", new Vector4(.92f, .42f, .42f, 1));
                return required;
            }
            var aetheryteName = this.activeRouteTeleport.TeleportHint.Name;
            if (!this.IsMounted() && !this.mainWindow.configuration.ForceWalking && !this.suppressAutoMountForCurrentRoute
                && (now - this.activeRouteTeleport.RequestedUtc).TotalSeconds < RouteTeleportMountWaitSeconds)
            {
                if (!this.IsMountedOrMounting() && this.CanMount())
                {
                    this.TryMountUp();
                }

                this.mainWindow.SetRouteActionStatus($"Mounting up before teleporting to {aetheryteName}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                return true;
            }

            var localPlayerPosition = localPlayer.Position;
            if ((now - this.activeRouteTeleport.LastAttemptUtc).TotalSeconds < 2) return true;
            this.activeRouteTeleport = this.activeRouteTeleport with { LastAttemptUtc = now };
            if (!this.mainWindow.TryTeleportToAetheryte(this.activeRouteTeleport.TeleportHint))
            {
                this.mainWindow.SetRouteActionStatus($"Waiting to teleport to {aetheryteName}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                return true;
            }

            this.activeRouteTeleport = this.activeRouteTeleport with
            {
                StartedUtc = DateTime.UtcNow,
                StartPosition = localPlayerPosition,
            };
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

            if (this.IsMounted())
            {
                this.ResetActiveRouteMountWait();
            }

            var horizontalDistance = Vector2.Distance(localPlayer.Position.ToVector2(), this.activeRoute.Destination.ToVector2());
            var shouldMountForGroundRoute = this.ShouldMountForRoute(this.activeRoute.Destination, false);
            var flightEligible = this.ShouldFly(this.activeRoute.Destination, horizontalDistance, out _);
            if ((flightEligible || shouldMountForGroundRoute)
                && !this.mainWindow.configuration.ForceWalking && !this.suppressAutoMountForCurrentRoute)
            {
                var completedAt = completedTeleport.CompletedUtc ?? DateTime.UtcNow;
                var mountWaitStartedUtc = this.MarkActiveRouteMountWait(completedAt);
                var waitedSeconds = (DateTime.UtcNow - mountWaitStartedUtc).TotalSeconds;
                if (!this.IsMounted() && waitedSeconds >= RouteTeleportMountWaitSeconds)
                {
                    this.suppressAutoMountForCurrentRoute = true;
                    this.activeRouteTeleport = null;
                    this.mainWindow.SetRouteActionStatus($"Mount unavailable; continuing to {fateName} on foot.", new Vector4(.84f, .76f, .50f, 1));
                    return false;
                }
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
        var hadContinuous = this.mainWindow.configuration.EnableContinuousFateAutomation;
        // Disable the controller before optional persistence or journal work can fail.
        this.mainWindow.configuration.EnableContinuousFateAutomation = false;
        void Attempt(Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                try { this.mainWindow.pluginLog?.Warning(ex, "Global stop cleanup failed; continuing remaining actions."); }
                catch { /* Logging must not prevent the next stop operation. */ }
            }
        }
        Attempt(() => this.mainWindow.DisableContinuousFateAutomation());
        Attempt(this.mainWindow.CancelFarmingOwnedWork);
        Attempt(this.mainWindow.ClearPendingPostFateMount);
        this.mainWindow.pendingFateChainContinuation = null;
        Attempt(this.ForceStopAllCombatEngines);
        Attempt(() => this.StopMovementInternal(clearRoute: true));
        Attempt(() => this.EnsureStopMovement("StopEverythingFromUi"));
        Attempt(() => this.TryExecuteGameCommand("/qst stop"));
        Attempt(() => this.movementIpc.CancelAllPathfinds());
        Attempt(() => this.movementIpc.AbortLifestream());
        Attempt(this.HardResetAutomationStateAfterStop);
        Attempt(this.mainWindow.configuration.Save);
        Attempt(() => this.mainWindow.RecordManualActivity("Stop", reason));
        Attempt(() => this.mainWindow.SetRouteActionStatus(hadContinuous ? "Stopped everything; continuous FATE automation is off." : "Stopped everything.", new Vector4(.92f,.42f,.42f,1)));
        Attempt(this.mainWindow.UpdateAutomationStageSnapshot);
        Attempt(() => this.EmitStopSnapshot(reason));
    }
    internal void EmitStopSnapshot(string source)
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

    public void TriggerStopSnapshot(string source = "manual")
    {
        try
        {
            this.mainWindow.RecordManualActivity("StopSnapshot", "Triggered stop snapshot via command", source);
            this.EmitStopSnapshot(source);
            try { this.mainWindow.ShowToast("Stop snapshot emitted.", 2000, new Vector4(0.2f, 0.6f, 1f, 1f)); } catch { }
        }
        catch (Exception ex)
        {
            this.mainWindow.pluginLog?.Warning(ex, "TriggerStopSnapshot threw");
        }
    }
}
