using System.Numerics;
using Dalamud.Bindings.ImGui;
using iFate.Content;
using static iFate.Windows.FateDisplayHelpers;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private bool showOnlyCurrentZonePlanning;
    private bool showOnlyLivePlanning;
    private bool showOnlyRelayPlanning;
    private string? selectedPlanningKey;

    private void DrawPlanningTab()
    {
        this.UpdateAutomationStageSnapshot();
        var entries = this.BuildPlanningEntries();
        var selected = this.ResolveSelectedPlanningEntry(entries);
        var useSplitLayout = !this.UseCompactLayout(1180f);

        ImGui.TextWrapped("Planning combines live route recommendations, stored sightings, relay-backed map intel, and the current automation stage into one queue. Use it to decide whether to push the current zone, pivot to a relay callout, or stop the existing route.");
        ImGui.Spacing();

        this.DrawPlanningSummary(entries);
        ImGui.Spacing();

        if (selected is not null)
        {
            this.DrawPlanningLeadCard(selected);
            ImGui.Spacing();
        }

        if (useSplitLayout && ImGui.BeginTable("iFatePlanningLayout", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Left", ImGuiTableColumnFlags.WidthStretch, 0.95f);
            ImGui.TableSetupColumn("Right", ImGuiTableColumnFlags.WidthStretch, 1.05f);

            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            this.DrawAutomationStageBoard();
            ImGui.Spacing();
            this.DrawPlanningSketch(entries, selected);

            ImGui.TableSetColumnIndex(1);
            this.DrawPlanningQueue(entries, selected);
            ImGui.EndTable();
            return;
        }

        this.DrawAutomationStageBoard();
        ImGui.Spacing();
        this.DrawPlanningSketch(entries, selected);
        ImGui.Spacing();
        this.DrawPlanningQueue(entries, selected);
    }

    private List<PlanningEntry> BuildPlanningEntries()
    {
        var entries = new List<PlanningEntry>(this.visibleFates.Count + this.configuration.SightingsInbox.Count);
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        var recommendationIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < this.routeRecommendations.Count; index++)
        {
            recommendationIndex[this.routeRecommendations[index].Key] = index;
        }

        foreach (var liveFate in this.visibleFates)
        {
            var record = this.Sightings.FindSightingRecord(liveFate.Key, liveFate.TerritoryTypeRowId, liveFate.Name);
            var entry = this.BuildPlanningEntry(liveFate, record, recommendationIndex.TryGetValue(liveFate.Key, out var rank) ? rank : null);
            if (!this.ShouldShowPlanningEntry(entry))
            {
                continue;
            }

            entries.Add(entry);
            seenKeys.Add(entry.SelectionKey);
        }

        foreach (var record in this.configuration.SightingsInbox)
        {
            var selectionKey = BuildPlanningSelectionKey(record.TerritoryTypeRowId, record.Name);
            if (!seenKeys.Add(selectionKey))
            {
                continue;
            }

            var liveMatch = this.Sightings.FindVisibleSightingMatch(record);
            var entry = this.BuildPlanningEntry(liveMatch, record, null);
            if (!this.ShouldShowPlanningEntry(entry))
            {
                continue;
            }

            entries.Add(entry);
        }

        entries.Sort(static (left, right) =>
        {
            var scoreComparison = right.Score.CompareTo(left.Score);
            if (scoreComparison != 0)
            {
                return scoreComparison;
            }

            var liveComparison = right.IsLive.CompareTo(left.IsLive);
            if (liveComparison != 0)
            {
                return liveComparison;
            }

            var seenComparison = right.LastSeenUtc.CompareTo(left.LastSeenUtc);
            if (seenComparison != 0)
            {
                return seenComparison;
            }

            return string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        });

        return entries;
    }

    private PlanningEntry BuildPlanningEntry(FateViewModel? liveMatch, FateSightingRecord? record, int? recommendationRank)
    {
        if (liveMatch is not null)
        {
            var livePreparation = (record is not null && this.Sightings.IsFreshPreparationSighting(record))
                || IsPreparationState(liveMatch.StateLabel);
            var hasMap = this.TryBuildMapLink(liveMatch, out var mapId, out var mapCoordinates, out _);
            var nearestAetheryte = this.GetNearestAetheryteHint(liveMatch);
            var sourceLabel = record?.HasRelayIntel == true
                ? GetSightingSourceLabel(hasLocalObservation: true, hasRelayIntel: true)
                : "Live tracker";
            var accessLabel = nearestAetheryte is not null
                ? $"Aetheryte: {nearestAetheryte.Name} ({nearestAetheryte.GilCost} gil)"
                : liveMatch.TerritoryTypeRowId == this.clientState.TerritoryType
                    ? "Same territory route"
                    : "Cross-territory route";
            var intelLabel = recommendationRank.HasValue
                ? $"Route rank {recommendationRank.Value + 1}  |  {BuildShortReason(liveMatch)}"
                : BuildShortReason(liveMatch);
            var score = 500 + liveMatch.PriorityScore + (recommendationRank.HasValue ? Math.Max(25, 120 - (recommendationRank.Value * 20)) : 0) + (record?.HasRelayIntel == true ? 30 : 0) + (livePreparation ? 30 : 0);
            return new PlanningEntry(
                BuildPlanningSelectionKey(liveMatch.TerritoryTypeRowId, liveMatch.Name),
                liveMatch,
                record,
                liveMatch.Name,
                liveMatch.ZoneName,
                liveMatch.TerritoryTypeRowId,
                sourceLabel,
                intelLabel,
                $"{liveMatch.ProgressLabel}  |  {liveMatch.TimeRemainingLabel}  |  {liveMatch.DistanceLabel}",
                accessLabel,
                liveMatch.UrgencyColor,
                score,
                liveMatch.TerritoryTypeRowId == this.clientState.TerritoryType,
                record?.HasRelayIntel == true,
                true,
                recommendationRank.HasValue,
                livePreparation,
                hasMap,
                mapId,
                hasMap ? mapCoordinates : Vector2.Zero,
                record?.LastSeenUtc ?? DateTime.UtcNow);
        }

        record ??= new FateSightingRecord();
        var storedPreparation = this.Sightings.IsFreshPreparationSighting(record);
        var freshnessScore = storedPreparation
        ? 120
        : record.LastSeenUtc >= DateTime.UtcNow.AddMinutes(-10)
        ? 80
        : record.LastSeenUtc >= DateTime.UtcNow.AddHours(-1)
            ? 45
            : 20;
        var preparationBoost = storedPreparation
        ? (record.TerritoryTypeRowId == this.clientState.TerritoryType ? 220 : 180)
        : 0;
        var scoreFromTags = (record.HasRelayIntel ? 30 : 0)
            + (record.HasBonus ? 28 : 0)
            + (record.IsLikelyBoss ? 18 : 0)
            + (record.IsFarmPriority ? 16 : 0)
            + (record.TerritoryTypeRowId == this.clientState.TerritoryType ? 24 : 0);
        var snapshotLabel = storedPreparation && string.IsNullOrWhiteSpace(record.DetailLabel)
            ? "Preparation relay  |  spawn likely soon"
            : !string.IsNullOrWhiteSpace(record.DetailLabel)
            ? record.DetailLabel
            : $"{record.UrgencyLabel}  |  {record.StateLabel}  |  {FormatSeenAgo(record.LastSeenUtc)}";
        var access = storedPreparation
            ? (record.MapId != 0 ? "Open map now; route when it flips live" : "Preparation sighting; move early")
            : (record.MapId != 0 ? "Stored map link ready" : "Stored sighting");
        return new PlanningEntry(
            BuildPlanningSelectionKey(record.TerritoryTypeRowId, record.Name),
            null,
            record,
            record.Name,
            record.ZoneName,
            record.TerritoryTypeRowId,
            record.Source,
            !string.IsNullOrWhiteSpace(record.DetailLabel) ? record.DetailLabel : record.StateLabel,
            snapshotLabel,
            access,
            GetUrgencyColor(record.UrgencyLabel),
            freshnessScore + scoreFromTags + preparationBoost,
            record.TerritoryTypeRowId == this.clientState.TerritoryType,
            record.HasRelayIntel,
            false,
            false,
            storedPreparation,
            record.MapId != 0 && record.MapX > 0f && record.MapY > 0f,
            record.MapId,
            new Vector2(record.MapX, record.MapY),
            record.LastSeenUtc);
    }

    private bool ShouldShowPlanningEntry(PlanningEntry entry)
    {
        if (this.showOnlyCurrentZonePlanning && !entry.IsCurrentZone)
        {
            return false;
        }

        if (this.showOnlyLivePlanning && !entry.IsLive)
        {
            return false;
        }

        if (this.showOnlyRelayPlanning && !entry.HasRelayIntel)
        {
            return false;
        }

        return true;
    }

    private PlanningEntry? ResolveSelectedPlanningEntry(IReadOnlyList<PlanningEntry> entries)
    {
        if (entries.Count == 0)
        {
            this.selectedPlanningKey = null;
            return null;
        }

        if (!string.IsNullOrWhiteSpace(this.selectedPlanningKey))
        {
            var existing = entries.FirstOrDefault(entry => string.Equals(entry.SelectionKey, this.selectedPlanningKey, StringComparison.Ordinal));
            if (existing is not null)
            {
                return existing;
            }
        }

        this.selectedPlanningKey = entries[0].SelectionKey;
        return entries[0];
    }

    private void DrawPlanningSummary(IReadOnlyList<PlanningEntry> entries)
    {
        var liveCount = entries.Count(entry => entry.IsLive);
        var relayCount = entries.Count(entry => entry.HasRelayIntel);
        var prepCount = entries.Count(entry => entry.IsPreparation);
        var currentZoneCount = entries.Count(entry => entry.IsCurrentZone);
        var compactSummary = this.UseCompactLayout(980f);

        if (!this.BeginCollapsiblePanel("iFatePlanningSummary", "Planning summary", new Vector2(0f, compactSummary ? 132f : (this.configuration.CompactWindow ? 104f : 122f))))
        {
            return;
        }

        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Queue {entries.Count}  |  Live {liveCount}  |  Prep {prepCount}  |  Relay-backed {relayCount}  |  Current zone {currentZoneCount}  |  Stage {this.automationStage.Label}");

        if (compactSummary && ImGui.BeginTable("iFatePlanningSummaryFilters", 2, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Checkbox("Current zone only", ref this.showOnlyCurrentZonePlanning);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Live only", ref this.showOnlyLivePlanning);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Relay only", ref this.showOnlyRelayPlanning);
            ImGui.EndTable();
        }
        else
        {
            ImGui.Checkbox("Current zone only", ref this.showOnlyCurrentZonePlanning);
            ImGui.SameLine();
            ImGui.Checkbox("Live only", ref this.showOnlyLivePlanning);
            ImGui.SameLine();
            ImGui.Checkbox("Relay only", ref this.showOnlyRelayPlanning);
            ImGui.SameLine();
        }

        var prepEntry = entries.FirstOrDefault(entry => entry.IsPreparation);
        var activePlan = this.routeRecommendations.FirstOrDefault();
        var summaryText = prepEntry is not null
            ? $"Prep alert: {prepEntry.Name} in {prepEntry.ZoneName} is entering its spawn window. Open the map now so you can move before it goes live."
            : activePlan is not null
                ? $"Top live recommendation is {activePlan.Name} in {activePlan.ZoneName}."
                : "No live recommendation is active right now; stored sightings are carrying the queue.";
        ImGui.TextWrapped(summaryText);
        EndCollapsiblePanel();
    }

    private void DrawPlanningLeadCard(PlanningEntry selected)
    {
        if (!this.BeginCollapsiblePanel("iFatePlanningLead", "Planning lead", new Vector2(0f, this.configuration.CompactWindow ? 136f : 160f)))
        {
            return;
        }

        ImGui.TextColored(selected.AccentColor, selected.Name);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{selected.ZoneName}  |  {selected.SourceLabel}");

        if (selected.LiveMatch is not null)
        {
            ImGui.TextWrapped(this.BuildRouteSummary(selected.LiveMatch));
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), this.BuildEngageSummary(selected.LiveMatch));
        }
        else if (selected.Record is not null)
        {
            var detail = selected.IsPreparation
                ? $"Preparation relay: {selected.Name} is forming now. Open the map or start moving before the live table picks it up."
                : !string.IsNullOrWhiteSpace(selected.Record.DetailLabel)
                    ? selected.Record.DetailLabel
                    : $"Stored {selected.Record.Source.ToLowerInvariant()} callout from {FormatSeenAgo(selected.Record.LastSeenUtc)}.";
            ImGui.TextWrapped(detail);
            ImGui.TextColored(selected.IsPreparation ? selected.AccentColor : new Vector4(0.68f, 0.68f, 0.74f, 1f), selected.AccessLabel);
        }

        this.DrawPlanningActions(selected, includeSelectButton: false, compact: this.UseCompactLayout(920f));
        EndCollapsiblePanel();
    }

    private void DrawPlanningSketch(IReadOnlyList<PlanningEntry> entries, PlanningEntry? selected)
    {
        var territoryTypeRowId = selected is not null && selected.TerritoryTypeRowId != 0
            ? selected.TerritoryTypeRowId
            : this.clientState.TerritoryType;
        var zoneEntries = entries
            .Where(entry => entry.TerritoryTypeRowId == territoryTypeRowId && entry.HasMapCoordinates)
            .Take(12)
            .ToList();

        var height = this.configuration.CompactWindow ? 248f : 296f;
        if (!this.BeginCollapsiblePanel("iFatePlanningSketch", "Planning sketch", new Vector2(0f, height)))
        {
            return;
        }

        if (zoneEntries.Count == 0)
        {
            ImGui.TextWrapped("No map-backed planning entries are available for the currently focused territory.");
            EndCollapsiblePanel();
            return;
        }

        var drawList = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorScreenPos();
        var size = new Vector2(MathF.Max(160f, ImGui.GetContentRegionAvail().X), height - 32f);
        var bottomRight = origin + size;

        var previewMin = origin + new Vector2(14f, 14f);
        var previewMax = bottomRight - new Vector2(14f, 14f);
        var left = previewMin.X;
        var right = previewMax.X;
        var top = previewMin.Y;
        var bottom = previewMax.Y;

        var drewRealMap = false;
        var imageMin = previewMin;
        var imageMax = previewMax;
        if (zoneEntries.Count > 0)
        {
            var primaryMapId = zoneEntries[0].MapId;
            drewRealMap = this.TryDrawGameMapBackground(territoryTypeRowId, primaryMapId, drawList, previewMin, previewMax, out imageMin, out imageMax);
            if (drewRealMap)
            {
                left = imageMin.X;
                right = imageMax.X;
                top = imageMin.Y;
                bottom = imageMax.Y;
                drawList.AddRectFilled(imageMin, imageMax, ImGui.GetColorU32(new Vector4(0.04f, 0.06f, 0.08f, 0.12f)));
                drawList.AddRect(imageMin, imageMax, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.16f)), 6f);
            }
        }

        if (!drewRealMap)
        {
            // Fallback schematic grid
            drawList.AddRectFilled(origin, bottomRight, ImGui.GetColorU32(new Vector4(0.56f, 0.50f, 0.33f, 0.94f)), 10f);
            drawList.AddRect(origin, bottomRight, ImGui.GetColorU32(new Vector4(0.24f, 0.19f, 0.10f, 1f)), 10f, ImDrawFlags.None, 2f);

            for (var grid = 1; grid < 5; grid++)
            {
                var x = left + ((right - left) / 5f) * grid;
                var y = top + ((bottom - top) / 5f) * grid;
                drawList.AddLine(new Vector2(x, top), new Vector2(x, bottom), ImGui.GetColorU32(new Vector4(0.33f, 0.28f, 0.15f, 0.42f)), 1f);
                drawList.AddLine(new Vector2(left, y), new Vector2(right, y), ImGui.GetColorU32(new Vector4(0.33f, 0.28f, 0.15f, 0.42f)), 1f);
            }
        }

        foreach (var entry in zoneEntries)
        {
            if (entry.MapId != zoneEntries[0].MapId) continue;
            var projection = this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.Map>()?.GetRowOrDefault(entry.MapId);
            var uv = projection is { } map ? ZoneMapProjection.MapToUv(entry.MapCoordinates, map.SizeFactor) : new Vector2(.5f);
            var normalizedX = Math.Clamp(uv.X, 0f, 1f);
            var normalizedY = Math.Clamp(uv.Y, 0f, 1f);
            var markerPosition = new Vector2(
                left + ((right - left) * normalizedX),
                top + ((bottom - top) * normalizedY));
            var radius = selected is not null && string.Equals(entry.SelectionKey, selected.SelectionKey, StringComparison.Ordinal) ? 8f : 5f;
            drawList.AddCircleFilled(markerPosition, radius, ImGui.GetColorU32(entry.AccentColor));
            if (selected is not null && string.Equals(entry.SelectionKey, selected.SelectionKey, StringComparison.Ordinal))
            {
                drawList.AddCircle(markerPosition, radius + 4f, ImGui.GetColorU32(new Vector4(0.97f, 0.87f, 0.63f, 0.95f)), 0, 2f);
            }
        }

        var zoneLabel = selected?.ZoneName ?? zoneEntries[0].ZoneName;
        drawList.AddText(new Vector2(previewMin.X, previewMin.Y - 4f), ImGui.GetColorU32(new Vector4(0.92f, 0.90f, 0.84f, 0.94f)), drewRealMap ? "Game map" : "Opportunity spread");
        drawList.AddText(new Vector2(previewMin.X, previewMax.Y - 18f), ImGui.GetColorU32(new Vector4(0.20f, 0.14f, 0.08f, 1f)), zoneLabel);

        ImGui.Dummy(size);
        EndCollapsiblePanel();
    }

    private void DrawPlanningQueue(IReadOnlyList<PlanningEntry> entries, PlanningEntry? selected)
    {
        var compactQueue = this.UseCompactLayout(1080f);
        if (!this.BeginCollapsiblePanel("iFatePlanningQueue", "Opportunity queue", new Vector2(0f, 0f)))
        {
            return;
        }

        if (entries.Count == 0)
        {
            ImGui.TextWrapped("No planning entries match the current filters.");
            EndCollapsiblePanel();
            return;
        }

        if (!ImGui.BeginTable("iFatePlanningQueueTable", compactQueue ? 4 : 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.ScrollY))
        {
            EndCollapsiblePanel();
            return;
        }

        ImGui.TableSetupColumn("Plan", ImGuiTableColumnFlags.WidthFixed, 92f);
        ImGui.TableSetupColumn("FATE");
        ImGui.TableSetupColumn("Intel", ImGuiTableColumnFlags.WidthFixed, compactQueue ? 250f : 230f);
        if (!compactQueue)
        {
            ImGui.TableSetupColumn("Access", ImGuiTableColumnFlags.WidthFixed, 180f);
        }
        ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, compactQueue ? 170f : 230f);
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();

        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            var isSelected = selected is not null && string.Equals(entry.SelectionKey, selected.SelectionKey, StringComparison.Ordinal);

            ImGui.TableNextRow();
            ImGui.PushID(entry.SelectionKey);

            ImGui.TableSetColumnIndex(0);
            var planLabel = entry.IsLive ? $"#{index + 1}" : (entry.IsPreparation ? "Prep" : (entry.HasRelayIntel ? "Relay" : "Stored"));
            var planStateLabel = isSelected ? "focused" : (entry.IsPreparation ? "spawn soon" : (entry.IsRecommended ? "recommended" : "queued"));
            ImGui.TextColored(entry.AccentColor, planLabel);
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), planStateLabel);

            ImGui.TableSetColumnIndex(1);
            if (ImGui.SmallButton(isSelected ? "Focus" : "View"))
            {
                this.selectedPlanningKey = entry.SelectionKey;
            }
            ImGui.SameLine();
            ImGui.TextColored(entry.AccentColor, entry.Name);
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{entry.ZoneName}  |  {entry.SourceLabel}");

            ImGui.TableSetColumnIndex(2);
            ImGui.TextUnformatted(entry.IntelLabel);
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), entry.SnapshotLabel);
            if (compactQueue)
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{entry.AccessLabel}  |  Seen {FormatSeenAgo(entry.LastSeenUtc)}");
            }

            if (!compactQueue)
            {
                ImGui.TableSetColumnIndex(3);
                ImGui.TextUnformatted(entry.AccessLabel);
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Seen {FormatSeenAgo(entry.LastSeenUtc)}");
            }

            ImGui.TableSetColumnIndex(compactQueue ? 3 : 4);
            this.DrawPlanningActions(entry, includeSelectButton: false, compact: compactQueue);

            ImGui.PopID();
        }

        ImGui.EndTable();
        EndCollapsiblePanel();
    }

    private void DrawPlanningActions(PlanningEntry entry, bool includeSelectButton, bool compact = false)
    {
        if (compact)
        {
            if (ImGui.BeginTable("iFatePlanningActionsCompact", 2, ImGuiTableFlags.SizingStretchSame))
            {
                ImGui.TableNextRow();

                if (includeSelectButton)
                {
                    ImGui.TableNextColumn();
                    if (ImGui.SmallButton("Focus"))
                    {
                        this.selectedPlanningKey = entry.SelectionKey;
                    }
                }

                ImGui.TableNextColumn();
                if (ImGui.SmallButton("Map"))
                {
                    this.OpenPlanningEntryOnMap(entry);
                }

                ImGui.TableNextColumn();
                ImGui.BeginDisabled(entry.LiveMatch is null);
                if (ImGui.SmallButton("Track"))
                {
                    this.Sightings.TrackSighting(entry.LiveMatch!);
                }
                ImGui.EndDisabled();

                ImGui.TableNextColumn();
                ImGui.BeginDisabled(entry.LiveMatch is null);
                if (ImGui.SmallButton("Route"))
                {
                    this.StartRouteToFate(entry.LiveMatch!);
                }
                ImGui.EndDisabled();

                ImGui.TableNextColumn();
                if (ImGui.SmallButton("Share"))
                {
                    this.SharePlanningEntryToChat(entry);
                }

                ImGui.EndTable();
            }

            return;
        }

        if (includeSelectButton && ImGui.SmallButton("Focus"))
        {
            this.selectedPlanningKey = entry.SelectionKey;
        }

        if (includeSelectButton)
        {
            ImGui.SameLine();
        }

        if (ImGui.SmallButton("Map"))
        {
            this.OpenPlanningEntryOnMap(entry);
        }
        ImGui.SameLine();

        ImGui.BeginDisabled(entry.LiveMatch is null);
        if (ImGui.SmallButton("Track"))
        {
            this.Sightings.TrackSighting(entry.LiveMatch!);
        }
        ImGui.EndDisabled();
        ImGui.SameLine();

        ImGui.BeginDisabled(entry.LiveMatch is null);
        if (ImGui.SmallButton("Route"))
        {
            this.StartRouteToFate(entry.LiveMatch!);
        }
        ImGui.EndDisabled();
        ImGui.SameLine();

        if (ImGui.SmallButton("Share"))
        {
            this.SharePlanningEntryToChat(entry);
        }
    }

    private void OpenPlanningEntryOnMap(PlanningEntry entry)
    {
        this.RecordManualActivity("Map", "Opened planning entry on map", $"{entry.Name} from {entry.SourceLabel}.", entry.LiveMatch?.Key ?? entry.Record?.Key, entry.Name);
        if (entry.LiveMatch is not null)
        {
            this.OpenFateOnMap(entry.LiveMatch);
            return;
        }

        if (entry.Record is not null)
        {
            this.Sightings.OpenSightingOnMap(entry.Record);
        }
    }

    private void SharePlanningEntryToChat(PlanningEntry entry)
    {
        this.RecordManualActivity("Sharing", "Shared planning entry to chat", $"{entry.Name} from {entry.SourceLabel}.", entry.LiveMatch?.Key ?? entry.Record?.Key, entry.Name);
        if (entry.Record is not null)
        {
            this.Sightings.ShareSightingToChat(entry.Record, entry.LiveMatch);
            return;
        }

        if (entry.LiveMatch is not null)
        {
            this.ShareFateToChat(entry.LiveMatch, includeNearestAetheryte: true);
        }
    }

    private static string BuildPlanningSelectionKey(uint territoryTypeRowId, string fateName)
        => $"plan:{territoryTypeRowId}:{FateContentCatalog.Normalize(fateName)}";

    private sealed record PlanningEntry(
        string SelectionKey,
        FateViewModel? LiveMatch,
        FateSightingRecord? Record,
        string Name,
        string ZoneName,
        uint TerritoryTypeRowId,
        string SourceLabel,
        string IntelLabel,
        string SnapshotLabel,
        string AccessLabel,
        Vector4 AccentColor,
        int Score,
        bool IsCurrentZone,
        bool HasRelayIntel,
        bool IsLive,
        bool IsRecommended,
        bool IsPreparation,
        bool HasMapCoordinates,
        uint MapId,
        Vector2 MapCoordinates,
        DateTime LastSeenUtc);
}
