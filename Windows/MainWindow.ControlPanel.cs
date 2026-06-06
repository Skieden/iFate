using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using iFate.Content;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly WindowSizeConstraints FullWorkspaceWindowSizeConstraints = new()
    {
        MinimumSize = new Vector2(640f, 460f),
        MaximumSize = new Vector2(1700f, 1300f),
    };

    private static readonly WindowSizeConstraints ControlPanelWindowSizeConstraints = new()
    {
        MinimumSize = new Vector2(380f, 320f),
        MaximumSize = new Vector2(640f, 760f),
    };

    private bool? lastAppliedControlPanelMode;

    private void ApplyWindowModeLayout()
    {
        var useControlPanelMode = this.configuration.UseControlPanelMode;
        this.SizeConstraints = useControlPanelMode
            ? ControlPanelWindowSizeConstraints
            : FullWorkspaceWindowSizeConstraints;

        if (this.lastAppliedControlPanelMode == useControlPanelMode)
        {
            return;
        }

        this.lastAppliedControlPanelMode = useControlPanelMode;
        ImGui.SetWindowSize(
                useControlPanelMode ? new Vector2(492f, 568f) : new Vector2(1040f, 760f),
            ImGuiCond.Always);
    }

    private void SetControlPanelMode(bool enabled)
    {
        if (this.configuration.UseControlPanelMode == enabled)
        {
            return;
        }

        var previousValue = this.configuration.UseControlPanelMode;
        this.configuration.UseControlPanelMode = enabled;
        this.configuration.Save();
        this.RecordSettingChange("Control panel mode", previousValue, enabled, "Display settings");
        this.ShowToast(
            enabled ? "Switched to control panel mode." : "Returned to the full workspace.",
            2200,
            enabled ? new Vector4(0.84f, 0.76f, 0.50f, 1f) : new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

    private void DrawWindowModeToggleButton(bool fullWidth)
    {
        var label = this.configuration.UseControlPanelMode
            ? "Open full workspace"
            : "Minimize to control panel";
        var size = fullWidth ? new Vector2(-1f, 0f) : new Vector2(188f, 0f);
        if (ImGui.Button(label, size))
        {
            this.SetControlPanelMode(!this.configuration.UseControlPanelMode);
        }
    }

    private void DrawControlPanel(FateViewModel? selectedFate)
    {
        this.UpdateAutomationStageSnapshot();

        var playerName = this.playerState.CharacterName.Length > 0 ? this.playerState.CharacterName : "Adventurer";
        var territoryTypeRowId = this.clientState.TerritoryType;
        var zoneName = this.GetZoneName(territoryTypeRowId) ?? $"Territory {territoryTypeRowId}";
        var pendingReadyCount = this.GetPendingReadyCompletionCount();
        var resources = this.GetPlayerResourceSnapshot();

        if (ImGui.BeginTable("iFateControlPanelHeader", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Summary", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Mode", ImGuiTableColumnFlags.WidthFixed, 188f);
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), this.configuration.PreferredGreeting);
            ImGui.SameLine(0f, 8f);
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Build {this.buildVersion}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{playerName}  |  {zoneName}  |  I{this.clientState.Instance}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Live FATEs {this.visibleFates.Count}  |  Pending applies {pendingReadyCount}");
            this.DrawControlPanelResourceSummary(resources);

            ImGui.TableSetColumnIndex(1);
            // Books panel removed; show window-mode toggle only
            this.DrawWindowModeToggleButton(fullWidth: true);

            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Focused objective");
        if (selectedFate is null)
        {
            ImGui.TextWrapped("No live FATE currently matches the active filters in this territory.");
        }
        else
        {
            ImGui.TextColored(selectedFate.UrgencyColor, selectedFate.UrgencyLabel);
            ImGui.SameLine(0f, 8f);
            ImGui.TextUnformatted(selectedFate.Name);
            ImGui.TextColored(
                new Vector4(0.68f, 0.68f, 0.74f, 1f),
                $"{selectedFate.ZoneName}  |  {selectedFate.DistanceLabel}  |  {selectedFate.TimeRemainingLabel}  |  {BuildShortReason(selectedFate)}");

            if (!string.IsNullOrWhiteSpace(this.routeActionStatus))
            {
                ImGui.TextColored(this.routeActionStatusColor, this.routeActionStatus);
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        this.DrawControlPanelProgressSummary(selectedFate, territoryTypeRowId);

        ImGui.Spacing();
        this.DrawControlPanelPrimaryActions(selectedFate, pendingReadyCount);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Automation");
        ImGui.TextColored(this.automationStage.Color, this.automationStage.Label);
        if (!string.IsNullOrWhiteSpace(this.automationStage.FateName))
        {
            ImGui.SameLine(0f, 8f);
            ImGui.TextUnformatted(this.automationStage.FateName);
        }

        ImGui.TextWrapped(this.automationStage.Detail);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Updated {FormatSeenAgo(this.automationStage.UpdatedUtc)}");

        var continuousFateAutomation = this.configuration.EnableContinuousFateAutomation;
        if (ImGui.Checkbox("Continuous farming", ref continuousFateAutomation))
        {
            this.SetContinuousFateAutomationEnabled(continuousFateAutomation, "Control panel");
        }

        var trackOnApply = this.configuration.AutoTrackOnApply;
        if (ImGui.Checkbox("Track completions on apply", ref trackOnApply))
        {
            var previousValue = this.configuration.AutoTrackOnApply;
            this.configuration.AutoTrackOnApply = trackOnApply;
            this.configuration.Save();
            this.RecordSettingChange("Track campaign when applying completions", previousValue, trackOnApply, "Automation settings");
        }

        var hasActiveAutomation = this.HasAnyAutomationSessionArmed();
        var hasContinuousFateAutomation = this.HasContinuousFateAutomationArmed();
        ImGui.BeginDisabled(!hasActiveAutomation);
        var stopLabel = hasContinuousFateAutomation ? "Turn off continuous farming" : "Stop automation";
        if (this.DrawStopButton(stopLabel, new Vector2(-1f, 0f)))
        {
            if (hasContinuousFateAutomation)
            {
                this.StopContinuousFateAutomationFromUi();
            }
            else
            {
                this.StopRouteFromUi();
            }
        }
        ImGui.EndDisabled();

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Best next 3");
        this.DrawControlPanelRecommendations(selectedFate);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        this.DrawLiveLogsTab(compact: true);

        // Compact route planner widget
        this.DrawControlPanelRoutePlannerMini();

        // If the user opened the planner from the control panel, show it as a popup window here
        if (this.RoutePlanner.showRoutePlannerPopup)
        {
            ImGui.SetNextWindowSize(new Vector2(900f, 680f), ImGuiCond.Appearing);
            var keepOpen = this.RoutePlanner.showRoutePlannerPopup;
            if (ImGui.Begin("Route Planner###iFateRoutePlannerPopup", ref keepOpen))
            {
                try { this.DrawRoutePlannerTab(); } catch { }
            }
            ImGui.End();
            this.RoutePlanner.showRoutePlannerPopup = keepOpen;
        }
    }

    private void DrawControlPanelPrimaryActions(FateViewModel? selectedFate, int pendingReadyCount)
    {
        var nearestAetheryte = selectedFate is null ? null : this.GetNearestAetheryteHint(selectedFate);
        var applyLabel = pendingReadyCount > 0 ? $"Apply ({pendingReadyCount})" : "Apply";

        if (!ImGui.BeginTable("iFateControlPanelActions", 5, ImGuiTableFlags.SizingStretchSame))
        {
            return;
        }

        ImGui.TableNextRow();

        ImGui.TableNextColumn();
        ImGui.BeginDisabled(selectedFate is null);
        if (ImGui.Button("Map", new Vector2(-1f, 0f)) && selectedFate is not null)
        {
            this.OpenFateOnMap(selectedFate);
        }
        ImGui.EndDisabled();

        ImGui.TableNextColumn();
        ImGui.BeginDisabled(selectedFate is null || nearestAetheryte is null);
        if (ImGui.Button("TP", new Vector2(-1f, 0f)) && nearestAetheryte is not null)
        {
            this.TeleportToNearestAetheryte(nearestAetheryte);
        }
        ImGui.EndDisabled();

        ImGui.TableNextColumn();
        ImGui.BeginDisabled(selectedFate is null);
        if (ImGui.Button("Route", new Vector2(-1f, 0f)) && selectedFate is not null)
        {
            this.StartRouteToFate(selectedFate);
        }
        ImGui.EndDisabled();

        ImGui.TableNextColumn();
        if (this.DrawStopButton("Stop", new Vector2(-1f, 0f)))
        {
            this.StopRouteFromUi();
        }

        ImGui.TableNextColumn();
        if (ImGui.Button(applyLabel, new Vector2(-1f, 0f)))
        {
            this.TriggerBulkApplyFromToolbar();
        }

        ImGui.EndTable();
    }

    private void DrawControlPanelRecommendations(FateViewModel? selectedFate)
    {
        if (this.routeRecommendations.Count == 0)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No route recommendations available in this territory right now.");
            return;
        }

        for (var i = 0; i < this.routeRecommendations.Count; i++)
        {
            var fate = this.routeRecommendations[i];
            ImGui.PushID($"iFateControlPanelRecommendation::{fate.Key}");
            ImGui.TextColored(fate.UrgencyColor, $"{i + 1}. {fate.Name}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{fate.DistanceLabel}  |  {fate.TimeRemainingLabel}  |  {BuildShortReason(fate)}");

            var focusLabel = selectedFate is not null && string.Equals(selectedFate.Key, fate.Key, StringComparison.Ordinal)
                ? "Focused"
                : "Focus";
            if (ImGui.SmallButton(focusLabel))
            {
                this.SelectTrackedFate(fate, ActivityJournalOrigin.Manual, "Control panel", "Focused recommended FATE from control panel");
            }

            ImGui.SameLine();
            if (ImGui.SmallButton("Route"))
            {
                this.SelectTrackedFate(fate, ActivityJournalOrigin.Manual, "Control panel", "Focused recommended FATE from control panel");
                this.StartRouteToFate(fate);
            }

            if (i < this.routeRecommendations.Count - 1)
            {
                ImGui.Separator();
            }

            ImGui.PopID();
        }
    }

    private void DrawControlPanelResourceSummary(PlayerResourceSnapshot resources)
    {
        if (!ImGui.BeginTable("iFateControlPanelResources", 3, ImGuiTableFlags.SizingStretchSame))
        {
            return;
        }

        ImGui.TableNextRow();
        this.DrawControlPanelResourceMetric("Gemstones", resources.BicolorGemstones.ToString("N0"), new Vector4(0.95f, 0.82f, 0.42f, 1f));
        this.DrawControlPanelResourceMetric("Gil", resources.Gil.ToString("N0"), new Vector4(0.44f, 0.86f, 0.58f, 1f));
        this.DrawControlPanelResourceMetric("EXP", BuildControlPanelExpSummary(resources), new Vector4(0.68f, 0.80f, 0.95f, 1f));
        ImGui.EndTable();
    }

    private void DrawControlPanelProgressSummary(FateViewModel? selectedFate, uint territoryTypeRowId)
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Progress");

        if (selectedFate is null)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No focused FATE yet, so live encounter progress is waiting on a target.");
        }
        else
        {
            ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), "Focused FATE");
            ImGui.ProgressBar(selectedFate.ProgressRatio, new Vector2(-1f, 0f), selectedFate.ProgressLabel);
            ImGui.TextColored(
                new Vector4(0.68f, 0.68f, 0.74f, 1f),
                $"{selectedFate.TimeRemainingLabel}  |  {selectedFate.StateLabel}  |  {selectedFate.DistanceLabel}");
        }

        ImGui.Spacing();

        var sharedFateEntry = this.TryGetControlPanelSharedFateEntry(selectedFate, territoryTypeRowId);
        if (sharedFateEntry is null)
        {
            return;
        }

        var sharedFateState = this.EnsureProgressState(sharedFateEntry);
        var current = Math.Clamp(sharedFateState.Current, 0, sharedFateState.Target);
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), $"{sharedFateEntry.ZoneName} Shared FATE");
        ImGui.ProgressBar(this.GetProgressRatio(current, sharedFateState.Target), new Vector2(-1f, 0f), $"{current}/{sharedFateState.Target} {sharedFateEntry.UnitLabel}");
        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            $"{BuildControlPanelSharedFateRankLabel(sharedFateEntry.CampaignKey, current, sharedFateState.Target)}  |  {BuildControlPanelSharedFateNextMilestoneLabel(sharedFateEntry.CampaignKey, current, sharedFateState.Target)}");
    }

    private FateZoneContentEntry? TryGetControlPanelSharedFateEntry(FateViewModel? selectedFate, uint territoryTypeRowId)
    {
        var zoneEntries = this.GetZoneContentEntries(selectedFate);
        if (zoneEntries.Count == 0)
        {
            zoneEntries = this.GetZoneContentEntries(territoryTypeRowId);
        }

        return zoneEntries.FirstOrDefault(entry => entry.CampaignKey.StartsWith("shared_fate_", StringComparison.Ordinal));
    }

    private static string BuildCompactControlPanelProgressTitle(string title)
    {
        var separatorIndex = title.IndexOf(':');
        return separatorIndex >= 0 && separatorIndex < title.Length - 1
            ? title[(separatorIndex + 1)..].Trim()
            : title;
    }

    private static string BuildControlPanelSharedFateRankLabel(string campaignKey, int current, int target)
    {
        if (campaignKey == "shared_fate_dt")
        {
            if (current >= target)
            {
                return "Rank 4 complete";
            }

            if (current >= 40)
            {
                return "Rank 4 unlocked";
            }

            if (current >= 20)
            {
                return "Rank 3 unlocked";
            }

            if (current >= 6)
            {
                return "Rank 2 unlocked";
            }

            return "Rank 1";
        }

        if (current >= target)
        {
            return "Rank 3 complete";
        }

        if (current >= 60)
        {
            return "Rank 3 unlocked";
        }

        if (current >= 6)
        {
            return "Rank 2 unlocked";
        }

        return "Rank 1";
    }

    private static string BuildControlPanelSharedFateNextMilestoneLabel(string campaignKey, int current, int target)
    {
        if (current >= target)
        {
            return "Zone rewards maxed.";
        }

        var milestones = campaignKey == "shared_fate_dt"
            ? new (int Requirement, string Label)[]
            {
                (6, "Rank 2"),
                (20, "Rank 3"),
                (40, "Rank 4"),
                (target, "full completion"),
            }
            :
            [
                (6, "Rank 2"),
                (60, "Rank 3"),
                (target, "full completion"),
            ];

        foreach (var milestone in milestones)
        {
            if (current >= milestone.Requirement)
            {
                continue;
            }

            return $"{milestone.Requirement - current} to {milestone.Label}";
        }

        return "Zone rewards maxed.";
    }

    private void DrawControlPanelResourceMetric(string label, string value, Vector4 color)
    {
        ImGui.TableNextColumn();
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), label);
        ImGui.TextColored(color, value);
    }

    private static string BuildControlPanelExpSummary(PlayerResourceSnapshot resources)
    {
        if (resources.NeededExp <= 0)
        {
            return $"Lv {resources.Level} max";
        }

        return $"Lv {resources.Level} {FormatCompactControlPanelValue(resources.CurrentExp)}/{FormatCompactControlPanelValue(resources.NeededExp)}";
    }

    private static string FormatCompactControlPanelValue(uint value)
    {
        if (value >= 1_000_000_000)
        {
            return $"{value / 1_000_000_000d:0.#}b";
        }

        if (value >= 1_000_000)
        {
            return $"{value / 1_000_000d:0.#}m";
        }

        if (value >= 1_000)
        {
            return $"{value / 1_000d:0.#}k";
        }

        return value.ToString("N0");
    }

    private int GetPendingReadyCompletionCount()
        => this.configuration.FateCompletions.Count(completion => !completion.Applied);
}
