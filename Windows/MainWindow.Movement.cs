using System.Numerics;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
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

        ImGui.TextUnformatted("Automatic FATE level sync: always enabled (combat waits for confirmation).");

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

        var humanizedDodge = this.configuration.EnableHumanizedCombatAvoidance;
        if (ImGui.Checkbox("Humanized dodge decisions", ref humanizedDodge))
        {
            var previousValue = this.configuration.EnableHumanizedCombatAvoidance;
            this.configuration.EnableHumanizedCombatAvoidance = humanizedDodge;
            if (humanizedDodge)
            {
                this.configuration.EnableCombatAvoidance = true;
                this.configuration.UseNewAvoidanceSystem = true;
            }

            this.configuration.Save();
            this.RecordSettingChange("Humanized dodge decisions", previousValue, humanizedDodge, "Combat settings");
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Reason: adds reaction delay, committed side-steps, small route variation, and less perfect re-pathing.");
    }
    private void DrawRouteMountSelector()
    {
        // Disabled: route mount selector removed from iFate UI to avoid duplicate dropdowns.
        return;
    }
    internal static string GetMovementRoutingDisplayName(MovementRoutingKind routing)
        => routing switch
        {
            MovementRoutingKind.StagedObjectiveHandoff => "Staged objective handoff",
            _ => "Full route playback",
        };
    internal bool DrawStopButton(string label, Vector2 size)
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
}
