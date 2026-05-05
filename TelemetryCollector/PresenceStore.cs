using System.Text.Json;
using Microsoft.Extensions.Options;

namespace TelemetryCollector;

public sealed class PresenceStore
{
    private static readonly JsonSerializerOptions SnapshotSerializerOptions = new()
    {
        WriteIndented = true,
    };

    private readonly object gate = new();
    private readonly ILogger<PresenceStore> logger;
    private readonly PresenceCollectorOptions options;
    private readonly string snapshotFilePath;
    private readonly string eventsFilePath;
    private readonly string sightingsEventsFilePath;
    private readonly Dictionary<string, StoredPresenceClient> activeClients = new(StringComparer.Ordinal);
    private readonly HashSet<string> knownClientIds = new(StringComparer.Ordinal);

    public PresenceStore(IOptions<PresenceCollectorOptions> options, ILogger<PresenceStore> logger)
    {
        this.logger = logger;
        this.options = options.Value;
        var configuredDataDirectory = string.IsNullOrWhiteSpace(this.options.DataDirectory)
            ? "App_Data"
            : this.options.DataDirectory.Trim();
        var dataDirectory = Path.IsPathRooted(configuredDataDirectory)
            ? configuredDataDirectory
            : Path.Combine(AppContext.BaseDirectory, configuredDataDirectory);
        Directory.CreateDirectory(dataDirectory);
        this.snapshotFilePath = Path.Combine(dataDirectory, "presence-snapshot.json");
        this.eventsFilePath = Path.Combine(dataDirectory, "presence-events.jsonl");
        this.sightingsEventsFilePath = Path.Combine(dataDirectory, "sightings-events.jsonl");
        this.LoadSnapshot();
    }

    public void UpsertSighting(SightingRequest request)
    {
        var timestampUtc = SanitizeTimestamp(request.TimestampUtc);
        lock (this.gate)
        {
            this.AppendSightingUnsafe(new SightingCollectorEvent
            {
                TimestampUtc = timestampUtc,
                ClientId = request.ClientId ?? string.Empty,
                Source = request.Source ?? string.Empty,
                Sender = request.Sender ?? string.Empty,
                FateName = request.FateName ?? string.Empty,
                FateKey = request.FateKey ?? string.Empty,
                TerritoryTypeRowId = request.TerritoryTypeRowId,
                ZoneName = request.ZoneName ?? string.Empty,
                MapId = request.MapId,
                MapX = request.MapX,
                MapY = request.MapY,
                DetailLabel = request.DetailLabel ?? string.Empty,
                StateLabel = request.StateLabel ?? string.Empty,
                ProgressPercent = request.ProgressPercent,
                TimeRemainingSeconds = request.TimeRemainingSeconds,
            });
        }
    }

    public void Upsert(PresenceHeartbeatRequest request)
    {
        var timestampUtc = SanitizeTimestamp(request.TimestampUtc);
        lock (this.gate)
        {
            this.PruneExpiredUnsafe(DateTime.UtcNow);

            if (!this.activeClients.TryGetValue(request.ClientId, out var existing))
            {
                existing = new StoredPresenceClient
                {
                    ClientId = request.ClientId,
                    FirstSeenUtc = timestampUtc,
                };
                this.activeClients[request.ClientId] = existing;
            }

            existing.PluginVersion = request.PluginVersion?.Trim() ?? string.Empty;
            existing.LastSeenUtc = timestampUtc;
            existing.WorldId = request.WorldId;
            existing.WorldName = string.IsNullOrWhiteSpace(request.WorldName) ? $"World {request.WorldId}" : request.WorldName.Trim();
            existing.TerritoryTypeRowId = request.TerritoryTypeRowId;
            existing.ZoneName = string.IsNullOrWhiteSpace(request.ZoneName) ? $"Territory {request.TerritoryTypeRowId}" : request.ZoneName.Trim();
            existing.Instance = request.Instance;
            existing.MapId = request.MapId;
            existing.MapX = request.MapX;
            existing.MapY = request.MapY;
            existing.PositionX = request.PositionX;
            existing.PositionY = request.PositionY;
            existing.PositionZ = request.PositionZ;
            existing.StatusLabel = request.StatusLabel?.Trim() ?? string.Empty;
            existing.StatusDetail = request.StatusDetail?.Trim() ?? string.Empty;
            existing.FateKey = request.FateKey?.Trim() ?? string.Empty;
            existing.FateName = request.FateName?.Trim() ?? string.Empty;
            existing.ContinuousFarmingEnabled = request.ContinuousFarmingEnabled;
            existing.VisibleFateCount = request.VisibleFateCount;
            this.knownClientIds.Add(request.ClientId);

            this.AppendEventUnsafe(new PresenceCollectorEvent
            {
                Kind = "heartbeat",
                ClientId = request.ClientId,
                TimestampUtc = timestampUtc,
                ZoneName = existing.ZoneName,
                StatusLabel = existing.StatusLabel,
                FateName = existing.FateName,
            });
            this.SaveSnapshotUnsafe();
        }
    }

