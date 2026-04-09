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
        this.SyncInventoryProgress();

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
            this.DrawBooksControlPanelToggleButton(fullWidth: true);
            ImGui.Spacing();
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
        if (ImGui.Button(hasContinuousFateAutomation ? "Turn off continuous farming" : "Stop automation", new Vector2(-1f, 0f)))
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
        if (ImGui.Button("Stop", new Vector2(-1f, 0f)))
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

        var atmaCampaign = FateContentCatalog.CampaignSummaries().FirstOrDefault(campaign => campaign.CampaignKey == "arr_atma");
        if (atmaCampaign is not null)
        {
            var atmaProgress = this.GetCampaignProgress(atmaCampaign);
            var atmaEntries = FateContentCatalog.ForCampaign("arr_atma");
            var nextMissingAtma = this.GetNextMissingAtmaEntry(atmaEntries);
            var nextMissingAtmaTeleport = nextMissingAtma is null ? null : this.GetPreferredAetheryteHint(nextMissingAtma.ZoneName);
            ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), "ARR Zodiac Atma");
            ImGui.ProgressBar(atmaProgress.Ratio, new Vector2(-1f, 0f), $"{atmaProgress.Current}/{atmaProgress.Target} collected");
            this.DrawControlPanelAtmaRow(atmaEntries, nextMissingAtma, nextMissingAtmaTeleport);
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), this.BuildControlPanelAtmaDetail(nextMissingAtma, nextMissingAtmaTeleport));
        }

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

    private FateZoneContentEntry? GetNextMissingAtmaEntry(IReadOnlyList<FateZoneContentEntry> atmaEntries)
    {
        foreach (var atmaEntry in atmaEntries)
        {
            var atmaState = this.EnsureProgressState(atmaEntry);
            if (atmaState.Current < atmaState.Target)
            {
                return atmaEntry;
            }
        }

        return null;
    }

    private void DrawControlPanelAtmaRow(IReadOnlyList<FateZoneContentEntry> atmaEntries, FateZoneContentEntry? nextMissingAtma, AetheryteRouteHint? nextMissingAtmaTeleport)
    {
        if (atmaEntries.Count == 0)
        {
            return;
        }

        var style = ImGui.GetStyle();
        var contentMaxX = ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X;

        for (var i = 0; i < atmaEntries.Count; i++)
        {
            var atmaEntry = atmaEntries[i];
            var atmaState = this.EnsureProgressState(atmaEntry);
            var atmaLabel = BuildControlPanelAtmaShortLabel(atmaEntry);
            var isCollected = atmaState.Current >= atmaState.Target;
            var isNextMissing = nextMissingAtma is not null
                && string.Equals(nextMissingAtma.ProgressKey, atmaEntry.ProgressKey, StringComparison.Ordinal);

            this.DrawControlPanelAtmaToken(
                atmaEntry,
                atmaLabel,
                isCollected,
                isNextMissing,
                isNextMissing ? nextMissingAtmaTeleport : null);

            if (i >= atmaEntries.Count - 1)
            {
                continue;
            }

            var nextEntry = atmaEntries[i + 1];
            var nextIsNextMissing = nextMissingAtma is not null
                && string.Equals(nextMissingAtma.ProgressKey, nextEntry.ProgressKey, StringComparison.Ordinal);
            var nextWidth = MeasureControlPanelAtmaTokenWidth(
                BuildControlPanelAtmaShortLabel(nextEntry),
                nextIsNextMissing && nextMissingAtmaTeleport is not null);

            if (ImGui.GetItemRectMax().X + style.ItemSpacing.X + nextWidth < contentMaxX)
            {
                ImGui.SameLine(0f, 8f);
            }
        }
    }

    private void DrawControlPanelAtmaToken(FateZoneContentEntry atmaEntry, string atmaLabel, bool isCollected, bool isNextMissing, AetheryteRouteHint? teleportHint)
    {
        if (isNextMissing && teleportHint is not null)
        {
            ImGui.PushID($"iFateControlPanelAtma::{atmaEntry.ProgressKey}");
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.84f, 0.62f, 0.20f, 1f));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.92f, 0.72f, 0.26f, 1f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.74f, 0.52f, 0.18f, 1f));
            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.12f, 0.10f, 0.05f, 1f));

            if (ImGui.SmallButton(atmaLabel))
            {
                this.TeleportToNearestAetheryte(teleportHint);
            }

            ImGui.PopStyleColor(4);
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip($"Next missing Atma: {atmaLabel} in {atmaEntry.ZoneName}. Click to teleport to {teleportHint.Name}.");
            }

            ImGui.PopID();
            return;
        }

        var textColor = isCollected
            ? new Vector4(0.44f, 0.86f, 0.58f, 1f)
            : isNextMissing
                ? new Vector4(0.92f, 0.76f, 0.40f, 1f)
                : new Vector4(0.50f, 0.50f, 0.56f, 1f);
        ImGui.TextColored(textColor, atmaLabel);

        if (ImGui.IsItemHovered())
        {
            var tooltip = isCollected
                ? $"{atmaEntry.ZoneName}: {atmaLabel} collected."
                : isNextMissing
                    ? $"Next missing Atma: {atmaLabel} in {atmaEntry.ZoneName}. No unlocked aetheryte was found for that zone."
                    : $"{atmaEntry.ZoneName}: {atmaLabel} still missing.";
            ImGui.SetTooltip(tooltip);
        }
    }

    private string BuildControlPanelAtmaDetail(FateZoneContentEntry? nextMissingAtma, AetheryteRouteHint? nextMissingAtmaTeleport)
    {
        if (nextMissingAtma is null)
        {
            return "ARR Atma finished.";
        }

        var atmaLabel = BuildControlPanelAtmaShortLabel(nextMissingAtma);
        return nextMissingAtmaTeleport is null
            ? $"Next: {atmaLabel} in {nextMissingAtma.ZoneName}."
            : $"Next: {atmaLabel} in {nextMissingAtma.ZoneName}. Click {atmaLabel} to teleport to {nextMissingAtmaTeleport.Name}.";
    }

    private static string BuildControlPanelAtmaShortLabel(FateZoneContentEntry atmaEntry)
    {
        const string prefix = "Atma of the ";
        var title = BuildCompactControlPanelProgressTitle(atmaEntry.Title);
        return title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? title[prefix.Length..].Trim()
            : title;
    }

    private static float MeasureControlPanelAtmaTokenWidth(string atmaLabel, bool isButton)
    {
        var width = ImGui.CalcTextSize(atmaLabel).X;
        if (!isButton)
        {
            return width;
        }

        var style = ImGui.GetStyle();
        return width + (style.FramePadding.X * 2f);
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
        => this.configuration.FateCompletions.Count(completion => !completion.Applied && this.IsReadyDetectedCompletion(completion));
}