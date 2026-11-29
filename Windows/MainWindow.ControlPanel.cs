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
        MinimumSize = new Vector2(640f, 320f),
        MaximumSize = new Vector2(1000f, 1000f),
    };

    private bool? lastAppliedControlPanelMode;
    private bool? lastAppliedFarmingDashboard;

    private static readonly IReadOnlyDictionary<string, string> ControlPanelMemoryFarmHints = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["tortured_memory"] = "Coerthas Western Highlands or Sea of Clouds",
        ["sorrowful_memory"] = "Dravanian Forelands or Churning Mists",
        ["harrowing_memory"] = "Dravanian Hinterlands or Azys Lla",
        ["haunting_memory"] = "The Fringes, The Peaks, or The Lochs",
        ["vexatious_memory"] = "Ruby Sea, Yanxia, or Azim Steppe",
        ["bitter_memory"] = "Bozjan Southern Front, level 60 dungeons, or leveling roulette",
        ["loathsome_memory"] = "Crystal Tower raids, Castrum, or Bozja critical engagements",
        ["bleak_memory"] = "Zadnor Northern Plateau or selected Eden raids",
        ["lurid_memory"] = "Zadnor Northern Plateau or selected Eden raids",
    };

    private void ApplyWindowModeLayout()
    {
        if (this.configuration.UseControlPanelMode && !this.configuration.UseFarmingDashboard)
        {
            this.SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(600, 420), MaximumSize = new Vector2(1200, 1200) };
            if (this.lastAppliedControlPanelMode != true) ImGui.SetWindowSize(new Vector2(720, 600), ImGuiCond.Always);
            this.lastAppliedControlPanelMode = true; this.lastAppliedFarmingDashboard = false;
            return;
        }
        if (this.UseUnifiedWorkspaceChrome)
        {
            this.SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(760, 540), MaximumSize = new Vector2(1700, 1300) };
            if (this.lastAppliedFarmingDashboard != true) ImGui.SetWindowSize(new Vector2(Math.Min(1080, ImGui.GetIO().DisplaySize.X - 32), Math.Min(780, ImGui.GetIO().DisplaySize.Y - 64)), ImGuiCond.Always);
            this.lastAppliedFarmingDashboard = true; this.lastAppliedControlPanelMode = null;
            return;
        }
        this.lastAppliedFarmingDashboard = false;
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
                useControlPanelMode ? new Vector2(720f, 540f) : new Vector2(1040f, 760f),
            ImGuiCond.Always);
    }

    private void SetControlPanelMode(bool enabled)
    {
        if (this.configuration.UseControlPanelMode == enabled && (!enabled || !this.configuration.UseFarmingDashboard))
        {
            return;
        }

        this.configuration.UseFarmingDashboard = false;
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
        if (ImGui.SmallButton("Farming dashboard")) { this.configuration.UseFarmingDashboard = true; this.configuration.Save(); }
        var label = this.configuration.UseControlPanelMode
            ? "Open full workspace"
            : "Minimize to control panel";
        var size = fullWidth ? new Vector2(-1f, 0f) : new Vector2(188f, 0f);
        if (ImGui.Button(label, size))
        {
            this.SetControlPanelMode(!this.configuration.UseControlPanelMode);
        }
    }

    private void DrawLegacyControlPanel(FateViewModel? selectedFate)
    {
        this.UpdateAutomationStageSnapshot();

        var territoryTypeRowId = this.clientState.TerritoryType;
        var zoneName = this.GetZoneName(territoryTypeRowId) ?? $"Territory {territoryTypeRowId}";
        var pendingReadyCount = this.GetPendingReadyCompletionCount();

        this.DrawControlPanelPrimaryActions(selectedFate, pendingReadyCount);
        this.DrawControlPanelTopToggles();

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        if (ImGui.BeginTable("iFateControlPanelHeader", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Summary", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Mode", ImGuiTableColumnFlags.WidthFixed, 188f);
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), this.configuration.PreferredGreeting);
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{zoneName}  |  I{this.clientState.Instance}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Live FATEs {this.visibleFates.Count}  |  Pending applies {pendingReadyCount}");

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
            if (this.HasActiveLiveFateFilters() && ImGui.Button("Reset FATE filters", new Vector2(-1f, 0f)))
            {
                this.ResetLiveFateFilters();
            }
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

    private void DrawControlPanelTopToggles()
    {
        var humanizedDodge = this.configuration.EnableHumanizedCombatAvoidance;
        if (ImGui.Checkbox("Humanized dodge", ref humanizedDodge))
        {
            var previousValue = this.configuration.EnableHumanizedCombatAvoidance;
            this.configuration.EnableHumanizedCombatAvoidance = humanizedDodge;
            if (humanizedDodge)
            {
                this.configuration.EnableCombatAvoidance = true;
                this.configuration.UseNewAvoidanceSystem = true;
            }

            this.configuration.Save();
            this.RecordSettingChange("Humanized dodge", previousValue, humanizedDodge, "Combat settings");
        }

        ImGui.SameLine(0f, 14f);
        ImGui.TextColored(
            this.configuration.EnableCombatAvoidance
                ? new Vector4(0.68f, 0.68f, 0.74f, 1f)
                : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            this.configuration.EnableCombatAvoidance ? "combat avoidance on" : "combat avoidance off");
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

    private void DrawControlPanelMemoryInventorySummary()
    {
        var memories = FateContentCatalog.AllEntries()
            .Where(IsResistanceMemoryEntry)
            .GroupBy(entry => entry.ProgressKey, StringComparer.Ordinal)
            .Select(group =>
            {
                var entry = group.First();
                var state = this.EnsureProgressState(entry);
                return new
                {
                    Entry = entry,
                    Current = Math.Clamp(state.Current, 0, state.Target),
                    Target = state.Target,
                };
            })
            .Where(memory => memory.Current > 0 || memory.Current < memory.Target)
            .OrderBy(memory => GetControlPanelMemorySortOrder(memory.Entry.ProgressKey))
            .ThenByDescending(memory => memory.Current)
            .ThenBy(memory => BuildCompactControlPanelProgressTitle(memory.Entry.Title), StringComparer.Ordinal)
            .Take(5)
            .ToList();

        if (memories.Count == 0)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Memories: none tracked");
            return;
        }

        var summary = string.Join("  |  ", memories
            .Take(3)
            .Select(memory => $"{BuildShortControlPanelMemoryName(memory.Entry.Title)} {memory.Current}/{memory.Target}"));
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Memories: {summary}");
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
            this.DrawControlPanelMemoryProgress(selectedFate, territoryTypeRowId);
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

        this.DrawControlPanelMemoryProgress(selectedFate, territoryTypeRowId);
    }

    private void DrawControlPanelMemoryProgress(FateViewModel? selectedFate, uint territoryTypeRowId)
    {
        var zoneMemoryEntries = this.GetZoneContentEntries(selectedFate);
        if (zoneMemoryEntries.Count == 0)
        {
            zoneMemoryEntries = this.GetZoneContentEntries(territoryTypeRowId);
        }

        zoneMemoryEntries = zoneMemoryEntries
            .Where(IsResistanceMemoryEntry)
            .GroupBy(entry => entry.ProgressKey, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();

        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), "Resistance Memories");

        var visibleMemoryGroups = FateContentCatalog.AllEntries()
            .Where(IsResistanceMemoryEntry)
            .GroupBy(entry => entry.ProgressKey, StringComparer.Ordinal)
            .Select(group => new
            {
                Entry = group.First(),
                Zones = string.Join(", ", group.Select(entry => entry.ZoneName).Distinct(StringComparer.Ordinal).Take(3)),
            })
            .Select(group => new
            {
                group.Entry,
                group.Zones,
                State = this.EnsureProgressState(group.Entry),
                IsCurrentZone = zoneMemoryEntries.Any(entry => entry.ProgressKey == group.Entry.ProgressKey),
            })
            .Where(group => group.IsCurrentZone || group.State.Current < group.State.Target)
            .OrderByDescending(group => group.IsCurrentZone)
            .ThenBy(group => GetControlPanelMemorySortOrder(group.Entry.ProgressKey))
            .ThenBy(group => group.State.Current / Math.Max(1f, group.State.Target))
            .ThenBy(group => group.Entry.Title, StringComparer.Ordinal)
            .Take(5)
            .ToList();

        if (visibleMemoryGroups.Count == 0)
        {
            ImGui.TextColored(new Vector4(0.44f, 0.86f, 0.58f, 1f), "All tracked Resistance Memories are complete.");
            return;
        }

        foreach (var group in visibleMemoryGroups)
        {
            this.DrawControlPanelMemoryEntry(group.Entry, group.IsCurrentZone, group.Zones, group.State);
        }
    }

    private void DrawControlPanelMemoryEntry(FateZoneContentEntry entry, bool isCurrentZone, string? zones = null, FateProgressState? knownState = null)
    {
        var state = knownState ?? this.EnsureProgressState(entry);
        var current = Math.Clamp(state.Current, 0, state.Target);
        var title = BuildCompactControlPanelProgressTitle(entry.Title);
        ImGui.PushID($"iFateControlPanelMemory::{entry.ProgressKey}");
        ImGui.TextColored(
            isCurrentZone ? new Vector4(0.84f, 0.76f, 0.50f, 1f) : new Vector4(0.92f, 0.90f, 0.84f, 1f),
            isCurrentZone ? $"{title}  |  current zone" : title);
        var availableWidth = MathF.Max(120f, ImGui.GetContentRegionAvail().X);
        ImGui.ProgressBar(this.GetProgressRatio(current, state.Target), new Vector2(availableWidth, 0f), $"{current}/{state.Target} {entry.UnitLabel}");
        ImGui.TextWrapped(GetControlPanelMemoryFarmHint(entry, zones));
        ImGui.Spacing();
        ImGui.PopID();
    }

    private static bool IsResistanceMemoryEntry(FateZoneContentEntry entry)
        => string.Equals(entry.UnitLabel, "Memories", StringComparison.Ordinal);

    private static string GetControlPanelMemoryFarmHint(FateZoneContentEntry entry, string? fallback = null)
        => ControlPanelMemoryFarmHints.TryGetValue(entry.ProgressKey, out var hint)
            ? hint
            : fallback ?? entry.Source;

    private static int GetControlPanelMemorySortOrder(string progressKey)
        => progressKey switch
        {
            "tortured_memory" => 0,
            "sorrowful_memory" => 1,
            "harrowing_memory" => 2,
            "haunting_memory" => 3,
            "vexatious_memory" => 4,
            "bitter_memory" => 5,
            "loathsome_memory" => 6,
            "bleak_memory" => 7,
            "lurid_memory" => 8,
            _ => 100,
        };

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

    private static string BuildShortControlPanelMemoryName(string title)
    {
        var compactTitle = BuildCompactControlPanelProgressTitle(title)
            .Replace(" Memory (Bozja)", string.Empty, StringComparison.Ordinal)
            .Replace(" Memory", string.Empty, StringComparison.Ordinal);
        return compactTitle.Length <= 12 ? compactTitle : compactTitle[..12];
    }

    private static string BuildControlPanelSharedFateRankLabel(string campaignKey, int current, int target)
    {
        var rank = SharedFateRankEstimate.Calculate(current, campaignKey == "shared_fate_dt", 0);
        return current >= target ? $"Rank {rank.MaximumRank} complete" : $"Rank {rank.Rank}";
    }

    private static string BuildControlPanelSharedFateNextMilestoneLabel(string campaignKey, int current, int target)
    {
        var rank = SharedFateRankEstimate.Calculate(current, campaignKey == "shared_fate_dt", 0);
        return current >= target || rank.Remaining == 0 ? "Zone rewards maxed." : $"{rank.Remaining} to Rank {rank.Rank + 1}";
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
