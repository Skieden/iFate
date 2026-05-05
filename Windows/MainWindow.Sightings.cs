using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using iFate.Services;
using Dalamud.Utility;
using iFate.Content;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private bool showOnlyCurrentZoneSightings;
    private bool showOnlyLiveSightings;
    private bool showOnlyPrioritySightings;
    private bool showOnlyRelaySightings;

    private void DrawSightingsTab()
    {
        var entries = this.BuildSightingDisplayEntries();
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

    private List<SightingDisplayEntry> BuildSightingDisplayEntries()
    {
        var entries = new List<SightingDisplayEntry>(this.configuration.SightingsInbox.Count);
        foreach (var record in this.configuration.SightingsInbox)
        {
            if (string.IsNullOrWhiteSpace(record.Key) || string.IsNullOrWhiteSpace(record.Name))
            {
                continue;
            }

            var liveMatch = this.FindVisibleSightingMatch(record);
            var isPreparation = this.IsFreshPreparationSighting(record);
            if (this.showOnlyCurrentZoneSightings && record.TerritoryTypeRowId != this.clientState.TerritoryType)
            {
                continue;
            }

            if (this.showOnlyLiveSightings && liveMatch is null)
            {
                continue;
            }

            if (this.showOnlyPrioritySightings && !record.HasBonus && !record.IsLikelyBoss && !record.IsFarmPriority && !isPreparation)
            {
                continue;
            }

            if (this.showOnlyRelaySightings && !record.HasRelayIntel)
            {
                continue;
            }

            entries.Add(new SightingDisplayEntry(
                record,
                liveMatch,
                this.GetSightingStatusLabel(record, liveMatch),
                this.GetSightingStatusColor(record, liveMatch),
                this.BuildSightingSnapshotLabel(record, liveMatch),
                this.BuildSightingTagLine(record),
                isPreparation));
        }

        entries.Sort(static (left, right) =>
        {
            var liveComparison = (right.LiveMatch is not null).CompareTo(left.LiveMatch is not null);
            if (liveComparison != 0)
            {
                return liveComparison;
            }

            var preparationComparison = right.IsPreparation.CompareTo(left.IsPreparation);
            if (preparationComparison != 0)
            {
                return preparationComparison;
            }

            var bonusComparison = right.Record.HasBonus.CompareTo(left.Record.HasBonus);
            if (bonusComparison != 0)
            {
                return bonusComparison;
            }

            var bossComparison = right.Record.IsLikelyBoss.CompareTo(left.Record.IsLikelyBoss);
            if (bossComparison != 0)
            {
                return bossComparison;
            }

            var farmComparison = right.Record.IsFarmPriority.CompareTo(left.Record.IsFarmPriority);
            if (farmComparison != 0)
            {
                return farmComparison;
            }

            var seenComparison = right.Record.LastSeenUtc.CompareTo(left.Record.LastSeenUtc);
            if (seenComparison != 0)
            {
                return seenComparison;
            }

            return string.Compare(left.Record.Name, right.Record.Name, StringComparison.OrdinalIgnoreCase);
        });

        return entries;
    }

    private void DrawSightingsSummary(IReadOnlyList<SightingDisplayEntry> entries)
    {
        var compactSummary = this.UseCompactLayout(980f);
        var height = compactSummary ? 146f : (this.configuration.CompactWindow ? 108f : 126f);
        if (!this.BeginCollapsiblePanel("iFateSightingsSummary", "Sightings overview", new Vector2(0f, height)))
        {
            return;
        }

        var totalCount = this.configuration.SightingsInbox.Count;
        var liveCount = this.configuration.SightingsInbox.Count(record => this.FindVisibleSightingMatch(record) is not null);
        var prepCount = this.configuration.SightingsInbox.Count(record => this.IsFreshPreparationSighting(record));
        var currentZoneCount = this.configuration.SightingsInbox.Count(record => record.TerritoryTypeRowId == this.clientState.TerritoryType);
        var priorityCount = this.configuration.SightingsInbox.Count(record => record.HasBonus || record.IsLikelyBoss || record.IsFarmPriority || this.IsFreshPreparationSighting(record));
        var relayCount = this.configuration.SightingsInbox.Count(record => record.HasRelayIntel);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Showing {entries.Count}/{totalCount}  |  Live now {liveCount}  |  Prep alerts {prepCount}  |  Current zone {currentZoneCount}  |  Priority {priorityCount}  |  Relay-backed {relayCount}");

        if (compactSummary && ImGui.BeginTable("iFateSightingsSummaryFilters", 2, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Checkbox("Current zone only", ref this.showOnlyCurrentZoneSightings);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Live only", ref this.showOnlyLiveSightings);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Priority only", ref this.showOnlyPrioritySightings);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Relay only", ref this.showOnlyRelaySightings);
            ImGui.EndTable();
        }
        else
        {
            ImGui.Checkbox("Current zone only", ref this.showOnlyCurrentZoneSightings);
            ImGui.SameLine();
            ImGui.Checkbox("Live only", ref this.showOnlyLiveSightings);
            ImGui.SameLine();
            ImGui.Checkbox("Priority only", ref this.showOnlyPrioritySightings);
            ImGui.SameLine();
            ImGui.Checkbox("Relay only", ref this.showOnlyRelaySightings);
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

    private void DrawSightingInboxBoard(IReadOnlyList<SightingDisplayEntry> entries)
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
                    this.TrackSighting(liveMatch!);
                }
                ImGui.EndDisabled();

                ImGui.TableNextColumn();
                if (ImGui.SmallButton("Map"))
                {
                    this.OpenSightingOnMap(record);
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
                    this.ShareSightingToChat(record, liveMatch);
                }

                ImGui.EndTable();
            }

            return;
        }

        ImGui.BeginDisabled(liveMatch is null);
        if (ImGui.SmallButton("Track"))
        {
            this.TrackSighting(liveMatch!);
        }
        ImGui.EndDisabled();
        ImGui.SameLine();

        if (ImGui.SmallButton("Map"))
        {
            this.OpenSightingOnMap(record);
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
            this.ShareSightingToChat(record, liveMatch);
        }
    }

    private FateViewModel? FindVisibleSightingMatch(FateSightingRecord record)
    {
        foreach (var fate in this.visibleFates)
        {
            if (fate.Key == record.Key)
            {
                return fate;
            }
        }

        foreach (var fate in this.visibleFates)
        {
            if (fate.TerritoryTypeRowId == record.TerritoryTypeRowId
                && string.Equals(fate.Name, record.Name, StringComparison.OrdinalIgnoreCase))
            {
                return fate;
            }
        }

        return null;
    }

    private void TrackSighting(FateViewModel liveFate)
    {
        this.SelectTrackedFate(liveFate, ActivityJournalOrigin.Manual, "Sightings", "Tracked FATE from sightings inbox");
        this.ShowToast($"Tracking {liveFate.Name} from the sightings inbox.", 2200, new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

    private void OpenSightingOnMap(FateSightingRecord record)
    {
        this.RecordManualActivity("Map", "Opened sighting on map", $"{record.Name} in territory {record.TerritoryTypeRowId}.", record.Key, record.Name);
        if (!this.TryBuildStoredSightingMapLink(record, out _, out _, out var mapLink))
        {
            this.SetRouteActionStatus("Could not open the map for that sighting.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        this.gameGui.OpenMapWithMapLink(mapLink);
        this.SetRouteActionStatus($"Opened {record.Name} on the map.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

    private void ShareSightingToChat(FateSightingRecord record, FateViewModel? liveMatch)
    {
        this.RecordManualActivity("Sharing", "Shared sighting to chat", liveMatch is null ? record.Source : $"{record.Source} with live aetheryte hint.", record.Key, record.Name);
        if (!this.TryBuildStoredSightingMapLink(record, out var mapId, out var mapCoordinates, out _))
        {
            this.SetRouteActionStatus("Could not build a map link for that sighting.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        var builder = new SeStringBuilder()
            .AddText($"iFate sighting: {record.Name} ")
            .AddMapLink(record.TerritoryTypeRowId, mapId, mapCoordinates.X, mapCoordinates.Y, 0f)
            .AddText($" | {record.Source}");

        if (!string.IsNullOrWhiteSpace(record.DetailLabel))
        {
            builder.AddText($" | {record.DetailLabel}");
        }

        if (liveMatch is not null)
        {
            var nearest = this.GetNearestAetheryteHint(liveMatch);
            if (nearest is not null)
            {
                builder.AddText($" | aetheryte: {nearest.Name} ({nearest.GilCost} gil)");
            }
        }

        this.chatGui.Print(builder.Build(), "iFate", null);
        this.SetRouteActionStatus("Shared sighting to chat.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

    private bool TryBuildMapLink(uint territoryTypeRowId, Vector3 position, out uint mapId, out Vector2 mapCoordinates, out MapLinkPayload mapLink)
    {
        mapId = 0;
        mapCoordinates = Vector2.Zero;
        mapLink = new MapLinkPayload(territoryTypeRowId, 0, 0, 0, 0f);

        var territorySheet = this.dataManager.GetExcelSheet<TerritoryType>();
        if (territorySheet is null)
        {
            return false;
        }

        var mapSheet = this.dataManager.GetExcelSheet<Map>();
        if (mapSheet is null)
        {
            return false;
        }

        var territory = territorySheet.GetRow(territoryTypeRowId);
        if (territory.RowId != territoryTypeRowId || territory.Map.RowId == 0)
        {
            return false;
        }

        var map = mapSheet.GetRow(territory.Map.RowId);
        if (map.RowId != territory.Map.RowId)
        {
            return false;
        }

        mapId = map.RowId;
        mapCoordinates = MapUtil.WorldToMap(new Vector2(position.X, position.Z), map);
        mapLink = new MapLinkPayload(territoryTypeRowId, mapId, mapCoordinates.X, mapCoordinates.Y, 0f);
        return true;
    }

    private bool TryBuildStoredSightingMapLink(FateSightingRecord record, out uint mapId, out Vector2 mapCoordinates, out MapLinkPayload mapLink)
    {
        if (record.TerritoryTypeRowId != 0
            && record.MapId != 0
            && record.MapX > 0f
            && record.MapY > 0f)
        {
            mapId = record.MapId;
            mapCoordinates = new Vector2(record.MapX, record.MapY);
            mapLink = new MapLinkPayload(record.TerritoryTypeRowId, mapId, mapCoordinates.X, mapCoordinates.Y, 0f);
            return true;
        }

        var position = new Vector3(record.PositionX, 0f, record.PositionZ);
        return this.TryBuildMapLink(record.TerritoryTypeRowId, position, out mapId, out mapCoordinates, out mapLink);
    }

    private string BuildSightingSnapshotLabel(FateSightingRecord record, FateViewModel? liveMatch)
    {
        if (liveMatch is null && this.IsFreshPreparationSighting(record))
        {
            var detail = !string.IsNullOrWhiteSpace(record.DetailLabel)
                ? record.DetailLabel
                : "Preparation relay";
            return $"{detail}  |  spawn likely soon";
        }

        if (liveMatch is null && !string.IsNullOrWhiteSpace(record.DetailLabel))
        {
            return record.DetailLabel;
        }

        var progressLabel = liveMatch?.ProgressLabel ?? $"{Math.Clamp(record.ProgressPercent, 0f, 100f):0}%";
        var timeLabel = liveMatch?.TimeRemainingLabel ?? FormatTimeRemaining(record.TimeRemainingSeconds);
        var distanceLabel = liveMatch?.DistanceLabel ?? (record.LastDistance > 0f ? $"{record.LastDistance:0}y" : "distance n/a");
        return $"{progressLabel}  |  {timeLabel}  |  {distanceLabel}";
    }

    private string BuildSightingTagLine(FateSightingRecord record)
    {
        var tags = new List<string>(4);
        if (this.IsFreshPreparationSighting(record))
        {
            tags.Add("Spawn soon");
        }

        if (record.HasRelayIntel)
        {
            tags.Add("Relay");
        }

        if (record.HasBonus)
        {
            tags.Add("Bonus");
        }

        if (record.IsLikelyBoss)
        {
            tags.Add("Likely boss");
        }

        if (record.IsFarmPriority)
        {
            tags.Add("Farm priority");
        }

        return string.Join("  |  ", tags);
    }

    private string GetSightingStatusLabel(FateSightingRecord record, FateViewModel? liveMatch)
    {
        if (liveMatch is not null)
        {
            return "Live";
        }

        if (this.IsFreshPreparationSighting(record))
        {
            return "Prep";
        }

        var age = DateTime.UtcNow - record.LastSeenUtc;
        if (age.TotalMinutes < 10)
        {
            return "Recent";
        }

        if (age.TotalHours < 1)
        {
            return "Cooling";
        }

        return "Stale";
    }

    private Vector4 GetSightingStatusColor(FateSightingRecord record, FateViewModel? liveMatch)
    {
        if (liveMatch is not null)
        {
            return new Vector4(0.44f, 0.86f, 0.58f, 1f);
        }

        if (this.IsFreshPreparationSighting(record))
        {
            return new Vector4(0.95f, 0.82f, 0.42f, 1f);
        }

        var age = DateTime.UtcNow - record.LastSeenUtc;
        if (age.TotalMinutes < 10)
        {
            return record.HasBonus || record.IsLikelyBoss
                ? new Vector4(0.95f, 0.78f, 0.34f, 1f)
                : new Vector4(0.68f, 0.80f, 0.95f, 1f);
        }

        if (age.TotalHours < 1)
        {
            return new Vector4(0.68f, 0.68f, 0.74f, 1f);
        }

        return new Vector4(0.54f, 0.54f, 0.60f, 1f);
    }

    private void UpdateSightingsInbox(List<FateViewModel> allFates)
    {
        if (!this.configuration.EnableSightingsInbox || allFates.Count == 0)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var changed = false;
        foreach (var fate in allFates)
        {
            var record = this.FindSightingRecord(fate.Key, fate.TerritoryTypeRowId, fate.Name);
            if (record is null)
            {
                var newRecordHasMap = this.TryBuildMapLink(fate, out var newRecordMapId, out var newRecordMapCoordinates, out _);
                this.configuration.SightingsInbox.Add(new FateSightingRecord
                {
                    Key = fate.Key,
                    TerritoryTypeRowId = fate.TerritoryTypeRowId,
                    MapId = newRecordHasMap ? newRecordMapId : 0,
                    Name = fate.Name,
                    ZoneName = fate.ZoneName,
                    Source = GetSightingSourceLabel(hasLocalObservation: true, hasRelayIntel: false),
                    DetailLabel = string.Empty,
                    UrgencyLabel = fate.UrgencyLabel,
                    StateLabel = fate.StateLabel,
                    HasLocalObservation = true,
                    HasBonus = fate.HasBonus,
                    IsLikelyBoss = fate.IsLikelyBoss,
                    IsFarmPriority = fate.IsFarmPriority,
                    LastDistance = fate.Distance,
                    MapX = newRecordHasMap ? newRecordMapCoordinates.X : 0f,
                    MapY = newRecordHasMap ? newRecordMapCoordinates.Y : 0f,
                    PositionX = fate.Position.X,
                    PositionZ = fate.Position.Z,
                    ProgressPercent = fate.ProgressPercent,
                    TimeRemainingSeconds = fate.TimeRemainingSeconds,
                    ObservationCount = 1,
                    FirstSeenUtc = now,
                    LastSeenUtc = now,
                });
                changed = true;
                continue;
            }

            var shouldRefresh = (now - record.LastSeenUtc).TotalSeconds >= 30
                || !string.Equals(record.UrgencyLabel, fate.UrgencyLabel, StringComparison.Ordinal)
                || !string.Equals(record.StateLabel, fate.StateLabel, StringComparison.Ordinal)
                || Math.Abs(record.ProgressPercent - fate.ProgressPercent) >= 10f
                || Math.Abs(record.TimeRemainingSeconds - fate.TimeRemainingSeconds) >= 30;
            if (!shouldRefresh)
            {
                continue;
            }

            var hasMap = this.TryBuildMapLink(fate, out var mapId, out var mapCoordinates, out _);

            record.Key = fate.Key;
            record.TerritoryTypeRowId = fate.TerritoryTypeRowId;
            record.MapId = hasMap ? mapId : record.MapId;
            record.Name = fate.Name;
            record.ZoneName = fate.ZoneName;
            record.Source = GetSightingSourceLabel(hasLocalObservation: true, hasRelayIntel: record.HasRelayIntel);
            record.UrgencyLabel = fate.UrgencyLabel;
            record.StateLabel = fate.StateLabel;
            record.HasLocalObservation = true;
            record.HasBonus = fate.HasBonus;
            record.IsLikelyBoss = fate.IsLikelyBoss;
            record.IsFarmPriority = fate.IsFarmPriority;
            record.LastDistance = fate.Distance;
            record.MapX = hasMap ? mapCoordinates.X : record.MapX;
            record.MapY = hasMap ? mapCoordinates.Y : record.MapY;
            record.PositionX = fate.Position.X;
            record.PositionZ = fate.Position.Z;
            record.ProgressPercent = fate.ProgressPercent;
            record.TimeRemainingSeconds = fate.TimeRemainingSeconds;
            record.ObservationCount = Math.Max(1, record.ObservationCount + 1);
            if (record.FirstSeenUtc == default)
            {
                record.FirstSeenUtc = now;
            }

            record.LastSeenUtc = now;
            changed = true;
        }

        this.TrimAndPersistSightingsInbox(now, ref changed);
    }

    private FateSightingRecord? FindSightingRecord(string? key, uint territoryTypeRowId, string name)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            var byKey = this.configuration.SightingsInbox.FirstOrDefault(entry => string.Equals(entry.Key, key, StringComparison.Ordinal));
            if (byKey is not null)
            {
                return byKey;
            }
        }

        return this.configuration.SightingsInbox.FirstOrDefault(entry => entry.TerritoryTypeRowId == territoryTypeRowId
            && string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private void UpsertRelaySighting(
        string fateName,
        uint territoryTypeRowId,
        string zoneName,
        uint mapId,
        float mapX,
        float mapY,
        string detailLabel,
        string stateLabel,
        float progressPercent,
        long timeRemainingSeconds)
    {
        if (!this.configuration.EnableSightingsInbox || territoryTypeRowId == 0 || string.IsNullOrWhiteSpace(fateName))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var changed = false;
        var record = this.FindSightingRecord(null, territoryTypeRowId, fateName);
        if (record is null)
        {
            var relayUrgencyLabel = this.BuildRelayUrgencyLabel(territoryTypeRowId, progressPercent, timeRemainingSeconds, IsLikelyBossFate(fateName), stateLabel);
            var newRecord = new FateSightingRecord
            {
                Key = BuildRelaySightingKey(territoryTypeRowId, fateName),
                TerritoryTypeRowId = territoryTypeRowId,
                MapId = mapId,
                Name = fateName,
                ZoneName = zoneName,
                Source = GetSightingSourceLabel(hasLocalObservation: false, hasRelayIntel: true),
                DetailLabel = detailLabel,
                UrgencyLabel = relayUrgencyLabel,
                StateLabel = stateLabel,
                HasLocalObservation = false,
                HasRelayIntel = true,
                HasBonus = false,
                IsLikelyBoss = IsLikelyBossFate(fateName),
                IsFarmPriority = this.BuildRelayFarmPriority(progressPercent, timeRemainingSeconds, fateName),
                LastDistance = 0f,
                MapX = mapX,
                MapY = mapY,
                ProgressPercent = progressPercent,
                TimeRemainingSeconds = timeRemainingSeconds,
                ObservationCount = 1,
                FirstSeenUtc = now,
                LastSeenUtc = now,
            };
            this.configuration.SightingsInbox.Add(newRecord);
            record = newRecord;
            if (this.IsFreshPreparationSighting(newRecord))
            {
                this.MaybeShowPreparationAlert(newRecord);
            }

            changed = true;
        }
        else
        {
            var nextProgress = progressPercent > 0f ? progressPercent : record.ProgressPercent;
            var nextTimeRemaining = timeRemainingSeconds > 0 ? timeRemainingSeconds : record.TimeRemainingSeconds;
            var shouldRefresh = (now - record.LastSeenUtc).TotalSeconds >= 20
                || !string.Equals(record.DetailLabel, detailLabel, StringComparison.Ordinal)
                || !string.Equals(record.StateLabel, stateLabel, StringComparison.Ordinal)
                || Math.Abs(record.ProgressPercent - nextProgress) >= 5f
                || Math.Abs(record.TimeRemainingSeconds - nextTimeRemaining) >= 20;
            if (!shouldRefresh)
            {
                return;
            }

            record.TerritoryTypeRowId = territoryTypeRowId;
            record.MapId = mapId != 0 ? mapId : record.MapId;
            record.Name = fateName;
            record.ZoneName = zoneName;
            record.Source = GetSightingSourceLabel(hasLocalObservation: record.HasLocalObservation, hasRelayIntel: true);
            record.DetailLabel = detailLabel;
            record.UrgencyLabel = this.BuildRelayUrgencyLabel(territoryTypeRowId, nextProgress, nextTimeRemaining, record.IsLikelyBoss || IsLikelyBossFate(fateName), stateLabel);
            record.StateLabel = stateLabel;
            record.HasRelayIntel = true;
            record.IsLikelyBoss = record.IsLikelyBoss || IsLikelyBossFate(fateName);
            record.IsFarmPriority = record.IsFarmPriority || this.BuildRelayFarmPriority(nextProgress, nextTimeRemaining, fateName);
            record.MapX = mapX > 0f ? mapX : record.MapX;
            record.MapY = mapY > 0f ? mapY : record.MapY;
            record.ProgressPercent = nextProgress;
            record.TimeRemainingSeconds = nextTimeRemaining;
            record.ObservationCount = Math.Max(1, record.ObservationCount + 1);
            if (record.FirstSeenUtc == default)
            {
                record.FirstSeenUtc = now;
            }

            record.LastSeenUtc = now;
            if (this.IsFreshPreparationSighting(record))
            {
                this.MaybeShowPreparationAlert(record);
            }

            changed = true;
        }

        this.TrimAndPersistSightingsInbox(now, ref changed);

        // Publish relay sighting to collector (queued, batched, background flush)
        if (changed && this.configuration.EnableSightingsTelemetry && this.sightingsTelemetryService is { } svc)
        {
            var payload = new SightingsTelemetryService.SightingPayload
            {
                ClientId = this.configuration.PresenceTelemetryInstallationId,
                TimestampUtc = now,
                Source = record.Source,
                Sender = string.Empty,
                FateName = fateName,
                FateKey = record.Key,
                TerritoryTypeRowId = territoryTypeRowId,
                ZoneName = zoneName,
                MapId = mapId,
                MapX = mapX,
                MapY = mapY,
                DetailLabel = detailLabel,
                StateLabel = stateLabel,
                ProgressPercent = progressPercent,
                TimeRemainingSeconds = timeRemainingSeconds,
            };

            try
            {
                svc.EnqueueSighting(payload);
            }
            catch (Exception ex)
            {
                this.pluginLog.Warning(ex, "Failed to enqueue sighting payload: {Message}", ex.Message);
            }
        }

    }

    private void TrimAndPersistSightingsInbox(DateTime now, ref bool changed)
    {
        var cutoff = now.AddHours(-6);
        var beforeTrim = this.configuration.SightingsInbox.Count;
        this.configuration.SightingsInbox = this.configuration.SightingsInbox
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Key) && entry.LastSeenUtc >= cutoff)
            .OrderByDescending(entry => entry.LastSeenUtc)
            .Take(Math.Clamp(this.configuration.SightingsInboxLimit, 12, 72))
            .ToList();

        if (this.configuration.SightingsInbox.Count != beforeTrim)
        {
            changed = true;
        }

        if (changed && (now - this.lastHistoryPersistUtc).TotalSeconds >= 15)
        {
            this.configuration.Save();
            this.lastHistoryPersistUtc = now;
        }
    }

    private string BuildRelayUrgencyLabel(uint territoryTypeRowId, float progressPercent, long timeRemainingSeconds, bool isLikelyBoss, string stateLabel)
    {
        if (IsPreparationState(stateLabel))
        {
            return territoryTypeRowId == this.clientState.TerritoryType || isLikelyBoss
                ? "Hot"
                : "Active";
        }

        var effectiveTimeRemaining = timeRemainingSeconds > 0 ? timeRemainingSeconds : 600;
        var effectiveProgress = progressPercent > 0f ? progressPercent : 25f;
        var distanceHint = territoryTypeRowId == this.clientState.TerritoryType ? 900f : 2200f;
        var farmPriority = IsFarmPriority(false, distanceHint, effectiveProgress, effectiveTimeRemaining, isLikelyBoss);
        var priorityScore = ComputePriorityScore(
            hasBonus: false,
            distanceHint,
            effectiveProgress,
            effectiveTimeRemaining,
            isLikelyBoss,
            farmPriority,
            this.configuration.PreferFarmPrioritySorting,
            this.configuration.EnablePartyAwareRouting,
            this.GetPartySize());
        return GetUrgencyLabel(priorityScore, effectiveTimeRemaining, effectiveProgress, hasBonus: false);
    }

    private bool BuildRelayFarmPriority(float progressPercent, long timeRemainingSeconds, string fateName)
    {
        var effectiveTimeRemaining = timeRemainingSeconds > 0 ? timeRemainingSeconds : 600;
        var effectiveProgress = progressPercent > 0f ? progressPercent : 25f;
        return IsFarmPriority(false, 900f, effectiveProgress, effectiveTimeRemaining, IsLikelyBossFate(fateName));
    }

    private static bool IsPreparationState(string? stateLabel)
        => string.Equals(stateLabel?.Trim(), "Preparation", StringComparison.OrdinalIgnoreCase);

    private bool IsFreshPreparationSighting(FateSightingRecord record)
    {
        if (!IsPreparationState(record.StateLabel))
        {
            return false;
        }

        var seenUtc = record.LastSeenUtc == default ? DateTime.MinValue : record.LastSeenUtc;
        return DateTime.UtcNow - seenUtc <= PreparationSignalWindow;
    }

    private void MaybeShowPreparationAlert(FateSightingRecord record)
    {
        if (!this.configuration.EnablePreparationAlerts || !record.HasRelayIntel || !this.IsFreshPreparationSighting(record))
        {
            return;
        }

        var alertKey = string.IsNullOrWhiteSpace(record.Key)
            ? BuildRelaySightingKey(record.TerritoryTypeRowId, record.Name)
            : record.Key;
        if (this.preparationAlertShownUtc.TryGetValue(alertKey, out var previousAlertUtc)
            && DateTime.UtcNow - previousAlertUtc < PreparationAlertCooldown)
        {
            return;
        }

        this.preparationAlertShownUtc[alertKey] = DateTime.UtcNow;
        var zoneLabel = record.TerritoryTypeRowId == this.clientState.TerritoryType
            ? "your current zone"
            : record.ZoneName;
        this.ShowToast($"Prep alert: {record.Name} is forming in {zoneLabel}. Move before it goes live.", 4200, new Vector4(0.95f, 0.82f, 0.42f, 1f));
    }

    private static string GetSightingSourceLabel(bool hasLocalObservation, bool hasRelayIntel)
        => (hasLocalObservation, hasRelayIntel) switch
        {
            (true, true) => "Local + Sonar relay",
            (false, true) => "Sonar relay",
            _ => "Local tracker",
        };

    private static string BuildRelaySightingKey(uint territoryTypeRowId, string fateName)
        => $"relay:{territoryTypeRowId}:{FateContentCatalog.Normalize(fateName)}";

    private sealed record SightingDisplayEntry(
        FateSightingRecord Record,
        FateViewModel? LiveMatch,
        string StatusLabel,
        Vector4 StatusColor,
        string SnapshotLabel,
        string TagLine,
        bool IsPreparation);
}