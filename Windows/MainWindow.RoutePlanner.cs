﻿using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private void DrawRoutePlannerTab()
    {
        this.RoutePlanner.EnsureRoutePlannerLoaded();
        if (this.RoutePlanner.routePlannerState is null)
        {
            return;
        }

        var zoneSummaries = this.RoutePlanner.BuildRoutePlannerZoneSummaries();
        var candidates = this.RoutePlanner.BuildRoutePlannerCandidates();
        var routePlans = this.RoutePlanner.routePlannerEnableMultiHop
            ? this.RoutePlanner.BuildRoutePlannerRoutePlans(candidates)
            : [];
        var suggestion = this.RoutePlanner.GetPlannerSuggestion();

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "FATE Route Planner");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Redesigned planner: every live FATE across every visible map, ranked globally.");
        ImGui.Spacing();

        if (ImGui.BeginTable("RoutePlannerFilters", 4, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Checkbox("Live only", ref this.RoutePlanner.routePlannerShowOnlyLive);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Current zone only", ref this.RoutePlanner.routePlannerShowOnlyCurrentZone);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Prioritize bosses", ref this.RoutePlanner.routePlannerPrioritizeBoss);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Auto-sync planner zone", ref this.RoutePlanner.routePlannerAutoSyncPlannerZone);
            ImGui.EndTable();
        }

        if (ImGui.BeginTable("RoutePlannerRouteTuning", 4, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Checkbox("Enable multi-hop route", ref this.RoutePlanner.routePlannerEnableMultiHop);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Favor same-zone chaining", ref this.RoutePlanner.routePlannerFavorSameZoneChain);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Avoid duplicate zones in chain", ref this.RoutePlanner.routePlannerAvoidDuplicateZonesInChain);
            ImGui.TableNextColumn();
            ImGui.SetNextItemWidth(-1f);
            ImGui.SliderInt("##RoutePlannerSequenceLength", ref this.RoutePlanner.routePlannerSequenceLength, 2, 6, $"Route length: {this.RoutePlanner.routePlannerSequenceLength}");
            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.TextWrapped($"Suggested next move: {suggestion.text}");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), suggestion.hint);
        ImGui.Spacing();

        if (ImGui.Button("Reset planner session"))
        {
            this.RoutePlanner.routePlannerState.ZoneProgress.Clear();
            this.RoutePlanner.routePlannerState.Log.Clear();
            this.RoutePlanner.routePlannerState.CurrentZoneName = this.GetZoneName(this.clientState.TerritoryType) ?? string.Empty;
            this.RoutePlanner.routePlannerSelectedZoneName = this.RoutePlanner.routePlannerState.CurrentZoneName;
            this.RoutePlanner.AddRoutePlannerLog("Planner session reset.");
            this.RoutePlanner.SaveRoutePlannerState();
        }

        ImGui.SameLine();
        if (ImGui.Button("Set planner zone to current territory"))
        {
            var zoneName = this.GetZoneName(this.clientState.TerritoryType) ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(zoneName))
            {
                this.RoutePlanner.routePlannerState.CurrentZoneName = zoneName;
                this.RoutePlanner.routePlannerSelectedZoneName = zoneName;
                this.configuration.PlannerCurrentZoneId = this.clientState.TerritoryType.ToString();
                this.configuration.Save();
                this.RoutePlanner.AddRoutePlannerLog($"Planner zone set to {zoneName}.");
                this.RoutePlanner.SaveRoutePlannerState();
            }
        }

        ImGui.Spacing();
        if (this.RoutePlanner.routePlannerEnableMultiHop)
        {
            this.DrawRoutePlannerRoutePlans(routePlans);
            ImGui.Spacing();
        }

        if (ImGui.BeginTable("RoutePlannerSummary", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Zones", ImGuiTableColumnFlags.WidthStretch, 0.95f);
            ImGui.TableSetupColumn("Candidates", ImGuiTableColumnFlags.WidthStretch, 1.05f);
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            this.DrawRoutePlannerZoneSummary(zoneSummaries);

            ImGui.TableSetColumnIndex(1);
            this.DrawRoutePlannerCandidates(candidates);

            ImGui.EndTable();
        }

        ImGui.Spacing();
        this.DrawRoutePlannerLog();
    }

    private void DrawRoutePlannerZoneSummary(IReadOnlyList<RoutePlannerService.RoutePlannerZoneSummary> zoneSummaries)
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Zone summary");
        if (zoneSummaries.Count == 0)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No visible zones right now.");
            return;
        }

        if (ImGui.BeginChild("RoutePlannerService.RoutePlannerZoneSummaryChild", new Vector2(0, 340f), true))
        {
            foreach (var summary in zoneSummaries)
            {
                var isCurrent = string.Equals(this.RoutePlanner.routePlannerState?.CurrentZoneName, summary.ZoneName, StringComparison.OrdinalIgnoreCase);
                var zoneColor = isCurrent ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.92f, 0.92f, 1f);
                ImGui.TextColored(zoneColor, isCurrent ? $"{summary.ZoneName} (planner current)" : summary.ZoneName);
                ImGui.TextColored(
                    GetRoutePlannerScoreColor(summary.ZoneScore),
                    $"Score {summary.ZoneScore}  |  Live {summary.LiveFates}/{summary.TotalFates}  |  Boss {summary.BossLive}  |  Bonus {summary.BonusLive}  |  Farm {summary.FarmLive}");
                ImGui.TextColored(
                    new Vector4(0.68f, 0.68f, 0.74f, 1f),
                    $"Completed {summary.Completed}  |  Manual skips {summary.ManualSkips}");

                if (ImGui.SmallButton($"Set current##RoutePlannerZoneSet_{summary.TerritoryTypeRowId}"))
                {
                    this.RoutePlanner.routePlannerState!.CurrentZoneName = summary.ZoneName;
                    this.RoutePlanner.routePlannerSelectedZoneName = summary.ZoneName;
                    this.configuration.PlannerCurrentZoneId = summary.TerritoryTypeRowId.ToString();
                    this.configuration.Save();
                    this.RoutePlanner.AddRoutePlannerLog($"Planner zone set to {summary.ZoneName}.");
                    this.RoutePlanner.SaveRoutePlannerState();
                }

                ImGui.Separator();
            }
        }

        ImGui.EndChild();
    }

    private void DrawRoutePlannerCandidates(IReadOnlyList<RoutePlannerService.RoutePlannerCandidate> candidates)
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Global FATE candidates");
        if (candidates.Count == 0)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No candidates matched the current filters.");
            return;
        }

        if (ImGui.BeginChild("RoutePlannerCandidatesChild", new Vector2(0, 340f), true))
        {
            var maxRows = Math.Min(40, candidates.Count);
            for (var index = 0; index < maxRows; index++)
            {
                var candidate = candidates[index];
                var fate = candidate.Fate;
                var zoneName = this.GetZoneName(fate.TerritoryTypeRowId) ?? fate.ZoneName;
                var rowColor = index == 0
                    ? new Vector4(0.44f, 0.86f, 0.58f, 1f)
                    : new Vector4(0.92f, 0.92f, 0.92f, 1f);
                ImGui.TextColored(rowColor, $"#{index + 1}  {fate.Name}");
                ImGui.TextColored(
                    GetRoutePlannerScoreColor(candidate.Score),
                    $"{zoneName}  |  score {candidate.Score}  |  {fate.ProgressLabel}  |  {fate.TimeRemainingLabel}  |  {fate.DistanceLabel}");
                ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), candidate.Reason);

                if (ImGui.SmallButton($"Track##RoutePlannerTrack_{fate.Key}_{index}"))
                {
                    this.SelectTrackedFate(
                        fate,
                        ActivityJournalOrigin.Manual,
                        "Route planner",
                        "Tracked FATE from redesigned planner");
                    this.RoutePlanner.AddRoutePlannerLog($"Tracked {fate.Name} ({zoneName}).");
                    this.RoutePlanner.SaveRoutePlannerState();
                }

                ImGui.SameLine();
                if (ImGui.SmallButton($"Complete##RoutePlannerComplete_{fate.Key}_{index}"))
                {
                    var progress = this.RoutePlanner.GetOrCreateRoutePlannerZoneProgress(zoneName);
                    progress.Completed++;
                    progress.LastUpdatedUtc = DateTime.UtcNow;
                    this.RoutePlanner.AddRoutePlannerLog($"Marked completion in {zoneName}: {fate.Name}.");
                    this.RoutePlanner.SaveRoutePlannerState();
                }

                ImGui.SameLine();
                if (ImGui.SmallButton($"Skip##RoutePlannerSkip_{fate.Key}_{index}"))
                {
                    var progress = this.RoutePlanner.GetOrCreateRoutePlannerZoneProgress(zoneName);
                    progress.ManualSkips++;
                    progress.LastUpdatedUtc = DateTime.UtcNow;
                    this.RoutePlanner.AddRoutePlannerLog($"Skipped {fate.Name} in {zoneName}.");
                    this.RoutePlanner.SaveRoutePlannerState();
                }

                ImGui.SameLine();
                if (candidate.HasMapLink && ImGui.SmallButton($"Map##RoutePlannerMap_{fate.Key}_{index}"))
                {
                    var mapLink = new MapLinkPayload(
                        fate.TerritoryTypeRowId,
                        candidate.MapId,
                        candidate.MapCoordinates.X,
                        candidate.MapCoordinates.Y,
                        0f);
                    this.gameGui.OpenMapWithMapLink(mapLink);
                    this.RoutePlanner.AddRoutePlannerLog($"Opened map for {fate.Name}.");
                    this.RoutePlanner.SaveRoutePlannerState();
                }

                ImGui.SameLine();
                if (ImGui.SmallButton($"Set zone##RoutePlannerSetZone_{fate.Key}_{index}"))
                {
                    this.RoutePlanner.routePlannerState!.CurrentZoneName = zoneName;
                    this.RoutePlanner.routePlannerSelectedZoneName = zoneName;
                    this.configuration.PlannerCurrentZoneId = fate.TerritoryTypeRowId.ToString();
                    this.configuration.Save();
                    this.RoutePlanner.AddRoutePlannerLog($"Planner zone set to {zoneName} from candidate.");
                    this.RoutePlanner.SaveRoutePlannerState();
                }

                if (this.RoutePlanner.routePlannerAutoSyncPlannerZone
                    && index == 0
                    && !string.Equals(this.RoutePlanner.routePlannerState?.CurrentZoneName, zoneName, StringComparison.OrdinalIgnoreCase))
                {
                    this.RoutePlanner.routePlannerState!.CurrentZoneName = zoneName;
                    this.RoutePlanner.routePlannerSelectedZoneName = zoneName;
                    this.configuration.PlannerCurrentZoneId = fate.TerritoryTypeRowId.ToString();
                    this.configuration.Save();
                    this.RoutePlanner.AddRoutePlannerLog($"Auto-synced planner zone to {zoneName}.");
                    this.RoutePlanner.SaveRoutePlannerState();
                }

                ImGui.Separator();
            }
        }

        ImGui.EndChild();
    }

    private void DrawRoutePlannerRoutePlans(IReadOnlyList<RoutePlannerService.RoutePlannerRoutePlan> plans)
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Multi-hop route plans");
        if (plans.Count == 0)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No viable route chains yet.");
            return;
        }

        if (ImGui.BeginChild("RoutePlannerRoutePlansChild", new Vector2(0, 240f), true))
        {
            for (var planIndex = 0; planIndex < plans.Count; planIndex++)
            {
                var plan = plans[planIndex];
                ImGui.TextColored(
                    planIndex == 0 ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.92f, 0.92f, 1f),
                    $"Route #{planIndex + 1}: {plan.Summary}");

                for (var stepIndex = 0; stepIndex < plan.Steps.Count; stepIndex++)
                {
                    var step = plan.Steps[stepIndex];
                    var fate = step.Candidate.Fate;
                    var zoneName = this.GetZoneName(fate.TerritoryTypeRowId) ?? fate.ZoneName;
                    ImGui.TextColored(
                        new Vector4(0.84f, 0.76f, 0.50f, 1f),
                        $"  {stepIndex + 1}. {fate.Name} [{zoneName}] score {step.AdjustedScore} (travel -{step.TravelPenalty}, zone -{step.ZonePenalty}, chain +{step.ChainBonus})");
                }

                var topStep = plan.Steps[0];
                if (ImGui.SmallButton($"Track Route Start##RoutePlannerRouteTrack_{planIndex}"))
                {
                    this.SelectTrackedFate(
                        topStep.Candidate.Fate,
                        ActivityJournalOrigin.Manual,
                        "Route planner",
                        "Tracked route-start FATE from multi-hop planner");
                    this.RoutePlanner.AddRoutePlannerLog($"Tracked route #{planIndex + 1} start: {topStep.Candidate.Fate.Name}.");
                    this.RoutePlanner.SaveRoutePlannerState();
                }

                ImGui.SameLine();
                if (ImGui.SmallButton($"Copy Route##RoutePlannerRouteCopy_{planIndex}"))
                {
                    var routeText = string.Join(" -> ", plan.Steps.Select(step => step.Candidate.Fate.Name));
                    ImGui.SetClipboardText(routeText);
                    this.RoutePlanner.AddRoutePlannerLog($"Copied route #{planIndex + 1}: {routeText}.");
                    this.RoutePlanner.SaveRoutePlannerState();
                }

                ImGui.Separator();
            }
        }

        ImGui.EndChild();
    }

    private void DrawRoutePlannerLog()
    {
        if (this.RoutePlanner.routePlannerState is null)
        {
            return;
        }

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Planner log");
        if (ImGui.BeginChild("RoutePlannerLogChild", new Vector2(0, 180f), true))
        {
            if (this.RoutePlanner.routePlannerState.Log.Count == 0)
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No planner actions yet.");
            }
            else
            {
                foreach (var entry in this.RoutePlanner.routePlannerState.Log)
                {
                    ImGui.TextUnformatted(entry);
                }
            }
        }

        ImGui.EndChild();
    }

    private void DrawControlPanelRoutePlannerMini()
    {
        this.RoutePlanner.EnsureRoutePlannerLoaded();
        var suggestion = this.RoutePlanner.GetPlannerSuggestion();
        var candidates = this.RoutePlanner.BuildRoutePlannerCandidates();
        var top = candidates.FirstOrDefault();
        var routePlans = this.RoutePlanner.routePlannerEnableMultiHop
            ? this.RoutePlanner.BuildRoutePlannerRoutePlans(candidates, maxPlans: 1)
            : [];
        var topPlan = routePlans.FirstOrDefault();

        ImGui.Separator();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Route Planner");
        ImGui.TextWrapped(suggestion.text);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), suggestion.hint);

        if (top is not null)
        {
            ImGui.TextColored(
                new Vector4(0.84f, 0.76f, 0.50f, 1f),
                $"Top target: {top.Fate.Name} ({this.GetZoneName(top.Fate.TerritoryTypeRowId) ?? top.Fate.ZoneName})  |  score {top.Score}");
        }
        if (topPlan is not null)
        {
            var routeText = string.Join(" -> ", topPlan.Steps.Select(step => step.Candidate.Fate.Name));
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Best route: {routeText}");
        }

        ImGui.Spacing();
        if (ImGui.SmallButton("Open Planner"))
        {
            this.RoutePlanner.showRoutePlannerPopup = true;
        }

        ImGui.SameLine();
        if (top is not null && ImGui.SmallButton("Track Top"))
        {
            this.SelectTrackedFate(
                top.Fate,
                ActivityJournalOrigin.Manual,
                "Control panel",
                "Tracked top planner candidate");
            this.RoutePlanner.AddRoutePlannerLog($"Tracked top candidate from control panel: {top.Fate.Name}.");
            this.RoutePlanner.SaveRoutePlannerState();
        }

        ImGui.SameLine();
        if (topPlan is not null && ImGui.SmallButton("Track Route"))
        {
            var firstStep = topPlan.Steps[0];
            this.SelectTrackedFate(
                firstStep.Candidate.Fate,
                ActivityJournalOrigin.Manual,
                "Control panel",
                "Tracked top multi-hop route start");
            this.RoutePlanner.AddRoutePlannerLog($"Tracked top route start from control panel: {firstStep.Candidate.Fate.Name}.");
            this.RoutePlanner.SaveRoutePlannerState();
        }

        ImGui.SameLine();
        if (ImGui.SmallButton("Sync to Automation"))
        {
            var currentZoneName = this.RoutePlanner.routePlannerState?.CurrentZoneName;
            if (!string.IsNullOrWhiteSpace(currentZoneName))
            {
                var territoryTypeRowId = this.ResolveTerritoryTypeRowId(currentZoneName);
                if (territoryTypeRowId != 0)
                {
                    this.configuration.PlannerCurrentZoneId = territoryTypeRowId.ToString();
                    this.configuration.Save();
                    this.RoutePlanner.AddRoutePlannerLog($"Planner zone synced to automation: {currentZoneName}.");
                    this.RoutePlanner.SaveRoutePlannerState();
                }
            }
        }
    }

    private static Vector4 GetRoutePlannerScoreColor(int score)
        => score >= 420
            ? new Vector4(0.44f, 0.86f, 0.58f, 1f)
            : score >= 300
                ? new Vector4(0.95f, 0.82f, 0.42f, 1f)
                : new Vector4(0.78f, 0.74f, 0.68f, 1f);
}