    public void MarkOffline(PresenceOfflineRequest request)
    {
        var timestampUtc = SanitizeTimestamp(request.TimestampUtc);
        lock (this.gate)
        {
            this.activeClients.Remove(request.ClientId);
            if (!string.IsNullOrWhiteSpace(request.ClientId))
            {
                this.knownClientIds.Add(request.ClientId);
            }

            this.AppendEventUnsafe(new PresenceCollectorEvent
            {
                Kind = "offline",
                ClientId = request.ClientId,
                TimestampUtc = timestampUtc,
                Reason = request.Reason,
            });
            this.SaveSnapshotUnsafe();
        }
    }

    public PresenceDashboardResponse GetDashboardResponse()
    {
        lock (this.gate)
        {
            this.PruneExpiredUnsafe(DateTime.UtcNow);
            var activeClients = this.activeClients.Values
                .OrderByDescending(client => client.LastSeenUtc)
                .ThenBy(client => client.ZoneName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var zones = activeClients
                .GroupBy(client => new { client.TerritoryTypeRowId, client.ZoneName })
                .Select(group => new PresenceZoneSummary
                {
                    TerritoryTypeRowId = group.Key.TerritoryTypeRowId,
                    ZoneName = group.Key.ZoneName,
                    ActiveCount = group.Count(),
                    Worlds = group
                        .Select(client => client.WorldName)
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                        .ToArray(),
                })
                .OrderByDescending(zone => zone.ActiveCount)
                .ThenBy(zone => zone.ZoneName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var activeWorldCount = activeClients
                .Select(client => string.IsNullOrWhiteSpace(client.WorldName) ? $"World {client.WorldId}" : client.WorldName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();

            return new PresenceDashboardResponse
            {
                GeneratedUtc = DateTime.UtcNow,
                ActiveCount = activeClients.Length,
                ActiveZoneCount = zones.Length,
                ActiveWorldCount = activeWorldCount,
                KnownClientCount = this.knownClientIds.Count,
                ActiveThresholdSeconds = Math.Clamp(this.options.ActiveThresholdSeconds, 30, 600),
                Zones = zones,
                Clients = activeClients,
            };
        }
    }

    private void LoadSnapshot()
    {
        if (!File.Exists(this.snapshotFilePath))
        {
            return;
        }

        try
        {
            var snapshotJson = File.ReadAllText(this.snapshotFilePath);
            var snapshot = JsonSerializer.Deserialize<List<StoredPresenceClient>>(snapshotJson) ?? [];
            foreach (var client in snapshot)
            {
                if (string.IsNullOrWhiteSpace(client.ClientId))
                {
                    continue;
                }

                this.activeClients[client.ClientId] = client;
                this.knownClientIds.Add(client.ClientId);
            }

            this.PruneExpiredUnsafe(DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            this.logger.LogWarning(ex, "Failed to load saved presence snapshot from {Path}", this.snapshotFilePath);
        }
    }

    private void PruneExpiredUnsafe(DateTime nowUtc)
    {
        var expirationThreshold = nowUtc - TimeSpan.FromSeconds(Math.Clamp(this.options.ActiveThresholdSeconds, 30, 600));
        var removedAny = false;
        foreach (var clientId in this.activeClients
                     .Where(entry => entry.Value.LastSeenUtc < expirationThreshold)
                     .Select(entry => entry.Key)
                     .ToArray())
        {
            this.activeClients.Remove(clientId);
            removedAny = true;
        }

        if (removedAny)
        {
            this.SaveSnapshotUnsafe();
        }
    }

    private void SaveSnapshotUnsafe()
    {
        try
        {
            var snapshot = this.activeClients.Values
                .OrderByDescending(client => client.LastSeenUtc)
                .ToArray();
            File.WriteAllText(this.snapshotFilePath, JsonSerializer.Serialize(snapshot, SnapshotSerializerOptions));
        }
        catch (Exception ex)
        {
            this.logger.LogWarning(ex, "Failed to persist presence snapshot to {Path}", this.snapshotFilePath);
        }
    }

    private void AppendEventUnsafe(PresenceCollectorEvent entry)
    {
        try
        {
            File.AppendAllText(this.eventsFilePath, JsonSerializer.Serialize(entry) + Environment.NewLine);
        }
        catch (Exception ex)
        {
            this.logger.LogWarning(ex, "Failed to append presence event to {Path}", this.eventsFilePath);
        }
    }

    private void AppendSightingUnsafe(SightingCollectorEvent entry)
    {
        try
        {
            File.AppendAllText(this.sightingsEventsFilePath, JsonSerializer.Serialize(entry) + Environment.NewLine);
        }
        catch (Exception ex)
        {
            this.logger.LogWarning(ex, "Failed to append sighting event to {Path}", this.sightingsEventsFilePath);
        }
    }

    private static DateTime SanitizeTimestamp(DateTime timestampUtc)
    {
        var nowUtc = DateTime.UtcNow;
        if (timestampUtc == default)
        {
            return nowUtc;
        }

        var normalized = timestampUtc.Kind == DateTimeKind.Utc
            ? timestampUtc
            : timestampUtc.ToUniversalTime();
        return normalized > nowUtc.AddMinutes(5)
            ? nowUtc
            : normalized;
    }
}