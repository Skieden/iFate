using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Utility;
using iFate.Services;
using static iFate.Windows.FateDisplayHelpers;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    internal FateViewModel? FindVisibleSightingMatch(FateSightingRecord record)
        => this.Sightings.FindVisibleSightingMatch(record);

    internal string GetSightingSourceLabel(bool hasLocalObservation, bool hasRelayIntel)
        => SightingsService.GetSightingSourceLabel(hasLocalObservation, hasRelayIntel);

    internal string BuildRelaySightingKey(uint territoryTypeRowId, string fateName)
        => SightingsService.BuildRelaySightingKey(territoryTypeRowId, fateName);

    internal bool IsPreparationState(string? stateLabel)
        => SightingsService.IsPreparationState(stateLabel);

    private void DrawSightingsTab()
    {
        var entries = this.Sightings.BuildSightingDisplayEntries();
        var useSplitSummary = !this.UseCompactLayout(1120f);

        ImGui.TextWrapped("Sightings inbox keeps a longer-lived, action-oriented record of observed FATE windows. Live entries can be tracked or routed immediately; stored local and relay sightings can still be opened or shared on the map after they drop out of view.");
        ImGui.Spacing();

        this.DrawSightingsSummary(entries);
        ImGui.Spacing();
        if (useSplitSummary && ImGui.BeginTable("iFateSightingsOverviewLayout", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("ZoneStats", ImGuiTableColumnFlags.WidthStretch, 1f);
            ImGui.TableSetupColumn("Recent", ImGuiTableColumnFlags.WidthStretch, 1f);
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            this.DrawZoneStatsBoard();
            ImGui.TableSetColumnIndex(1);
            this.DrawRecentSightingsBoard();
            ImGui.EndTable();
        }
        else
        {
            this.DrawZoneStatsBoard();
            ImGui.Spacing();
            this.DrawRecentSightingsBoard();
        }

        ImGui.Spacing();
        this.DrawSightingInboxBoard(entries);
    }

    private void DrawSightingsSummary(IReadOnlyList<SightingsService.SightingDisplayEntry> entries)
    {
        var compactSummary = this.UseCompactLayout(980f);
        var height = compactSummary ? 146f : (this.configuration.CompactWindow ? 108f : 126f);
        if (!this.BeginCollapsiblePanel("iFateSightingsSummary", "Sightings overview", new Vector2(0f, height)))
        {
            return;
        }

        var totalCount = this.configuration.SightingsInbox.Count;
        var liveCount = this.configuration.SightingsInbox.Count(record => this.Sightings.FindVisibleSightingMatch(record) is not null);
        var prepCount = this.configuration.SightingsInbox.Count(record => this.Sightings.IsFreshPreparationSighting(record));
        var currentZoneCount = this.configuration.SightingsInbox.Count(record => record.TerritoryTypeRowId == this.clientState.TerritoryType);
        var priorityCount = this.configuration.SightingsInbox.Count(record => record.HasBonus || record.IsLikelyBoss || record.IsFarmPriority || this.Sightings.IsFreshPreparationSighting(record));
        var relayCount = this.configuration.SightingsInbox.Count(record => record.HasRelayIntel);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Showing {entries.Count}/{totalCount}  |  Live now {liveCount}  |  Prep alerts {prepCount}  |  Current zone {currentZoneCount}  |  Priority {priorityCount}  |  Relay-backed {relayCount}");

        if (compactSummary && ImGui.BeginTable("iFateSightingsSummaryFilters", 2, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Checkbox("Current zone only", ref this.Sightings.showOnlyCurrentZoneSightings);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Live only", ref this.Sightings.showOnlyLiveSightings);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Priority only", ref this.Sightings.showOnlyPrioritySightings);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Relay only", ref this.Sightings.showOnlyRelaySightings);
            ImGui.EndTable();
        }
        else
        {
            ImGui.Checkbox("Current zone only", ref this.Sightings.showOnlyCurrentZoneSightings);
            ImGui.SameLine();
            ImGui.Checkbox("Live only", ref this.Sightings.showOnlyLiveSightings);
            ImGui.SameLine();
            ImGui.Checkbox("Priority only", ref this.Sightings.showOnlyPrioritySightings);
            ImGui.SameLine();
            ImGui.Checkbox("Relay only", ref this.Sightings.showOnlyRelaySightings);
            ImGui.SameLine();
        }

        ImGui.BeginDisabled(totalCount == 0);
        if (ImGui.SmallButton("Clear inbox now"))
        {
            this.configuration.SightingsInbox.Clear();
            this.configuration.Save();
            this.ShowToast("Cleared the sightings inbox.", 2200, new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }
        ImGui.EndDisabled();

        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Preparation relays now surface here as imminent spawn windows. Use them to open the map early and position before the FATE flips live.");
        EndCollapsiblePanel();
    }

    private void DrawSightingInboxBoard(IReadOnlyList<SightingsService.SightingDisplayEntry> entries)
    {
        var compactInbox = this.UseCompactLayout(1080f);
        var height = this.configuration.CompactWindow ? 340f : 420f;
        if (!this.BeginCollapsiblePanel("iFateSightingsInbox", "Sightings inbox", new Vector2(0f, height)))
        {
            return;
        }

        if (!this.configuration.EnableSightingsInbox)
        {
            ImGui.TextWrapped("Sightings inbox capture is disabled in tracker controls.");
            EndCollapsiblePanel();
            return;
        }

        if (entries.Count == 0)
        {
            ImGui.TextWrapped("No sightings match the current filters yet.");
            EndCollapsiblePanel();
            return;
        }

        if (!ImGui.BeginTable("iFateSightingsInboxTable", compactInbox ? 4 : 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.ScrollY))
        {
            EndCollapsiblePanel();
            return;
        }

        ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthFixed, 78f);
        ImGui.TableSetupColumn("FATE");
        ImGui.TableSetupColumn("Intel", ImGuiTableColumnFlags.WidthFixed, compactInbox ? 280f : 260f);
        if (!compactInbox)
        {
            ImGui.TableSetupColumn("Seen", ImGuiTableColumnFlags.WidthFixed, 90f);
        }
        ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, compactInbox ? 170f : 240f);
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();

        foreach (var entry in entries)
        {
            var record = entry.Record;
            var liveMatch = entry.LiveMatch;
            ImGui.TableNextRow();
            ImGui.PushID(record.Key);

            ImGui.TableSetColumnIndex(0);
            ImGui.TextColored(entry.StatusColor, entry.StatusLabel);
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), liveMatch is null ? record.Source : "Verified live");

            ImGui.TableSetColumnIndex(1);
            ImGui.TextColored(liveMatch?.UrgencyColor ?? GetUrgencyColor(record.UrgencyLabel), record.Name);
            if (!string.IsNullOrWhiteSpace(entry.TagLine))
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), entry.TagLine);
            }

            ImGui.TableSetColumnIndex(2);
            ImGui.TextUnformatted(record.ZoneName);
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{record.Source}  |  x{Math.Max(1, record.ObservationCount)}");
            ImGui.TextColored(GetUrgencyColor(record.UrgencyLabel), $"{record.UrgencyLabel}  |  {(liveMatch?.StateLabel ?? record.StateLabel)}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), entry.SnapshotLabel);
            if (compactInbox)
            {
                var firstSeen = record.FirstSeenUtc == default ? string.Empty : $"  |  since {FormatSeenAgo(record.FirstSeenUtc)}";
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Seen {(liveMatch is null ? FormatSeenAgo(record.LastSeenUtc) : "live now")}{firstSeen}");
            }

            if (!compactInbox)
            {
                ImGui.TableSetColumnIndex(3);
                ImGui.TextUnformatted(liveMatch is null ? FormatSeenAgo(record.LastSeenUtc) : "live now");
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), record.FirstSeenUtc == default ? string.Empty : $"since {FormatSeenAgo(record.FirstSeenUtc)}");
            }

            ImGui.TableSetColumnIndex(compactInbox ? 3 : 4);
            this.DrawSightingActions(record, liveMatch, compactInbox);

            ImGui.PopID();
        }

        ImGui.EndTable();
        EndCollapsiblePanel();
    }

    private void DrawSightingActions(FateSightingRecord record, FateViewModel? liveMatch, bool compact)
    {
        if (compact)
        {
            if (ImGui.BeginTable("iFateSightingsActionsCompact", 2, ImGuiTableFlags.SizingStretchSame))
            {
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                ImGui.BeginDisabled(liveMatch is null);
                if (ImGui.SmallButton("Track"))
                {
                    this.Sightings.TrackSighting(liveMatch!);
                }
                ImGui.EndDisabled();

                ImGui.TableNextColumn();
                if (ImGui.SmallButton("Map"))
                {
                    this.Sightings.OpenSightingOnMap(record);
                }

                ImGui.TableNextColumn();
                ImGui.BeginDisabled(liveMatch is null);
                if (ImGui.SmallButton("Route"))
                {
                    this.StartRouteToFate(liveMatch!);
                }
                ImGui.EndDisabled();

                ImGui.TableNextColumn();
                if (ImGui.SmallButton("Share"))
                {
                    this.Sightings.ShareSightingToChat(record, liveMatch);
                }

                ImGui.EndTable();
            }

            return;
        }

        ImGui.BeginDisabled(liveMatch is null);
        if (ImGui.SmallButton("Track"))
        {
            this.Sightings.TrackSighting(liveMatch!);
        }
        ImGui.EndDisabled();
        ImGui.SameLine();

        if (ImGui.SmallButton("Map"))
        {
            this.Sightings.OpenSightingOnMap(record);
        }
        ImGui.SameLine();

        ImGui.BeginDisabled(liveMatch is null);
        if (ImGui.SmallButton("Route"))
        {
            this.StartRouteToFate(liveMatch!);
        }
        ImGui.EndDisabled();
        ImGui.SameLine();

        if (ImGui.SmallButton("Share"))
        {
            this.Sightings.ShareSightingToChat(record, liveMatch);
        }
    }

}
