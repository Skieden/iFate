using System.Numerics;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.System.Memory;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using iFate.Services;
using iFate.Services.Combat;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly ConditionFlag InFlightCondition = (ConditionFlag)77;
    private static readonly ConditionFlag DivingCondition = (ConditionFlag)81;
    private const float FateArrivalDistance = 20f;
    private const float FateInteriorArrivalRadiusFactor = 0.25f;
    private const float FateInteriorArrivalRadiusMin = 4f;
    private const float FateInteriorArrivalRadiusMax = 8f;
    private const float RouteStartupGraceSeconds = 6f;
    private const float ArrivalActionCooldownSeconds = 1f;
    private const double ArrivalLandingRetrySeconds = 3d;
    private const float RouteTeleportMinDirectDistance = 300f;
    private const float RouteTeleportMinSavings = 150f;
    private const float RouteTeleportCompletionDistance = 90f;
    private const float RouteTeleportMinEfficiencyRatio = 1.35f;
    private const double RouteTeleportTimeoutSeconds = 12d;
    private const double RouteTeleportMountWaitSeconds = 12d;
    private const float RoutePathStartSnapHorizontalRadius = 6f;
    private const float RoutePathStartSnapVerticalRadius = 15f;
    private const float WaypointProgressThreshold = 0.5f;
    private const double WaypointProgressWindowMilliseconds = 500d;
    private const double WaypointRestartGraceSeconds = 5d;
    private const double RouteRetryBaseDelaySeconds = 1.25d;
    private const double RouteRetryStepDelaySeconds = 0.75d;
    private const double RouteRetryMaxDelaySeconds = 4d;
    private const double RouteRetryWarningCooldownSeconds = 6d;
    private const double RouteRetryStatusCooldownSeconds = 1.5d;
    private const double RouteUnstuckJumpCooldownSeconds = 6d;
    private const double RouteRepeatedStallWindowSeconds = 12d;
    private const int RouteRepeatedStallSimpleMoveThreshold = 2;
    private const float ShortRouteMountBypassMinimumDistance = 35f;

    private readonly MovementIpc movementIpc;
    private readonly List<RouteMountChoice> routeMountChoices = [];
    private DateTime lastRouteMountRefreshUtc = DateTime.MinValue;
    private RouteNavigationState routeNavigation = new();
    private ActiveRouteState? activeRoute;
    private ActiveArrivalState? activeArrival;
    private RouteTeleportState? activeRouteTeleport;
    private DateTime lastRouteKickUtc = DateTime.MinValue;
    private Vector3 lastNavigationProgressPosition = Vector3.Zero;
    private DateTime lastNavigationProgressUtc = DateTime.MinValue;
    private DateTime lastArrivalActionUtc = DateTime.MinValue;
    private DateTime lastArrivalLandingRequestUtc = DateTime.MinValue;
    private Vector3 lastArrivalLandingPoint = Vector3.Zero;
    private DateTime deferredRouteRetryUtc = DateTime.MinValue;
    private DateTime lastDeferredRouteRetryWarningUtc = DateTime.MinValue;
    private DateTime lastDeferredRouteRetryStatusUtc = DateTime.MinValue;
    private DateTime lastUnstuckJumpUtc = DateTime.MinValue;
    private DateTime lastRouteStallUtc = DateTime.MinValue;
    private int deferredRouteRetryCount;
    private int recentRouteStallCount;

    private void UpdateMovementController()
    {
        using var scope = this.ProfileRuntimeFunction(12d);

        if (!this.clientState.IsLoggedIn)
        {
            this.StopMovementInternal(clearRoute: true);
            this.UpdateAutomationStageSnapshot();
            return;
        }

        if (this.IsAutomationSafetyLockoutActive())
        {
            this.UpdateAutomationStageSnapshot();
            return;
        }

        if (this.pendingPostFateMount is not null)
        {
            this.UpdateAutomationStageSnapshot();
            return;
        }

        try
        {
            this.RefreshRouteMountChoices();
            this.UpdateActiveRouteSnapshot();
            if (!this.ValidateAutomationRouteAndArrivalContext())
            {
                return;
            }

            if (this.activeArrival is not null)
            {
                this.ProcessArrivalFinalization();
            }
            else
            {
                this.ProcessFateInteractionAutomation();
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

            this.ApplyNavigationWatchdog();
            this.EnsureRouteNavigation();
        }
        finally
        {
            this.UpdateAutomationStageSnapshot();
        }
    }

    private void DisposeMovementController()
    {
        this.StopMovementInternal(clearRoute: true);
    }

    private void DrawMovementSettings()
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Movement");

        var navReady = this.movementIpc.IsVnavmeshReady();
        var lifeReady = this.movementIpc.IsLifestreamAvailable();
        ImGui.TextColored(navReady ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f), navReady
            ? "vnavmesh is ready for automatic routing."
            : "vnavmesh is unavailable or still building its mesh, so auto-routing cannot start yet.");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), lifeReady
            ? "Lifestream is available for auxiliary teleport commands."
            : "Lifestream was not detected; teleport helpers stay manual.");

        var useNavigation = this.configuration.UseNavigation;
        if (ImGui.Checkbox("Use vnavmesh navigation", ref useNavigation))
        {
            var previousValue = this.configuration.UseNavigation;
            this.configuration.UseNavigation = useNavigation;
            this.configuration.Save();
            this.RecordSettingChange("Use vnavmesh navigation", previousValue, useNavigation, "Movement settings");
            if (!useNavigation)
            {
                this.StopMovementInternal(clearRoute: true);
                this.SetRouteActionStatus("Automatic movement disabled.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            }
        }

        var forceWalking = this.configuration.ForceWalking;
        if (ImGui.Checkbox("Force walking routes", ref forceWalking))
        {
            var previousValue = this.configuration.ForceWalking;
            this.configuration.ForceWalking = forceWalking;
            this.configuration.Save();
            this.RecordSettingChange("Force walking routes", previousValue, forceWalking, "Movement settings");
        }

        var movementRouting = this.configuration.MovementRouting;
        if (ImGui.BeginCombo("Route execution", GetMovementRoutingDisplayName(movementRouting)))
        {
            foreach (var routing in Enum.GetValues<MovementRoutingKind>())
            {
                var isSelected = routing == movementRouting;
                if (ImGui.Selectable(GetMovementRoutingDisplayName(routing), isSelected))
                {
                    var previousValue = this.configuration.MovementRouting;
                    this.configuration.MovementRouting = routing;
                    this.configuration.Save();
                    this.RecordSettingChange("Route execution", GetMovementRoutingDisplayName(previousValue), GetMovementRoutingDisplayName(routing), "Movement settings");
                    movementRouting = routing;
                }

                if (isSelected)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Full route playback follows the whole vnavmesh waypoint list into the FATE. Staged objective handoff stops at the computed landing or approach handoff and lets arrival or NPC automation finish.");

        var moveWhileMounting = this.configuration.MoveWhileMounting;
        if (ImGui.Checkbox("Move while mounting up", ref moveWhileMounting))
        {
            var previousValue = this.configuration.MoveWhileMounting;
            this.configuration.MoveWhileMounting = moveWhileMounting;
            this.configuration.Save();
            this.RecordSettingChange("Move while mounting up", previousValue, moveWhileMounting, "Movement settings");
        }

        var automateFateInteraction = this.configuration.AutoAcceptFateDialogs && this.configuration.AutoInteractFateTargets;
        if (ImGui.Checkbox("Automate FATE prompts and NPC interaction", ref automateFateInteraction))
        {
            var previousValue = this.configuration.AutoAcceptFateDialogs && this.configuration.AutoInteractFateTargets;
            this.configuration.AutoAcceptFateDialogs = automateFateInteraction;
            this.configuration.AutoInteractFateTargets = automateFateInteraction;
            this.configuration.Save();
            this.RecordSettingChange("Automate FATE prompts and NPC interaction", previousValue, automateFateInteraction, "Automation settings");
        }
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "One main switch now covers prompt acceptance and nearby FATE-object interaction. Expand details only if you want to split them again.");

        if (ImGui.CollapsingHeader("Interaction details##iFateInteractionAutomationDetails", ImGuiTreeNodeFlags.SpanAvailWidth))
        {
            var autoAcceptFateDialogs = this.configuration.AutoAcceptFateDialogs;
            if (ImGui.Checkbox("Auto-accept FATE dialogs", ref autoAcceptFateDialogs))
            {
                var previousValue = this.configuration.AutoAcceptFateDialogs;
                this.configuration.AutoAcceptFateDialogs = autoAcceptFateDialogs;
                this.configuration.Save();
                this.RecordSettingChange("Auto-accept FATE dialogs", previousValue, autoAcceptFateDialogs, "Automation settings");
            }

            var autoInteractFateTargets = this.configuration.AutoInteractFateTargets;
            if (ImGui.Checkbox("Auto-interact nearby FATE NPCs/objects", ref autoInteractFateTargets))
            {
                var previousValue = this.configuration.AutoInteractFateTargets;
                this.configuration.AutoInteractFateTargets = autoInteractFateTargets;
                this.configuration.Save();
                this.RecordSettingChange("Auto-interact nearby FATE NPCs/objects", previousValue, autoInteractFateTargets, "Automation settings");
            }

            var npcFateActionEngine = this.configuration.NpcFateActionEngine;
            if (ImGui.BeginCombo("NPC FATE action engine", GetNpcFateActionEngineDisplayName(npcFateActionEngine)))
            {
                foreach (var engine in Enum.GetValues<NpcFateActionEngineKind>())
                {
                    var isSelected = engine == npcFateActionEngine;
                    if (ImGui.Selectable(GetNpcFateActionEngineDisplayName(engine), isSelected))
                    {
                        var previousValue = this.configuration.NpcFateActionEngine;
                        this.configuration.NpcFateActionEngine = engine;
                        this.configuration.Save();
                        this.RecordSettingChange("NPC FATE action engine", GetNpcFateActionEngineDisplayName(previousValue), GetNpcFateActionEngineDisplayName(engine), "Automation settings");
                        npcFateActionEngine = engine;
                    }

                    if (isSelected)
                    {
                        ImGui.SetItemDefaultFocus();
                    }
                }

                ImGui.EndCombo();
            }

            ImGui.TextColored(
                new Vector4(0.68f, 0.68f, 0.74f, 1f),
                "Manual leaves escort and collection targets to you. Nearby only keeps the old click-when-close behavior. Locate, walk, and interact will acquire an event NPC/object inside the live FATE and path over before opening it.");
        }

        var autoLevelSyncAtFates = this.configuration.AutoLevelSyncAtFates;
        if (ImGui.Checkbox("Auto level sync at FATEs", ref autoLevelSyncAtFates))
        {
            var previousValue = this.configuration.AutoLevelSyncAtFates;
            this.configuration.AutoLevelSyncAtFates = autoLevelSyncAtFates;
            this.configuration.Save();
            this.RecordSettingChange("Auto level sync at FATEs", previousValue, autoLevelSyncAtFates, "Automation settings");
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "iFate owns routing, landing, level sync, and nearby FATE prompt handling. The selected combat engine takes over only after the arrival flow clears.");

        this.DrawCombatEngineSettings();

        var mountUpDistance = this.configuration.MountUpDistance;
        if (ImGui.InputFloat("Mount up distance", ref mountUpDistance, 1f, 5f, "%.1f"))
        {
            var previousValue = this.configuration.MountUpDistance;
            this.configuration.MountUpDistance = Math.Clamp(mountUpDistance, 0.1f, 100f);
            this.configuration.Save();
            this.RecordSettingChange("Mount up distance", previousValue, this.configuration.MountUpDistance, "Movement settings");
        }

        var flightBiasDistance = this.configuration.FlightBiasDistance;
        if (ImGui.InputFloat("Flight priority distance", ref flightBiasDistance, 1f, 5f, "%.1f"))
        {
            var previousValue = this.configuration.FlightBiasDistance;
            this.configuration.FlightBiasDistance = Math.Clamp(flightBiasDistance, 0.1f, 100f);
            this.configuration.Save();
            this.RecordSettingChange("Flight priority distance", previousValue, this.configuration.FlightBiasDistance, "Movement settings");
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            $"Ground mount bias kicks in at {this.GetMountDistanceThreshold():0.0}y. Flight bias kicks in at {this.GetFlightDistanceThreshold():0.0}y when the territory supports flight.");

        var landingDistance = this.configuration.LandingDistance;
        if (ImGui.InputFloat("Landing distance", ref landingDistance, 0.5f, 2f, "%.1f"))
        {
            var previousValue = this.configuration.LandingDistance;
            this.configuration.LandingDistance = Math.Clamp(landingDistance, 0f, 50f);
            this.configuration.Save();
            this.RecordSettingChange("Landing distance", previousValue, this.configuration.LandingDistance, "Movement settings");
        }

        var resetCooldown = this.configuration.NavResetCooldownSeconds;
        if (ImGui.InputFloat("Anti-stuck cooldown", ref resetCooldown, 0.25f, 1f, "%.1f"))
        {
            var previousValue = this.configuration.NavResetCooldownSeconds;
            this.configuration.NavResetCooldownSeconds = Math.Clamp(resetCooldown, 0.25f, 30f);
            this.configuration.Save();
            this.RecordSettingChange("Anti-stuck cooldown", previousValue, this.configuration.NavResetCooldownSeconds, "Movement settings");
        }

        var resetThreshold = this.configuration.NavResetThreshold;
        if (ImGui.InputFloat("Anti-stuck threshold", ref resetThreshold, 0.25f, 1f, "%.1f"))
        {
            var previousValue = this.configuration.NavResetThreshold;
            this.configuration.NavResetThreshold = Math.Clamp(resetThreshold, 0.25f, 20f);
            this.configuration.Save();
            this.RecordSettingChange("Anti-stuck threshold", previousValue, this.configuration.NavResetThreshold, "Movement settings");
        }

        this.DrawRouteMountSelector();

        var lifestreamCommand = this.configuration.LifestreamCommand ?? string.Empty;
        if (ImGui.InputText("Lifestream command", ref lifestreamCommand, 100))
        {
            var previousValue = this.configuration.LifestreamCommand ?? string.Empty;
            this.configuration.LifestreamCommand = lifestreamCommand.Trim();
            this.configuration.Save();
            this.RecordSettingChange("Lifestream command", previousValue, this.configuration.LifestreamCommand, "Movement settings");
        }

        if (ImGui.Button("Run Lifestream", new Vector2(120f, 0f)))
        {
            this.TryRunConfiguredLifestreamCommand();
        }

        ImGui.SameLine();
        if (ImGui.Button("Abort Lifestream", new Vector2(120f, 0f)))
        {
            this.RecordManualActivity("Lifestream", "Abort requested");
            if (this.movementIpc.AbortLifestream())
            {
                this.SetRouteActionStatus("Asked Lifestream to stop.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            }
            else
            {
                this.SetRouteActionStatus("Lifestream stop isn't available right now.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            }
        }
    }

    private void DrawOptInAutomationSettings()
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Automation opt-ins");

        var continuousFateAutomation = this.configuration.EnableContinuousFateAutomation;
        if (ImGui.Checkbox("Continuously detect, route, and clear live FATEs", ref continuousFateAutomation))
        {
            this.SetContinuousFateAutomationEnabled(continuousFateAutomation, "Automation settings");
        }

        ImGui.BeginDisabled(!this.HasContinuousFateAutomationArmed());
        if (ImGui.Button("Turn off continuous farming"))
        {
            this.StopContinuousFateAutomationFromUi();
        }
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("Disable continuous FATE automation and cancel any active route, arrival, or combat handoff it started.");
        }

        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), "Disclaimer: this can trigger long-running unattended automation cycles.");
        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Reason: use this when you want uninterrupted farm loops across multiple live FATEs.");

        var preventAfkWhileAutomating = this.configuration.PreventAfkWhileAutomating;
        if (ImGui.Checkbox("Prevent AFK while automation is armed", ref preventAfkWhileAutomating))
        {
            var previousValue = this.configuration.PreventAfkWhileAutomating;
            this.configuration.PreventAfkWhileAutomating = preventAfkWhileAutomating;
            this.configuration.Save();
            this.RecordSettingChange("Prevent AFK while automation is armed", previousValue, preventAfkWhileAutomating, "Automation settings");
        }

        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), "Disclaimer: keepalive behavior sends periodic anti-idle input while automation is active.");
        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Reason: use this to avoid AFK interruptions during long automation sessions.");

        var enableCombatMobility = this.configuration.EnableCombatMobility;
        if (ImGui.Checkbox("Combat approach assist", ref enableCombatMobility))
        {
            var previousValue = this.configuration.EnableCombatMobility;
            this.configuration.EnableCombatMobility = enableCombatMobility;
            this.configuration.Save();
            this.RecordSettingChange("Combat approach assist", previousValue, enableCombatMobility, "Combat settings");
        }

        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), "Disclaimer: movement corrections during combat can alter your manual positioning.");
        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Reason: use this when your combat backend stalls because targets stay out of range.");

        var enableCombatAvoidance = this.configuration.EnableCombatAvoidance;
        if (ImGui.Checkbox("Combat telegraph avoidance", ref enableCombatAvoidance))
        {
            var previousValue = this.configuration.EnableCombatAvoidance;
            this.configuration.EnableCombatAvoidance = enableCombatAvoidance;
            this.configuration.Save();
            this.RecordSettingChange("Combat telegraph avoidance", previousValue, enableCombatAvoidance, "Combat settings");
        }

        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), "Disclaimer: reposition decisions are heuristic and may differ from your preferred movement path.");
        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Reason: use this to reduce avoidable telegraph hits during automated combat handoff.");

        var useNewSystem = this.configuration.UseNewAvoidanceSystem;
        if (ImGui.Checkbox("Use new avoidance system (experimental)", ref useNewSystem))
        {
            this.configuration.UseNewAvoidanceSystem = useNewSystem;
            this.configuration.Save();
        }

        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), "Disclaimer: experimental behavior can change and may need tuning between builds.");
        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Reason: use this to test predictive hazard handling and improved safe-position scoring.");
    }

    private void DrawRouteMountSelector()
    {
        // Disabled: route mount selector removed from iFate UI to avoid duplicate dropdowns.
        return;
    }

    private static string GetMovementRoutingDisplayName(MovementRoutingKind routing)
        => routing switch
        {
            MovementRoutingKind.StagedObjectiveHandoff => "Staged objective handoff",
            _ => "Full route playback",
        };

    private void StartRouteToFate(FateViewModel fate, ActivityJournalOrigin origin = ActivityJournalOrigin.Manual, string trigger = "Route requested")
    {
        using var activityScope = this.PushActivityContext(origin, "Routing", fate.Key, fate.Name);
        this.RecordActivity(origin, "Routing", trigger, $"Preparing route to {fate.Name} in {fate.ZoneName}; distance={fate.Distance:0.0}, urgency={fate.UrgencyLabel}, type={fate.FateTypeLabel}.", fate.Key, fate.Name);
        this.ClearAutomationSafetyLockout();

        var liveFate = this.GetLiveFateByKey(fate.Key);
        if (this.clientState.TerritoryType == fate.TerritoryTypeRowId && liveFate is null)
        {
            this.SetRouteActionStatus($"{fate.Name} dropped off the live list.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (!this.configuration.UseNavigation)
        {
            this.SetRouteActionStatus("Navigation is off in Controls.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (!this.movementIpc.IsVnavmeshReady())
        {
            this.SetRouteActionStatus("vnavmesh isn't ready yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            this.SetRouteActionStatus("Your position hasn't loaded yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (this.IsTeleportOperationActive(out var busyDetail))
        {
            this.RecordActivity(origin, "Routing", "Route blocked by active teleport", busyDetail, fate.Key, fate.Name);
            this.SetRouteActionStatus(busyDetail, new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        var routePlan = this.AssessRouteStartPlan(fate);
        if (routePlan.Mode == RouteStartMode.Unreachable)
        {
            this.SetRouteActionStatus($"{fate.Name} is in another zone, and I couldn't find an unlocked aetheryte for it.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        this.ResetNavigationWork();
        this.activeArrival = null;
        if (this.activeFateInteraction is { } activeInteraction)
        {
            this.FinalizeCombatLearningAttempt(activeInteraction, completed: false, DateTime.UtcNow);
        }

        this.activeFateInteraction = null;
        this.activeRouteTeleport = null;
        this.activeRoute = new ActiveRouteState(
            fate.Key,
            fate.Name,
            fate.TerritoryTypeRowId,
            liveFate is not null ? this.ResolveLiveFateRouteDestination(liveFate) : fate.Position,
            DateTime.UtcNow,
            RouteAutomationKind.Fate,
            DateTime.MinValue);
        this.ResetRouteRetryBackoff();
        this.ClearRouteStallHistory();
        this.lastRouteKickUtc = DateTime.MinValue;
        this.lastNavigationProgressPosition = localPlayer.Position;
        this.lastNavigationProgressUtc = DateTime.UtcNow;

        if (this.pendingPostFateMount is not null && !this.IsMounted())
        {
            this.SetRouteActionStatus($"Still finishing the post-fate mount before heading to {fate.Name}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        if (routePlan.UseTeleport && routePlan.TeleportHint is not null)
        {
            if (this.IsAtRouteAetheryte(routePlan.TeleportHint))
            {
                this.SetRouteActionStatus($"Already at {routePlan.TeleportHint.Name}; heading to {fate.Name} from here.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            }
            else if (this.TryBeginRouteTeleport(routePlan))
            {
                return;
            }

            if (routePlan.Mode == RouteStartMode.TeleportRequired)
            {
                this.activeRoute = null;
                this.SetRouteActionStatus($"Couldn't start the teleport to {routePlan.TeleportHint.Name}, so I canceled the route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                return;
            }

            this.SetRouteActionStatus($"Couldn't start the teleport to {routePlan.TeleportHint.Name}, so I'm heading out from here instead.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }
        else
        {
            this.SetRouteActionStatus($"Heading to {fate.Name}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
        }

        this.EnsureRouteNavigation();
    }

    private void StartRouteToPosition(string key, uint territoryTypeRowId, Vector3 destination, string name, ActivityJournalOrigin origin = ActivityJournalOrigin.Manual, string trigger = "Route requested")
    {
        using var activityScope = this.PushActivityContext(origin, "Routing", key, name);
        this.RecordActivity(origin, "Routing", trigger, $"Preparing route to {name} in territory {territoryTypeRowId}.", key, name);
        this.ClearAutomationSafetyLockout();

        if (!this.configuration.UseNavigation)
        {
            this.SetRouteActionStatus("Navigation is off in Controls.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (!this.movementIpc.IsVnavmeshReady())
        {
            this.SetRouteActionStatus("vnavmesh isn't ready yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            this.SetRouteActionStatus("Your position hasn't loaded yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (this.IsTeleportOperationActive(out var busyDetail))
        {
            this.RecordActivity(origin, "Routing", "Route blocked by active teleport", busyDetail, key, name);
            this.SetRouteActionStatus(busyDetail, new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        var routePlan = this.AssessRouteStartPlan(territoryTypeRowId, destination);
        if (routePlan.Mode == RouteStartMode.Unreachable)
        {
            this.SetRouteActionStatus($"{name} is in another zone, and I couldn't find an unlocked aetheryte for it.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        this.ResetNavigationWork();
        this.activeArrival = null;
        if (this.activeFateInteraction is { } activeInteraction)
        {
            this.FinalizeCombatLearningAttempt(activeInteraction, completed: false, DateTime.UtcNow);
        }

        this.activeFateInteraction = null;
        this.activeRouteTeleport = null;
        this.activeRoute = new ActiveRouteState(
            key,
            name,
            territoryTypeRowId,
            destination,
            DateTime.UtcNow,
            RouteAutomationKind.Fate,
            DateTime.MinValue);
        this.ResetRouteRetryBackoff();
        this.ClearRouteStallHistory();
        this.lastRouteKickUtc = DateTime.MinValue;
        this.lastNavigationProgressPosition = localPlayer.Position;
        this.lastNavigationProgressUtc = DateTime.UtcNow;

        if (this.pendingPostFateMount is not null && !this.IsMounted())
        {
            this.SetRouteActionStatus($"Still finishing the post-fate mount before heading to {name}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        if (routePlan.UseTeleport && routePlan.TeleportHint is not null)
        {
            if (this.IsAtRouteAetheryte(routePlan.TeleportHint))
            {
                this.SetRouteActionStatus($"Already at {routePlan.TeleportHint.Name}; heading to {name} from here.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            }
            else if (this.TryBeginRouteTeleport(routePlan))
            {
                return;
            }

            if (routePlan.Mode == RouteStartMode.TeleportRequired)
            {
                this.activeRoute = null;
                this.SetRouteActionStatus($"Couldn't start the teleport to {routePlan.TeleportHint.Name}, so I canceled the route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                return;
            }

            this.SetRouteActionStatus($"Couldn't start the teleport to {routePlan.TeleportHint.Name}, so I'm heading out from here instead.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }
        else
        {
            this.SetRouteActionStatus($"Heading to {name}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
        }

        this.EnsureRouteNavigation();
    }

    private RouteStartPlan AssessRouteStartPlan(FateViewModel fate)
        => this.AssessRouteStartPlan(fate.TerritoryTypeRowId, fate.Position);

    private RouteStartPlan AssessRouteStartPlan(uint territoryTypeRowId, Vector3 destination)
    {
        var nearestAetheryte = this.GetNearestAetheryteHint(territoryTypeRowId, destination);
        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return new RouteStartPlan(RouteStartMode.Direct, nearestAetheryte, 0f, nearestAetheryte?.WorldDistance ?? 0f);
        }

        var playerWorld = new Vector2(localPlayer.Position.X, localPlayer.Position.Z);
        var destinationWorld = new Vector2(destination.X, destination.Z);
        var directDistance = Vector2.Distance(playerWorld, destinationWorld);
        if (this.clientState.TerritoryType != territoryTypeRowId)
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
            && !this.IsAtRouteAetheryte(nearestAetheryte);

        return new RouteStartPlan(
            shouldTeleport ? RouteStartMode.TeleportPreferred : RouteStartMode.Direct,
            nearestAetheryte,
            directDistance,
            nearestAetheryte.WorldDistance);
    }

    private bool TryBeginRouteTeleport(RouteStartPlan routePlan)
    {
        if (this.activeRoute is null || routePlan.TeleportHint is null)
        {
            return false;
        }

        var localPlayer = this.objectTable.LocalPlayer;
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
        this.SetRouteActionStatus(
            routePlan.Mode == RouteStartMode.TeleportRequired
                ? $"Mounting up before teleporting to {routePlan.TeleportHint.Name}, then heading to {this.activeRoute.FateName}."
                : $"Mounting up before teleporting to {routePlan.TeleportHint.Name}; it's the quickest way to {this.activeRoute.FateName}.",
            new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true;
    }

    private bool ProcessPendingRouteTeleport()
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        if (this.activeRoute is null || this.activeRouteTeleport is null)
        {
            this.activeRouteTeleport = null;
            return false;
        }

        var localPlayer = this.objectTable.LocalPlayer;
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

                this.SetRouteActionStatus($"Mounting up before teleporting to {aetheryteName}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                return true;
            }

            if (!this.TryTeleportToAetheryte(this.activeRouteTeleport.TeleportHint))
            {
                this.SetRouteActionStatus($"Waiting to teleport to {aetheryteName}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                return true;
            }

            this.activeRouteTeleport = this.activeRouteTeleport with
            {
                StartedUtc = DateTime.UtcNow,
                StartPosition = localPlayer.Position,
            };

            this.SetRouteActionStatus($"Teleporting to {aetheryteName} now that you're mounted.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return true;
        }

        var sameTerritoryAsTarget = this.clientState.TerritoryType == this.activeRoute.TerritoryTypeRowId;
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
                            this.SetRouteActionStatus(waitReason, new Vector4(0.84f, 0.76f, 0.50f, 1f));
                            return true;
                        }

                        if (this.activeRoute.Kind == RouteAutomationKind.Fate)
                        {
                            this.SetRouteActionStatus(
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
                        this.SetRouteActionStatus(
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
                            this.SetRouteActionStatus(retryReason, new Vector4(0.84f, 0.76f, 0.50f, 1f));
                            return true;
                        }

                        if (!this.configuration.MoveWhileMounting && !this.IsMounted())
                        {
                            this.SetRouteActionStatus(mountReason, new Vector4(0.84f, 0.76f, 0.50f, 1f));
                            return true;
                        }
                    }
                }
            }

            this.activeRouteTeleport = null;
            this.lastRouteKickUtc = DateTime.MinValue;
            this.lastNavigationProgressPosition = localPlayer.Position;
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            this.SetRouteActionStatus($"Made it to {aetheryteName}; heading to {fateName}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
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
            this.SetRouteActionStatus($"The teleport to {failedAetheryteName} never finished, so I canceled the route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return true;
        }

        this.SetRouteActionStatus($"The teleport to {failedAetheryteName} never finished, so I'm heading out from here instead.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return false;
    }

    private void StopRouteFromUi()
    {
        this.StopEverythingFromUi("Stop requested from UI (route)");
    }

    private void StopEverythingFromUi(string reason = "Stop requested from UI")
    {
        try
        {
            using var activity = this.PushActivityContext(ActivityJournalOrigin.Manual, "Stop");
            this.RecordManualActivity("Stop", reason);

            var hadContinuous = this.DisableContinuousFateAutomation();
            this.pluginLog?.Information("GlobalStop: DisableContinuousFateAutomation returned {HadContinuous}", hadContinuous);

            this.ClearPendingPostFateMount();
            this.pendingFateChainContinuation = null;
            this.pluginLog?.Information("GlobalStop: Cleared pending post-fate mount and fate chain continuation");

            // Stop periodic audit if running
            try { this.selfAuditService?.StopPeriodicAudit(); this.pluginLog?.Information("GlobalStop: Stopped self-audit service"); } catch (Exception ex) { this.pluginLog?.Warning(ex, "GlobalStop: selfAuditService.StopPeriodicAudit threw"); }

            // Forcefully stop combat engines and movement
            try { this.ForceStopAllCombatEngines(); this.pluginLog?.Information("GlobalStop: ForceStopAllCombatEngines completed"); } catch (Exception ex) { this.pluginLog?.Warning(ex, "GlobalStop: ForceStopAllCombatEngines threw"); }
            try { this.StopMovementInternal(clearRoute: true); this.pluginLog?.Information("GlobalStop: StopMovementInternal(clearRoute:true) completed"); } catch (Exception ex) { this.pluginLog?.Warning(ex, "GlobalStop: StopMovementInternal threw"); }
            try { this.EnsureStopMovement("StopEverythingFromUi"); this.pluginLog?.Information("GlobalStop: EnsureStopMovement invoked"); } catch (Exception ex) { this.pluginLog?.Warning(ex, "GlobalStop: EnsureStopMovement threw"); }

            this.SetRouteActionStatus(
                hadContinuous ? "Stopped everything; continuous FATE automation is off." : "Stopped everything.",
                new Vector4(0.92f, 0.42f, 0.42f, 1f));
            this.UpdateAutomationStageSnapshot();

            // Emit a structured telemetry snapshot so runtime logs can be used to assert all subsystems are stopped
            try { this.EmitStopTelemetrySnapshot(reason); } catch (Exception ex) { this.pluginLog?.Warning(ex, "GlobalStop: EmitStopTelemetrySnapshot threw"); }
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "StopEverythingFromUi threw");
        }
    }

    private void EmitStopTelemetrySnapshot(string source)
    {
        var activeRouteKey = this.activeRoute?.FateKey ?? "<null>";
        var activeArrivalKey = this.activeArrival?.FateKey ?? "<null>";
        var activeFateKey = this.activeFateInteraction?.FateKey ?? "<null>";
        var pendingPostMount = this.pendingPostFateMount is not null;
        var pendingChain = this.pendingFateChainContinuation is not null;
        var continuous = this.configuration?.EnableContinuousFateAutomation ?? false;

        this.pluginLog?.Information(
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
            this.RecordManualActivity("StopSnapshot", "Triggered stop snapshot via command", source);
            this.EmitStopTelemetrySnapshot(source);
            try { this.ShowToast("Stop snapshot emitted.", 2000, new Vector4(0.2f, 0.6f, 1f, 1f)); } catch { }
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "TriggerStopSnapshot threw");
        }
    }

    private bool ShouldMountForRoute(Vector3 destination, bool preferMount = false)
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        if (this.configuration.ForceWalking)
        {
            return false;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return false;
        }

        var horizontalDistance = Vector2.Distance(localPlayer.Position.ToVector2(), destination.ToVector2());
        return horizontalDistance >= this.GetMountDistanceThreshold()
            || preferMount && horizontalDistance >= ShortRouteMountBypassMinimumDistance;
    }

    private float GetMountDistanceThreshold()
        => Math.Max(5f, this.configuration.MountUpDistance);

    private float GetFlightDistanceThreshold()
        => Math.Max(5f, this.configuration.FlightBiasDistance);

    private float GetOnFootFlightDistanceThreshold()
        => Math.Max(this.GetFlightDistanceThreshold(), this.GetMountDistanceThreshold());

    private float GetShortRouteMountBypassDistance()
        => Math.Max(ShortRouteMountBypassMinimumDistance, this.GetMountDistanceThreshold() * 2f);

    private DateTime MarkActiveRouteMountWait(DateTime startedUtc)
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

    private void ResetActiveRouteMountWait()
    {
        if (this.activeRoute is not { } activeRoute || activeRoute.MountUnavailableSinceUtc == DateTime.MinValue)
        {
            return;
        }

        this.activeRoute = activeRoute with { MountUnavailableSinceUtc = DateTime.MinValue };
    }

    private bool ShouldBypassMountUpForShortRoute(IReadOnlyList<Vector3> path, out float routeDistance)
    {
        routeDistance = 0f;

        if (this.activeRoute?.Kind == RouteAutomationKind.Fate)
        {
            return false;
        }

        if (!this.configuration.MoveWhileMounting
            || !this.routeNavigation.MountingUp
            || this.IsMounted()
            || this.IsDiving())
        {
            return false;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return false;
        }

        routeDistance = CalculateRemainingRouteDistance(localPlayer.Position, path);
        return routeDistance <= this.GetShortRouteMountBypassDistance();
    }

    private void TryRunConfiguredLifestreamCommand()
    {
        using var activityScope = this.PushActivityContext(ActivityJournalOrigin.Manual, "Lifestream");
        this.RecordManualActivity("Lifestream", "Run command requested", this.configuration.LifestreamCommand);
        if (string.IsNullOrWhiteSpace(this.configuration.LifestreamCommand))
        {
            this.SetRouteActionStatus("No Lifestream command is set.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (this.movementIpc.ExecuteLifestreamCommand(this.configuration.LifestreamCommand))
        {
            this.SetRouteActionStatus("Ran the configured Lifestream command.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
        }
        else
        {
            this.SetRouteActionStatus("I couldn't run the Lifestream command.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
        }
    }

    private void RefreshRouteMountChoices()
    {
        if ((DateTime.UtcNow - this.lastRouteMountRefreshUtc).TotalSeconds < 5d)
        {
            return;
        }

        this.lastRouteMountRefreshUtc = DateTime.UtcNow;
        this.routeMountChoices.Clear();
        this.routeMountChoices.Add(new RouteMountChoice(0, "Mount roulette"));

        var mountSheet = this.dataManager.GetExcelSheet<Mount>();
        if (mountSheet is null)
        {
            return;
        }

        foreach (var mount in mountSheet)
        {
            if (mount.RowId == 0 || !this.unlockState.IsMountUnlocked(mount))
            {
                continue;
            }

            var name = this.ExtractSheetText(mount, "Singular", "Name");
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

        if (this.configuration.RouteMountRowId != 0 && this.routeMountChoices.All(choice => choice.RowId != this.configuration.RouteMountRowId))
        {
            this.configuration.RouteMountRowId = 0;
            this.configuration.Save();
        }
    }

    private void UpdateActiveRouteSnapshot()
    {
        if (this.activeRoute is null)
        {
            return;
        }

        var liveFate = this.GetLiveFateByKey(this.activeRoute.FateKey);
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

    private void EnsureRouteNavigation()
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        if (this.activeRoute is null || this.activeRouteTeleport is not null || !this.configuration.UseNavigation)
        {
            return;
        }

        if (this.clientState.TerritoryType != this.activeRoute.TerritoryTypeRowId)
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

    private RouteQueueAttemptResult TryQueueRouteNavigation(Vector3 destination, string? deferredStatusMessage = null)
    {
        using var scope = this.ProfileRuntimeFunction(10d, $"destination={destination}");

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return RouteQueueAttemptResult.Failed;
        }

        IFate? liveRouteFate = null;
        if (this.activeRoute is { } activeRoute)
        {
            liveRouteFate = this.GetLiveFateByKey(activeRoute.FateKey);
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

            this.SetRouteActionStatus("vnavmesh isn't ready yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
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

                    this.SetRouteActionStatus("Waiting for mount availability before routing to the FATE.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                    return RouteQueueAttemptResult.Failed;
                }

                if (!this.TryMountUp())
                {
                    this.SetRouteActionStatus("Trying to mount up before routing to the FATE.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                    return RouteQueueAttemptResult.Failed;
                }
            }

            this.SetRouteActionStatus("Mounting up before routing to the FATE.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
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

                    this.SetRouteActionStatus("I'd rather fly this route, but your mount isn't ready yet.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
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

                    this.SetRouteActionStatus("Mount is still unavailable; waiting before routing to the FATE.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                    return RouteQueueAttemptResult.Failed;
                }

                this.SetRouteActionStatus("Mount stayed unavailable, so I'm continuing on foot.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            }

            if (!this.IsMountedOrMounting())
            {
                if (!this.TryMountUp())
                {
                    this.SetRouteActionStatus("Still trying to mount up before we take off.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                    return RouteQueueAttemptResult.Failed;
                }

                if (!this.configuration.MoveWhileMounting && !this.IsMounted())
                {
                    this.SetRouteActionStatus("Mounting up before takeoff.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                    return RouteQueueAttemptResult.Failed;
                }
            }
        }

        if (!flightEligible && !this.IsMounted() && shouldMount)
        {
            if (!this.TryMountUp() && !this.configuration.MoveWhileMounting)
            {
                this.SetRouteActionStatus("Couldn't get a mount for this route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                return RouteQueueAttemptResult.Failed;
            }

            if (!this.configuration.MoveWhileMounting && !this.IsMounted())
            {
                return RouteQueueAttemptResult.Failed;
            }
        }

        if (this.IsDiving())
        {
            shouldFly = true;
        }

        var cancellation = new CancellationTokenSource();
        var landingDistance = Math.Max(0f, this.configuration.LandingDistance);
        if (liveRouteFate is not null)
        {
            landingDistance = this.ResolveLiveFateLandingRadius(liveRouteFate);
        }

        var directOnly = !shouldFly || landingDistance <= 0f || this.IsDiving();
        var pathStart = this.ResolveGroundedRouteStartPosition(localPlayer.Position, currentlyAirborne);
        Task<List<Vector3>>? task;
        using (this.ProfileRuntimeScope("TryQueueRouteNavigation.PathRequest", 8d, $"flying={shouldFly}, directOnly={directOnly}", reportWarning: false))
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

            this.SetRouteActionStatus("I couldn't queue a path request with vnavmesh.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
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
        this.pluginLog?.Information(
            "Queued route to {Destination}; routing={Routing}, flying={Flying}, mountingUp={MountingUp}, direct={Direct}, modeReason={ModeReason}",
            destination,
            GetMovementRoutingDisplayName(this.configuration.MovementRouting),
            this.routeNavigation.Flying,
            this.routeNavigation.MountingUp,
            this.routeNavigation.Direct,
            routeModeReason);

        return RouteQueueAttemptResult.Queued;
    }

    private void ProcessNavigationState()
    {
        using var scope = this.ProfileRuntimeFunction(10d);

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
                    this.SetRouteActionStatus("The landing handoff didn't stick.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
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
                    this.SetRouteActionStatus("I mounted up, but couldn't restart the flying route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                    return;
                }

                this.lastRouteKickUtc = DateTime.UtcNow;
                this.lastNavigationProgressPosition = this.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
                this.lastNavigationProgressUtc = DateTime.UtcNow;
                return;
            }

            var destination = this.routeNavigation.Destination;
            this.EnsureStopMovement("MainWindow.Movement (MountingUp.Requeue)");
            this.routeNavigation.MountingUp = false;
            this.pluginLog?.Information("Mount-up completed; re-queuing flight route from current position to {Destination}", destination);
            var queueResult = this.TryQueueRouteNavigation(destination, "Mounted up, and I'm waiting to re-queue the flight path.");
            if (queueResult == RouteQueueAttemptResult.Failed)
            {
                // Try a graceful recovery before nuking the active route.
                // Prefer a SimpleMove fallback; if that fails, defer retry with backoff.
                if (this.TryStartSimpleMoveFallback(destination, true, "I mounted up but couldn't re-queue the flying route; switching to SimpleMove."))
                {
                    this.pluginLog?.Information("Mounted up but re-queue failed; switched to SimpleMove fallback for {Destination}", destination);
                    return;
                }

                if (this.TryDeferActiveRouteRetry(destination, "I mounted up but couldn't re-queue the flying route; deferring retry."))
                {
                    this.pluginLog?.Warning("Mounted up but re-queue failed; deferred retry for {Destination}", destination);
                    return;
                }

                this.StopMovementInternal(clearRoute: true);
                this.SetRouteActionStatus("I mounted up, but couldn't queue the flying route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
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
            using (this.ProfileRuntimeScope("ProcessNavigationState.ResolvePathTask", 6d, reportWarning: false))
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
            this.SetRouteActionStatus($"Path generation failed: {ex.Message}", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        cancellation?.Dispose();

        if (path.Count == 0)
        {
            if (!this.routeNavigation.Direct && this.routeNavigation.Stage == RouteNavigationStage.Combined)
            {
                var localPlayer = this.objectTable.LocalPlayer;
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
                    this.SetRouteActionStatus("I couldn't build the staged route, and there isn't a direct fallback available.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                    return;
                }

                this.routeNavigation.Direct = true;
                this.routeNavigation.Stage = RouteNavigationStage.FallbackDirect;
                this.routeNavigation.Task = retryTask;
                this.routeNavigation.Cancellation = retryCancellation;
                return;
            }

            var groundedPlayer = this.objectTable.LocalPlayer;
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
            this.SetRouteActionStatus("I couldn't find a route to that FATE.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (!this.routeNavigation.Direct && this.routeNavigation.Stage == RouteNavigationStage.Combined)
        {
            var landingMarker = path[^1];
            path.RemoveAt(path.Count - 1);
            if (path.Count == 0)
            {
                this.StopMovementInternal(clearRoute: true);
                this.SetRouteActionStatus("The staged route came back with a bad landing path.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                return;
            }

            var markerIndex = path.FindLastIndex(point => point == landingMarker);
            if (this.configuration.MovementRouting == MovementRoutingKind.StagedObjectiveHandoff)
            {
                var landingCutIndex = markerIndex < 0 ? path.Count - 1 : markerIndex;
                path = path.GetRange(0, landingCutIndex + 1);
                this.routeNavigation.LandSwitchWaypointCount = 0;
                this.pluginLog?.Information(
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
            this.pluginLog?.Information(
                "Short route bypassed mount-up; routeDistance={RouteDistance:0.0}, threshold={Threshold:0.0}, destination={Destination}",
                routeDistance,
                bypassThreshold,
                this.routeNavigation.Destination);
            this.SetRouteActionStatus("This route is short enough to just stay on foot.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }

        if (this.movementIpc.IsPathRunning())
        {
            RemoveWaypointsBehindPlayer(path, this.objectTable.LocalPlayer?.Position ?? Vector3.Zero);
        }

        this.EnsureStopMovement("MainWindow.Movement (StartWaypointPlayback)");
        if (!this.TryStartWaypointPlayback(path, this.routeNavigation.Flying && !this.routeNavigation.MountingUp, "initial route"))
        {
            if (!this.TryStartSimpleMoveFallback(this.routeNavigation.Destination, this.routeNavigation.Flying, "The generated waypoint list didn't stick, so I switched to SimpleMove."))
            {
                this.StopMovementInternal(clearRoute: true);
                this.SetRouteActionStatus("The generated waypoint list didn't stick.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            }

            return;
        }
    }

    private bool TryCompleteActiveRoute()
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        if (this.activeRoute is null)
        {
            return false;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return false;
        }

        var liveFate = this.GetLiveFateByKey(this.activeRoute.FateKey);
        var horizontalDistance = Vector2.Distance(localPlayer.Position.ToVector2(), this.activeRoute.Destination.ToVector2());
        var verticalDistance = Math.Abs(localPlayer.Position.Y - this.activeRoute.Destination.Y);
        var arrivalThreshold = this.ResolveFateArrivalThreshold(liveFate);
        if (horizontalDistance > arrivalThreshold || verticalDistance > 30f)
        {
            return false;
        }

        if (liveFate is null)
        {
            if ((DateTime.UtcNow - this.activeRoute.LastLiveFateUtc).TotalSeconds >= RouteMissingLiveFateGraceSeconds)
            {
                this.EnterAutomationSafetyLockout(
                    $"Stopped arrival for {this.activeRoute.FateName}; that FATE is no longer active.",
                    this.activeRoute.FateName);
                return true;
            }

            return false;
        }

        this.pluginLog?.Information(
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

    private void ProcessArrivalFinalization()
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        if (this.activeArrival is null)
        {
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return;
        }

        var liveFate = this.GetLiveFateByKey(this.activeArrival.FateKey);
        if (liveFate is null)
        {
            if ((DateTime.UtcNow - this.activeArrival.LastLiveFateUtc).TotalSeconds >= RouteMissingLiveFateGraceSeconds)
            {
                this.EnterAutomationSafetyLockout(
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
            var armedInteraction = liveFate is not null && this.BeginFateInteractionAutomation(arrival);
            this.SetRouteActionStatus(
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
            this.SetRouteActionStatus($"Near {this.activeArrival.FateName}; coming in to land.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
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
                this.pluginLog?.Information("Finalizing arrival for {FateName}; forcing immediate landing/dismount.", this.activeArrival.FateName);
            }

            this.SetRouteActionStatus($"Near {this.activeArrival.FateName}; forcing the landing now.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        this.SetRouteActionStatus($"Near {this.activeArrival.FateName}; waiting to finish the dismount.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    private void ApplyNavigationWatchdog()
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        if (this.activeRoute is null)
        {
            this.ClearRouteStallHistory();
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            this.lastNavigationProgressPosition = this.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
            return;
        }

        if (this.routeNavigation.Task is not null || this.movementIpc.IsSimpleMovePathfindInProgress())
        {
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            this.lastNavigationProgressPosition = this.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
            return;
        }

        if (!this.movementIpc.IsPathRunning())
        {
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            this.lastNavigationProgressPosition = this.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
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

        if (Vector3.Distance(localPlayer.Position, this.lastNavigationProgressPosition) >= this.configuration.NavResetThreshold)
        {
            this.ClearRouteStallHistory();
            this.lastNavigationProgressPosition = localPlayer.Position;
            this.lastNavigationProgressUtc = DateTime.UtcNow;
            return;
        }

        if ((DateTime.UtcNow - this.lastNavigationProgressUtc).TotalSeconds < this.configuration.NavResetCooldownSeconds)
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
            this.pluginLog?.Information("Route watchdog re-queued route to {Destination}; continuing navigation.", destination);
            this.SetRouteActionStatus("The route felt stuck; recalculating and continuing.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        if (requeueResult == RouteQueueAttemptResult.Deferred)
        {
            this.pluginLog?.Information("Route watchdog deferred requeue for {Destination}; will retry later.", destination);
            this.SetRouteActionStatus("The route felt stuck; requeue deferred while waiting for vnavmesh.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        this.ResetNavigationWork();
        this.lastNavigationProgressPosition = localPlayer.Position;
        this.lastNavigationProgressUtc = DateTime.UtcNow;
        if (!usesSimpleMove
            && stallCount >= RouteRepeatedStallSimpleMoveThreshold
            && this.TryStartSimpleMoveFallback(destination, flying, "The route kept snagging, so I switched to SimpleMove."))
        {
            this.pluginLog?.Warning(
                "Route watchdog escalated to SimpleMove fallback; destination={Destination}, flying={Flying}, stallCount={StallCount}",
                destination,
                flying,
                stallCount);
            return;
        }

        this.pluginLog?.Warning(
            "Route watchdog reset; destination={Destination}, flying={Flying}, usesSimpleMove={UsesSimpleMove}, mountingUp={MountingUp}, stallCount={StallCount}",
            destination,
            flying,
            usesSimpleMove,
            mountingUp,
            stallCount);
        this.SetRouteActionStatus("The route feels stuck, so I'm resetting the path.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    private bool TryHandleWaypointStagnation(Vector3 playerPosition)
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
        this.pluginLog?.Warning(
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
            this.pluginLog?.Warning(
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
                this.SetRouteActionStatus("The route stalled, and I couldn't recover it.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            }
        }
        else
        {
            this.SetRouteActionStatus("The route stalled, so I'm recalculating from here.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }

        return true;
    }

    private void StopMovementInternal(bool clearRoute)
    {
        this.ResetNavigationWork(forceStopPlayback: true);
        this.ResetRouteRetryBackoff();
        this.ClearRouteStallHistory();
        this.DisableAutoMove();
        this.lastArrivalLandingRequestUtc = DateTime.MinValue;
        this.lastArrivalLandingPoint = Vector3.Zero;
        if (clearRoute)
        {
            if (this.activeFateInteraction is { } interaction && (interaction.BossModCombatActive || interaction.WrathComboCombatActive || interaction.RotationSolverCombatActive || interaction.NativeCombatActive))
            {
                this.StopAnyCombatSession(interaction, null, clearInteraction: false);
            }

            if (this.activeFateInteraction is { } clearedInteraction)
            {
                this.FinalizeCombatLearningAttempt(clearedInteraction, completed: false, DateTime.UtcNow);
            }

            // Forcefully clear all combat engine state and pending actions
            this.ForceStopAllCombatEngines();

            this.activeRoute = null;
            this.activeArrival = null;
            this.activeFateInteraction = null;
            this.activeRouteTeleport = null;
        }
    }

    // Ensures all combat engine state and pending actions are forcefully stopped
    private void ForceStopAllCombatEngines()
    {
        if (this.activeFateInteraction is not { } interaction)
        {
            return;
        }

        // Stop any remaining combat sessions or automation in all engines
        // (Extend this as needed for other engines)
        try { this.StopNativeCombatSession(interaction, "Force stop (UI)", true); } catch { }
        try { this.StopWrathComboCombatSession(interaction, "Force stop (UI)", true); } catch { }
        try { this.StopRotationSolverCombatSession(interaction, "Force stop (UI)", true); } catch { }
        try { this.StopBossModCombatSession(interaction, "Force stop (UI)", true); } catch { }
    }

    private void EnsureStopMovement(string caller)
    {
        try
        {
            var __movementStopResult = this.movementIpc.StopPath();
            try { this.pluginLog?.Information("MovementIpc.StopPath called from {0}: result={1}", caller ?? "MainWindow.Movement", __movementStopResult); } catch { }
        }
        catch (Exception ex)
        {
            try { this.pluginLog?.Warning(ex, "MovementIpc.StopPath threw in {0}", caller ?? "MainWindow.Movement"); } catch { }
        }
    }

    private bool DrawStopButton(string label, Vector2 size)
    {
        var danger = new Vector4(0.92f, 0.42f, 0.42f, 1f);
        var dangerHover = new Vector4(1f, 0.5f, 0.5f, 1f);
        var dangerActive = new Vector4(0.8f, 0.28f, 0.28f, 1f);
        ImGui.PushStyleColor(ImGuiCol.Button, danger);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, dangerHover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, dangerActive);
        var pressed = ImGui.Button(label, size);
        ImGui.PopStyleColor(3);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Stops movement, automation, and combat engines.");
        return pressed;
    }

    private bool TryDeferActiveRouteRetry(Vector3 destination, string statusMessage, bool logWarning = true)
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
        this.lastNavigationProgressPosition = this.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
        this.lastNavigationProgressUtc = now;

        if (logWarning && (now - this.lastDeferredRouteRetryWarningUtc).TotalSeconds >= RouteRetryWarningCooldownSeconds)
        {
            this.lastDeferredRouteRetryWarningUtc = now;
            this.pluginLog?.Warning(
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
            this.SetRouteActionStatus(statusMessage, new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }

        return true;
    }

    private void ResetRouteRetryBackoff()
    {
        this.deferredRouteRetryUtc = DateTime.MinValue;
        this.lastDeferredRouteRetryWarningUtc = DateTime.MinValue;
        this.lastDeferredRouteRetryStatusUtc = DateTime.MinValue;
        this.deferredRouteRetryCount = 0;
    }

    private void ClearRouteStallHistory()
    {
        this.lastRouteStallUtc = DateTime.MinValue;
        this.recentRouteStallCount = 0;
    }

    private int RegisterRouteStall()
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

    private void DisableAutoMove()
    {
        try
        {
            if (!this.TryExecuteGameCommand("/automove off"))
            {
                this.pluginLog?.Warning("Failed to dispatch /automove off while stopping movement.");
            }
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "Failed to disable auto-move while stopping movement.");
        }
    }

    private bool TryExecuteGameCommand(string command)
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
            this.pluginLog?.Warning(ex, "Failed to dispatch game command {Command}.", command);
            return false;
        }
    }

    private bool TryJumpForUnstuck(string statusMessage)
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
        this.lastNavigationProgressPosition = this.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
        this.lastNavigationProgressUtc = now;
        this.pluginLog?.Warning(
            "Route unstuck jump triggered; destination={Destination}, flying={Flying}, usesSimpleMove={UsesSimpleMove}, stallCount={StallCount}",
            this.routeNavigation.Destination,
            this.routeNavigation.Flying,
            this.routeNavigation.UsesSimpleMove,
            this.recentRouteStallCount);
        this.SetRouteActionStatus(statusMessage, new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true;
    }

    private void ResetNavigationWork(bool forceStopPlayback = false)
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

    private bool TryStartWaypointPlayback(IReadOnlyList<Vector3> waypoints, bool flying, string context)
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

            this.pluginLog?.Warning(
                "vnavmesh accepted {Context} playback after a false-negative start result; flying={Flying}, activeWaypoints={WaypointCount}",
                context,
                flying,
                activeWaypoints.Count);
        }

        this.lastNavigationProgressPosition = this.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
        this.lastNavigationProgressUtc = DateTime.UtcNow;
        this.routeNavigation.PlaybackStartedUtc = DateTime.UtcNow;
        this.routeNavigation.LastObservedWaypoint = null;
        this.routeNavigation.LastObservedWaypointDistance2D = 0f;
        this.routeNavigation.LastObservedWaypointUtc = DateTime.MinValue;
        this.pluginLog?.Information(
            "Started route playback; context={Context}, flying={Flying}, mountingUp={MountingUp}, waypointCount={WaypointCount}",
            context,
            flying,
            this.routeNavigation.MountingUp,
            waypoints.Count);
        this.TryTriggerSprintIfNeeded(waypoints, flying);
        return true;
    }

    private bool TryStartSimpleMoveFallback(Vector3 destination, bool flying, string statusMessage)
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
        this.lastNavigationProgressPosition = this.objectTable.LocalPlayer?.Position ?? Vector3.Zero;
        this.lastNavigationProgressUtc = DateTime.UtcNow;
        this.routeNavigation.PlaybackStartedUtc = DateTime.UtcNow;
        this.routeNavigation.LastObservedWaypoint = null;
        this.routeNavigation.LastObservedWaypointDistance2D = 0f;
        this.routeNavigation.LastObservedWaypointUtc = DateTime.MinValue;
        this.pluginLog?.Warning(
            "Using SimpleMove fallback; destination={Destination}, flying={Flying}, mountingUp={MountingUp}",
            destination,
            flying,
            mountingUp);
        this.SetRouteActionStatus(statusMessage, new Vector4(0.95f, 0.78f, 0.34f, 1f));
        if (!simpleMoveFlying)
        {
            this.TryTriggerSprintIfNeeded([destination], flying: false);
        }

        return true;
    }

    private bool TryQueueGroundRouteFallback(Vector3 playerPosition, Vector3 destination)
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
        this.pluginLog?.Warning(
            "Flying route request produced no path while grounded; retrying a ground route from {Start} to {Destination}.",
            groundStart,
            destination);
        this.SetRouteActionStatus("I couldn't get a flight route from the teleport point, so I'm retrying on foot.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true;
    }

    private float ResolveFateArrivalThreshold(IFate? liveFate)
        => liveFate is null
            ? MathF.Max(FateInteriorArrivalRadiusMin, MathF.Min(FateInteriorArrivalRadiusMax, this.configuration.LandingDistance + 2f))
            : this.ResolveLiveFateInteriorRadius(liveFate);

    private float ResolveLiveFateInteriorRadius(IFate liveFate)
        => Math.Clamp(liveFate.Radius * FateInteriorArrivalRadiusFactor, FateInteriorArrivalRadiusMin, FateInteriorArrivalRadiusMax);

    private float ResolveLiveFateLandingRadius(IFate liveFate)
    {
        var configuredLandingDistance = Math.Max(0f, this.configuration.LandingDistance);
        return configuredLandingDistance <= 0f
            ? 0f
            : MathF.Min(configuredLandingDistance, this.ResolveLiveFateInteriorRadius(liveFate));
    }

    private Vector3 ResolveLiveFateRouteDestination(IFate liveFate)
        => this.movementIpc.NearestPoint(liveFate.Position, this.ResolveLiveFateInteriorRadius(liveFate), RoutePathStartSnapVerticalRadius)
            ?? this.movementIpc.PointOnFloor(liveFate.Position, allowUnlandable: false, verticalSearch: RoutePathStartSnapVerticalRadius)
            ?? liveFate.Position;

    private async Task<List<Vector3>> BuildCombinedPathAsync(Vector3 playerPosition, Vector3 destination, float landingDistance, bool currentlyFlying, CancellationToken cancellationToken)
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

    private Vector3 ResolveGroundedRouteStartPosition(Vector3 playerPosition, bool currentlyAirborne)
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

    private bool ShouldFly(Vector3 destination, float horizontalDistance, out string reason)
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        if (this.IsInFlight() || this.IsDiving())
        {
            reason = "flight queued: already airborne";
            return true;
        }

        if (this.configuration.ForceWalking)
        {
            reason = "ground-only: force walking enabled";
            return false;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            reason = "ground-only: local player unavailable";
            return false;
        }

        var flightDistanceThreshold = this.GetFlightDistanceThreshold();
        var effectiveFlightDistanceThreshold = this.IsMountedOrMounting()
            ? flightDistanceThreshold
            : this.GetOnFootFlightDistanceThreshold();
        var territorySheet = this.dataManager.GetExcelSheet<TerritoryType>();
        if (territorySheet is null)
        {
            reason = "ground-only: territory data unavailable";
            return false;
        }

        var territory = territorySheet.GetRow(this.clientState.TerritoryType);
        if (territory.RowId != this.clientState.TerritoryType || territory.AetherCurrentCompFlgSet.RowId == 0)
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

    private void TryTriggerSprintIfNeeded(IReadOnlyList<Vector3> waypoints, bool flying)
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        if (flying || waypoints.Count == 0 || this.routeNavigation.MountingUp || this.IsMountedOrMounting() || this.IsInFlight() || this.IsDiving())
        {
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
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
            this.pluginLog?.Information("Triggered Sprint for route playback; remainingDistance={Distance}", remainingDistance);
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

    private bool TryUseSprint()
    {
        return ClientInterop.IsActionReady(ActionType.GeneralAction, 4)
            && ClientInterop.UseAction(ActionType.GeneralAction, 4);
    }

    private bool CanMount()
    {
        return ClientInterop.IsActionReady(ActionType.Mount, 0);
    }

    private bool TryMountUp()
    {
        if (this.IsMountedOrMounting())
        {
            return true;
        }

        var preferredMount = this.configuration.RouteMountRowId;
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

    private bool TryDismount()
    {
        if (!this.IsMounted())
        {
            return true;
        }

        return ClientInterop.IsActionReady(ActionType.GeneralAction, 23)
            && ClientInterop.UseAction(ActionType.GeneralAction, 23);
    }

    private bool IsMountUnlocked(uint mountId)
    {
        return ClientInterop.IsMountUnlocked(mountId);
    }

    private bool IsMounted()
        => this.condition[ConditionFlag.Mounted] || this.condition[ConditionFlag.RidingPillion];

    private bool IsMountedOrMounting()
        => this.IsMounted()
           || this.condition[ConditionFlag.Mounting]
           || this.condition[ConditionFlag.Mounting71]
           || this.condition[ConditionFlag.MountOrOrnamentTransition];

    private bool IsMountingTransitionActive()
        => this.condition[ConditionFlag.Mounting]
           || this.condition[ConditionFlag.Mounting71]
           || this.condition[ConditionFlag.MountOrOrnamentTransition];

    private bool IsInFlight()
        => this.condition[InFlightCondition];

    private bool IsDiving()
        => this.condition[DivingCondition];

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

    private sealed record ActiveRouteState(string FateKey, string FateName, uint TerritoryTypeRowId, Vector3 Destination, DateTime LastLiveFateUtc, RouteAutomationKind Kind, DateTime MountUnavailableSinceUtc);

    private sealed record ActiveArrivalState(string FateKey, string FateName, uint TerritoryTypeRowId, Vector3 Destination, DateTime LastLiveFateUtc);

    private sealed record RouteStartPlan(RouteStartMode Mode, AetheryteRouteHint? TeleportHint, float DirectDistance, float TeleportDistance)
    {
        public bool UseTeleport => Mode is RouteStartMode.TeleportRequired or RouteStartMode.TeleportPreferred;
    }

    private sealed record RouteTeleportState(AetheryteRouteHint TeleportHint, DateTime StartedUtc, Vector3 StartPosition, bool RequiredForRoute, DateTime? CompletedUtc);

    private sealed record RouteMountChoice(uint RowId, string Name);

    private enum RouteStartMode
    {
        Direct,
        TeleportPreferred,
        TeleportRequired,
        Unreachable,
    }

    private enum RouteAutomationKind
    {
        Fate,
    }

    private enum RouteNavigationStage
    {
        Combined,
        FallbackDirect,
        FallbackGround,
        Done,
    }

    private enum RouteQueueAttemptResult
    {
        Queued,
        Deferred,
        Failed,
    }

    private sealed class RouteNavigationState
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
