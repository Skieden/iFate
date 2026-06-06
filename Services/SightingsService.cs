using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Plugin.Services;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using iFate.Windows;
using iFate.Content;
using Dalamud.Utility;
using Lumina.Excel.Sheets;

namespace iFate.Services;

internal sealed class SightingsService
{
    private readonly MainWindow mainWindow;

    public SightingsService(ServiceContainer services)
    {
        this.mainWindow = services.GetRequiredService<MainWindow>();
    }

    internal sealed record SightingDisplayEntry(
        FateSightingRecord Record,
        MainWindow.FateViewModel? LiveMatch,
        string StatusLabel,
        Vector4 StatusColor,
        string SnapshotLabel,
        string TagLine,
        bool IsPreparation);

    internal bool showOnlyCurrentZoneSightings;
    internal bool showOnlyLiveSightings;
    internal bool showOnlyPrioritySightings;
    internal bool showOnlyRelaySightings;

    internal List<SightingDisplayEntry> BuildSightingDisplayEntries()
    {
        var entries = new List<SightingDisplayEntry>(this.mainWindow.configuration.SightingsInbox.Count);
        foreach (var record in this.mainWindow.configuration.SightingsInbox)
        {
            if (string.IsNullOrWhiteSpace(record.Key) || string.IsNullOrWhiteSpace(record.Name))
            {
                continue;
            }

            var liveMatch = this.FindVisibleSightingMatch(record);
            var isPreparation = this.IsFreshPreparationSighting(record);
            if (this.showOnlyCurrentZoneSightings && record.TerritoryTypeRowId != this.mainWindow.clientState.TerritoryType)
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
                GetSightingStatusColor(record, liveMatch),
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

    internal void TrackSighting(MainWindow.FateViewModel liveFate)
    {
        this.mainWindow.SelectTrackedFate(liveFate, ActivityJournalOrigin.Manual, "Sightings", "Tracked FATE from sightings inbox");
        this.mainWindow.ShowToast($"Tracking {liveFate.Name} from the sightings inbox.", 2200, new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

    internal void OpenSightingOnMap(FateSightingRecord record)
    {
        this.mainWindow.RecordManualActivity("Map", "Opened sighting on map", $"{record.Name} in territory {record.TerritoryTypeRowId}.", record.Key, record.Name);
        if (!this.TryBuildStoredSightingMapLink(record, out _, out _, out var mapLink))
        {
            this.mainWindow.SetRouteActionStatus("Could not open the map for that sighting.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        this.mainWindow.gameGui.OpenMapWithMapLink(mapLink);
        this.mainWindow.SetRouteActionStatus($"Opened {record.Name} on the map.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

    internal void ShareSightingToChat(FateSightingRecord record, MainWindow.FateViewModel? liveMatch)
    {
        this.mainWindow.RecordManualActivity("Sharing", "Shared sighting to chat", liveMatch is null ? record.Source : $"{record.Source} with live aetheryte hint.", record.Key, record.Name);
        if (!this.TryBuildStoredSightingMapLink(record, out var mapId, out var mapCoordinates, out _))
        {
            this.mainWindow.SetRouteActionStatus("Could not build a map link for that sighting.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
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
            var nearest = this.mainWindow.GetNearestAetheryteHint(liveMatch);
            if (nearest is not null)
            {
                builder.AddText($" | aetheryte: {nearest.Name} ({nearest.GilCost} gil)");
            }
        }

        this.mainWindow.chatGui.Print(builder.Build(), "iFate", null);
        this.mainWindow.SetRouteActionStatus("Shared sighting to chat.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

    internal bool TryBuildMapLink(uint territoryTypeRowId, Vector3 position, out uint mapId, out Vector2 mapCoordinates, out MapLinkPayload mapLink)
    {
        mapId = 0;
        mapCoordinates = Vector2.Zero;
        mapLink = new MapLinkPayload(territoryTypeRowId, 0, 0, 0, 0f);

        var territorySheet = this.mainWindow.dataManager.GetExcelSheet<TerritoryType>();
        if (territorySheet is null)
        {
            return false;
        }

        var mapSheet = this.mainWindow.dataManager.GetExcelSheet<Map>();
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

    internal bool TryBuildStoredSightingMapLink(FateSightingRecord record, out uint mapId, out Vector2 mapCoordinates, out MapLinkPayload mapLink)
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

    internal string BuildSightingSnapshotLabel(FateSightingRecord record, MainWindow.FateViewModel? liveMatch)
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
        var timeLabel = liveMatch?.TimeRemainingLabel ?? FateDisplayHelpers.FormatTimeRemaining(record.TimeRemainingSeconds);
        var distanceLabel = liveMatch?.DistanceLabel ?? (record.LastDistance > 0f ? $"{record.LastDistance:0}y" : "distance n/a");
        return $"{progressLabel}  |  {timeLabel}  |  {distanceLabel}";
    }

    internal string BuildSightingTagLine(FateSightingRecord record)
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

    internal string GetSightingStatusLabel(FateSightingRecord record, MainWindow.FateViewModel? liveMatch)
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

    internal MainWindow.FateViewModel? FindVisibleSightingMatch(FateSightingRecord record)
        => this.mainWindow.visibleFates.FirstOrDefault(fate =>
            string.Equals(fate.Key, record.Key, StringComparison.Ordinal)
            || (fate.TerritoryTypeRowId == record.TerritoryTypeRowId
                && string.Equals(fate.Name, record.Name, StringComparison.OrdinalIgnoreCase)));

    internal static Vector4 GetSightingStatusColor(FateSightingRecord record, MainWindow.FateViewModel? liveMatch)
    {
        if (liveMatch is not null)
        {
            return new Vector4(0.44f, 0.86f, 0.58f, 1f);
        }

        return IsPreparationState(record.StateLabel)
            ? new Vector4(0.95f, 0.82f, 0.42f, 1f)
            : new Vector4(0.68f, 0.68f, 0.74f, 1f);
    }

    internal static string GetSightingSourceLabel(bool hasLocalObservation, bool hasRelayIntel)
        => (hasLocalObservation, hasRelayIntel) switch
        {
            (true, true) => "Local + relay",
            (true, false) => "Local observation",
            (false, true) => "Relay intel",
            _ => "Stored sighting",
        };

    internal static string BuildRelaySightingKey(uint territoryTypeRowId, string fateName)
        => $"relay:{territoryTypeRowId}:{FateDisplayHelpers.NormalizeLookupText(fateName)}";

    internal static bool IsPreparationState(string? stateLabel)
        => !string.IsNullOrWhiteSpace(stateLabel)
            && (stateLabel.Contains("prep", StringComparison.OrdinalIgnoreCase)
                || stateLabel.Contains("waiting", StringComparison.OrdinalIgnoreCase)
                || stateLabel.Contains("forming", StringComparison.OrdinalIgnoreCase));

    internal void UpdateSightingsInbox(List<MainWindow.FateViewModel> allFates)
    {
        if (!this.mainWindow.configuration.EnableSightingsInbox || allFates.Count == 0)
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
                var newRecordHasMap = this.mainWindow.TryBuildMapLink(fate, out var newRecordMapId, out var newRecordMapCoordinates, out _);
                this.mainWindow.configuration.SightingsInbox.Add(new FateSightingRecord
                {
                    Key = fate.Key,
                    TerritoryTypeRowId = fate.TerritoryTypeRowId,
                    MapId = newRecordHasMap ? newRecordMapId : 0,
                    Name = fate.Name,
                    ZoneName = fate.ZoneName,
                    Source = this.mainWindow.GetSightingSourceLabel(hasLocalObservation: true, hasRelayIntel: false),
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

            var hasMap = this.mainWindow.TryBuildMapLink(fate, out var mapId, out var mapCoordinates, out _);

            record.Key = fate.Key;
            record.TerritoryTypeRowId = fate.TerritoryTypeRowId;
            record.MapId = hasMap ? mapId : record.MapId;
            record.Name = fate.Name;
            record.ZoneName = fate.ZoneName;
            record.Source = this.mainWindow.GetSightingSourceLabel(hasLocalObservation: true, hasRelayIntel: record.HasRelayIntel);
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

    internal FateSightingRecord? FindSightingRecord(string? key, uint territoryTypeRowId, string name)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            var byKey = this.mainWindow.configuration.SightingsInbox.FirstOrDefault(entry => string.Equals(entry.Key, key, StringComparison.Ordinal));
            if (byKey is not null)
            {
                return byKey;
            }
        }

        return this.mainWindow.configuration.SightingsInbox.FirstOrDefault(entry => entry.TerritoryTypeRowId == territoryTypeRowId
            && string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    internal void UpsertRelaySighting(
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
        if (!this.mainWindow.configuration.EnableSightingsInbox || territoryTypeRowId == 0 || string.IsNullOrWhiteSpace(fateName))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var changed = false;
        var record = this.FindSightingRecord(null, territoryTypeRowId, fateName);
        if (record is null)
        {
            var relayUrgencyLabel = this.BuildRelayUrgencyLabel(territoryTypeRowId, progressPercent, timeRemainingSeconds, FateDisplayHelpers.IsLikelyBossFate(fateName), stateLabel);
            var newRecord = new FateSightingRecord
            {
                Key = this.mainWindow.BuildRelaySightingKey(territoryTypeRowId, fateName),
                TerritoryTypeRowId = territoryTypeRowId,
                MapId = mapId,
                Name = fateName,
                ZoneName = zoneName,
                Source = this.mainWindow.GetSightingSourceLabel(hasLocalObservation: false, hasRelayIntel: true),
                DetailLabel = detailLabel,
                UrgencyLabel = relayUrgencyLabel,
                StateLabel = stateLabel,
                HasLocalObservation = false,
                HasRelayIntel = true,
                HasBonus = false,
                IsLikelyBoss = FateDisplayHelpers.IsLikelyBossFate(fateName),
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
            this.mainWindow.configuration.SightingsInbox.Add(newRecord);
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
            record.Source = this.mainWindow.GetSightingSourceLabel(hasLocalObservation: record.HasLocalObservation, hasRelayIntel: true);
            record.DetailLabel = detailLabel;
            record.UrgencyLabel = this.BuildRelayUrgencyLabel(territoryTypeRowId, nextProgress, nextTimeRemaining, record.IsLikelyBoss || FateDisplayHelpers.IsLikelyBossFate(fateName), stateLabel);
            record.StateLabel = stateLabel;
            record.HasRelayIntel = true;
            record.IsLikelyBoss = record.IsLikelyBoss || FateDisplayHelpers.IsLikelyBossFate(fateName);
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
        if (changed && this.mainWindow.configuration.EnableSightingsTelemetry && this.mainWindow.sightingsTelemetryService is { } svc)
        {
            var payload = new SightingsTelemetryService.SightingPayload
            {
                ClientId = this.mainWindow.configuration.PresenceTelemetryInstallationId,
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
                this.mainWindow.pluginLog.Warning(ex, "Failed to enqueue sighting payload: {Message}", ex.Message);
            }
        }

    }

    internal void TrimAndPersistSightingsInbox(DateTime now, ref bool changed)
    {
        var cutoff = now.AddHours(-6);
        var beforeTrim = this.mainWindow.configuration.SightingsInbox.Count;
        this.mainWindow.configuration.SightingsInbox = this.mainWindow.configuration.SightingsInbox
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Key) && entry.LastSeenUtc >= cutoff)
            .OrderByDescending(entry => entry.LastSeenUtc)
            .Take(Math.Clamp(this.mainWindow.configuration.SightingsInboxLimit, 12, 72))
            .ToList();

        if (this.mainWindow.configuration.SightingsInbox.Count != beforeTrim)
        {
            changed = true;
        }

        if (changed && (now - this.mainWindow.lastHistoryPersistUtc).TotalSeconds >= 15)
        {
            this.mainWindow.configuration.Save();
            this.mainWindow.lastHistoryPersistUtc = now;
        }
    }

    internal string BuildRelayUrgencyLabel(uint territoryTypeRowId, float progressPercent, long timeRemainingSeconds, bool isLikelyBoss, string stateLabel)
    {
        if (IsPreparationState(stateLabel))
        {
            return territoryTypeRowId == this.mainWindow.clientState.TerritoryType || isLikelyBoss
                ? "Hot"
                : "Active";
        }

        var effectiveTimeRemaining = timeRemainingSeconds > 0 ? timeRemainingSeconds : 600;
        var effectiveProgress = progressPercent > 0f ? progressPercent : 25f;
        var distanceHint = territoryTypeRowId == this.mainWindow.clientState.TerritoryType ? 900f : 2200f;
        var farmPriority = FateDisplayHelpers.IsFarmPriority(false, distanceHint, effectiveProgress, effectiveTimeRemaining, isLikelyBoss);
        var priorityScore = FateDisplayHelpers.ComputePriorityScore(
            hasBonus: false,
            distanceHint,
            effectiveProgress,
            effectiveTimeRemaining,
            isLikelyBoss,
            farmPriority,
            this.mainWindow.configuration.PreferFarmPrioritySorting,
            this.mainWindow.configuration.EnablePartyAwareRouting,
            this.mainWindow.GetPartySize());
        return FateDisplayHelpers.GetUrgencyLabel(priorityScore, effectiveTimeRemaining, effectiveProgress, hasBonus: false);
    }

    internal bool BuildRelayFarmPriority(float progressPercent, long timeRemainingSeconds, string fateName)
    {
        var effectiveTimeRemaining = timeRemainingSeconds > 0 ? timeRemainingSeconds : 600;
        var effectiveProgress = progressPercent > 0f ? progressPercent : 25f;
        return FateDisplayHelpers.IsFarmPriority(false, 900f, effectiveProgress, effectiveTimeRemaining, FateDisplayHelpers.IsLikelyBossFate(fateName));
    }

    internal bool IsFreshPreparationSighting(FateSightingRecord record)
    {
        if (!IsPreparationState(record.StateLabel))
        {
            return false;
        }

        var seenUtc = record.LastSeenUtc == default ? DateTime.MinValue : record.LastSeenUtc;
        return DateTime.UtcNow - seenUtc <= MainWindow.PreparationSignalWindow;
    }

    internal void MaybeShowPreparationAlert(FateSightingRecord record)
    {
        if (!this.mainWindow.configuration.EnablePreparationAlerts || !record.HasRelayIntel || !this.IsFreshPreparationSighting(record))
        {
            return;
        }

        var alertKey = string.IsNullOrWhiteSpace(record.Key)
            ? this.mainWindow.BuildRelaySightingKey(record.TerritoryTypeRowId, record.Name)
            : record.Key;
        if (this.mainWindow.preparationAlertShownUtc.TryGetValue(alertKey, out var previousAlertUtc)
            && DateTime.UtcNow - previousAlertUtc < MainWindow.PreparationAlertCooldown)
        {
            return;
        }

        this.mainWindow.preparationAlertShownUtc[alertKey] = DateTime.UtcNow;
        var zoneLabel = record.TerritoryTypeRowId == this.mainWindow.clientState.TerritoryType
            ? "your current zone"
            : record.ZoneName;
        this.mainWindow.ShowToast($"Prep alert: {record.Name} is forming in {zoneLabel}. Move before it goes live.", 4200, new Vector4(0.95f, 0.82f, 0.42f, 1f));
    }

}
