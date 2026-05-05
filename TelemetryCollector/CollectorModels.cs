namespace TelemetryCollector;

public sealed class PresenceCollectorOptions
{
    public string DataDirectory { get; set; } = "App_Data";

    public string SharedSecret { get; set; } = string.Empty;

    public int ActiveThresholdSeconds { get; set; } = 120;
}

public sealed class PresenceHeartbeatRequest
{
    public string ClientId { get; init; } = string.Empty;

    public string PluginVersion { get; init; } = string.Empty;

    public DateTime TimestampUtc { get; init; }

    public uint WorldId { get; init; }

    public string WorldName { get; init; } = string.Empty;

    public uint TerritoryTypeRowId { get; init; }

    public string ZoneName { get; init; } = string.Empty;

    public int Instance { get; init; }

    public uint MapId { get; init; }

    public float? MapX { get; init; }

    public float? MapY { get; init; }

    public float? PositionX { get; init; }

    public float? PositionY { get; init; }

    public float? PositionZ { get; init; }

    public string StatusLabel { get; init; } = string.Empty;

    public string StatusDetail { get; init; } = string.Empty;

    public string FateKey { get; init; } = string.Empty;

    public string FateName { get; init; } = string.Empty;

    public bool ContinuousFarmingEnabled { get; init; }

    public int VisibleFateCount { get; init; }
}

public sealed class PresenceOfflineRequest
{
    public string ClientId { get; init; } = string.Empty;

    public DateTime TimestampUtc { get; init; }

    public string Reason { get; init; } = string.Empty;
}

public sealed class StoredPresenceClient
{
    public string ClientId { get; init; } = string.Empty;

    public string PluginVersion { get; set; } = string.Empty;

    public DateTime FirstSeenUtc { get; set; }

    public DateTime LastSeenUtc { get; set; }

    public uint WorldId { get; set; }

    public string WorldName { get; set; } = string.Empty;

    public uint TerritoryTypeRowId { get; set; }

    public string ZoneName { get; set; } = string.Empty;

    public int Instance { get; set; }

    public uint MapId { get; set; }

    public float? MapX { get; set; }

    public float? MapY { get; set; }

    public float? PositionX { get; set; }

    public float? PositionY { get; set; }

    public float? PositionZ { get; set; }

    public string StatusLabel { get; set; } = string.Empty;

    public string StatusDetail { get; set; } = string.Empty;

    public string FateKey { get; set; } = string.Empty;

    public string FateName { get; set; } = string.Empty;

    public bool ContinuousFarmingEnabled { get; set; }

    public int VisibleFateCount { get; set; }

    public string ShortClientId => this.ClientId.Length <= 8 ? this.ClientId : this.ClientId[..8];
}

public sealed class PresenceCollectorEvent
{
    public string Kind { get; init; } = string.Empty;

    public string ClientId { get; init; } = string.Empty;

    public DateTime TimestampUtc { get; init; }

    public string? ZoneName { get; init; }

    public string? StatusLabel { get; init; }

    public string? FateName { get; init; }

    public string? Reason { get; init; }
}

public sealed class PresenceZoneSummary
{
    public uint TerritoryTypeRowId { get; init; }

    public string ZoneName { get; init; } = string.Empty;

    public int ActiveCount { get; init; }

    public IReadOnlyList<string> Worlds { get; init; } = [];
}

public sealed class PresenceDashboardResponse
{
    public DateTime GeneratedUtc { get; init; }

    public int ActiveCount { get; init; }

    public int ActiveZoneCount { get; init; }

    public int ActiveWorldCount { get; init; }

    public int KnownClientCount { get; init; }

    public int ActiveThresholdSeconds { get; init; }

    public IReadOnlyList<PresenceZoneSummary> Zones { get; init; } = [];

    public IReadOnlyList<StoredPresenceClient> Clients { get; init; } = [];
}

public sealed class SightingRequest
{
    public DateTime TimestampUtc { get; init; }

    public string ClientId { get; init; } = string.Empty;

    public string Source { get; init; } = string.Empty;

    public string Sender { get; init; } = string.Empty;

    public string FateName { get; init; } = string.Empty;

    public string FateKey { get; init; } = string.Empty;

    public uint TerritoryTypeRowId { get; init; }

    public string ZoneName { get; init; } = string.Empty;

    public uint MapId { get; init; }

    public float? MapX { get; init; }

    public float? MapY { get; init; }

    public string DetailLabel { get; init; } = string.Empty;

    public string StateLabel { get; init; } = string.Empty;

    public float ProgressPercent { get; init; }

    public long TimeRemainingSeconds { get; init; }
}

public sealed class SightingCollectorEvent
{
    public string Kind { get; init; } = "sighting";

    public DateTime TimestampUtc { get; init; }

    public string ClientId { get; init; } = string.Empty;

    public string Source { get; init; } = string.Empty;

    public string Sender { get; init; } = string.Empty;

    public string FateName { get; init; } = string.Empty;

    public string FateKey { get; init; } = string.Empty;

    public uint TerritoryTypeRowId { get; init; }

    public string ZoneName { get; init; } = string.Empty;

    public uint MapId { get; init; }

    public float? MapX { get; init; }

    public float? MapY { get; init; }

    public string DetailLabel { get; init; } = string.Empty;

    public string StateLabel { get; init; } = string.Empty;

    public float ProgressPercent { get; init; }

    public long TimeRemainingSeconds { get; init; }
}