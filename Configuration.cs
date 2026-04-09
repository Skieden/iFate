using Dalamud.Configuration;
using Dalamud.Plugin;

namespace iFate;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 27;

    public bool ShowZoneBanner { get; set; } = true;
    public bool EnableDebugDetails { get; set; }
    public bool CompactWindow { get; set; }
    public bool UseControlPanelMode { get; set; }
    public bool ShowOnlyBonusFates { get; set; }
    public bool ShowOnlyLikelyBossFates { get; set; }
    public bool ShowOnlyFarmPriority { get; set; }
    public bool PreferFarmPrioritySorting { get; set; } = true;
    public bool RememberRecentSightings { get; set; } = true;
    public bool EnableSightingsInbox { get; set; } = true;
    public bool EnableSonarRelayIngestion { get; set; } = true;
    public bool EnablePreparationAlerts { get; set; } = true;
    public CombatEngineKind CombatEngine { get; set; } = CombatEngineKind.BossModReborn;
    public bool EnablePartyAwareRouting { get; set; } = true;
    public bool CopyPinToClipboardOnTrack { get; set; }
    public bool ShowZoneStats { get; set; } = true;
    public bool UseNavigation { get; set; } = true;
    public bool MoveWhileMounting { get; set; }
    public bool ForceWalking { get; set; }
    public MovementRoutingKind MovementRouting { get; set; } = MovementRoutingKind.FullRoutePlayback;
    public int RecentSightingsLimit { get; set; } = 18;
    public int SightingsInboxLimit { get; set; } = 36;
    public float MountUpDistance { get; set; } = 15f;
    public float FlightBiasDistance { get; set; } = 8f;
    public float LandingDistance { get; set; } = 6f;
    public float NavResetCooldownSeconds { get; set; } = 3f;
    public float NavResetThreshold { get; set; } = 2f;
    public uint RouteMountRowId { get; set; }
    public string LifestreamCommand { get; set; } = "auto";
    public bool EnableBossModCombatEngine { get; set; } = true;
    public string BossModCombatPresetName { get; set; } = string.Empty;
    public string BossModAiPresetName { get; set; } = string.Empty;
    public bool WrathComboIncludeNpcs { get; set; } = true;
    public bool WrathComboOnlyAttackInCombat { get; set; }
    public bool RotationSolverKeepAutoAfterRelease { get; set; }
    public bool EnableCombatMobility { get; set; } = true;
    public bool EnableCombatAvoidance { get; set; } = true;
    public bool EnableAdaptiveCombatLearning { get; set; } = true;
    public List<RecentFateMemory> RecentSightings { get; set; } = [];
    public List<FateSightingRecord> SightingsInbox { get; set; } = [];
    public List<ZoneSnapshot> ZoneSnapshots { get; set; } = [];
    public List<FateProgressState> FateProgress { get; set; } = [];
    public List<FateCompletionRecord> FateCompletions { get; set; } = [];
    public bool AutoTrackFateCampaigns { get; set; } = false;
    public bool EnableContinuousFateAutomation { get; set; }
    public bool PreventAfkWhileAutomating { get; set; } = true;
    public bool AutoAcceptFateDialogs { get; set; } = true;
    public bool EnableRelicBookDialogAutomation { get; set; } = true;
    public bool AutoInteractFateTargets { get; set; } = true;
    public NpcFateActionEngineKind NpcFateActionEngine { get; set; } = NpcFateActionEngineKind.LocateWalkInteract;
    public bool AutoLevelSyncAtFates { get; set; } = true;
    public string SelectedAnimusBookKey { get; set; } = string.Empty;
    public bool PreferSelectedAnimusBookFates { get; set; } = true;
    public bool EnablePresenceTelemetry { get; set; }
    // Questionable integration
    public bool EnableQuestionableAutomation { get; set; }
    public bool QuestionableStepByStepMode { get; set; }
    public bool QuestionableDryRunByDefault { get; set; } = true;
    public string PresenceTelemetryEndpoint { get; set; } = "http://127.0.0.1:5127";
    public string PresenceTelemetrySharedSecret { get; set; } = string.Empty;
    public int PresenceTelemetryHeartbeatSeconds { get; set; } = 30;
    public bool PresenceTelemetryShareWorldCoordinates { get; set; }
    public string PresenceTelemetryInstallationId { get; set; } = string.Empty;
    // Self-audit settings
    public bool EnablePeriodicSelfAudit { get; set; } = false;
    public int SelfAuditIntervalMinutes { get; set; } = 10;
    // IPC preference tuning
    public bool EnableIpcDynamicPreferenceUpdates { get; set; } = true;
    public int IpcPreferenceWeightProbe { get; set; } = 60;
    public int IpcPreferenceWeightTelemetry { get; set; } = 40;
    public List<string> FateCompletionPatterns { get; set; } = new List<string>
    {
        "(?i)fate.*(complete|completed|has ended|ended|ends)",
        "(?i)(complete|completed).*fate",
        "(?i)the fate has ended",
        "(?i)fate ended",
    };
    public bool AutoApplyMappedCompletions { get; set; } = false;
    public bool AutoTrackOnApply { get; set; } = false;
    public bool ConfirmBeforeBulkApply { get; set; } = true;
    public string PreferredGreeting { get; set; } = "Welcome to iFate";
    public List<FateLearningRecord> LearningDatabase { get; set; } = [];

    [NonSerialized]
    private IDalamudPluginInterface? pluginInterface;

    public void Initialize(IDalamudPluginInterface pluginInterface)
    {
        this.pluginInterface = pluginInterface;

        var shouldSave = false;

        if (this.Version < 6)
        {
            var mountUpDistance = Math.Clamp(this.MountUpDistance, 0.1f, 100f);
            this.MountUpDistance = mountUpDistance;
            var landingAwareFlightBiasDistance = Math.Max(this.LandingDistance + 2f, mountUpDistance * 0.5f);
            this.FlightBiasDistance = Math.Clamp(Math.Min(mountUpDistance, landingAwareFlightBiasDistance), 0.1f, 100f);
            this.Version = 6;
            shouldSave = true;
        }

        if (this.Version < 8)
        {
            this.EnableSightingsInbox = true;
            this.SightingsInboxLimit = Math.Clamp(this.SightingsInboxLimit <= 0 ? 36 : this.SightingsInboxLimit, 12, 72);
            this.Version = 8;
            shouldSave = true;
        }

        if (this.Version < 9)
        {
            this.EnableSonarRelayIngestion = true;
            foreach (var sighting in this.SightingsInbox)
            {
                if (!sighting.HasLocalObservation && !sighting.HasRelayIntel)
                {
                    sighting.HasLocalObservation = true;
                }

                sighting.Source = string.IsNullOrWhiteSpace(sighting.Source)
                    ? "Local tracker"
                    : sighting.Source;
            }

            this.Version = 9;
            shouldSave = true;
        }

        if (this.Version < 11)
        {
            this.MigrateRecentSightingsIntoInbox();
            this.Version = 11;
            shouldSave = true;
        }

        if (this.Version < 13)
        {
            this.Version = 13;
            shouldSave = true;
        }

        if (this.Version < 14)
        {
            this.Version = 14;
            shouldSave = true;
        }

        if (this.Version < 15)
        {
            this.EnableBossModCombatEngine = true;
            this.BossModCombatPresetName = this.BossModCombatPresetName?.Trim() ?? string.Empty;
            this.BossModAiPresetName = this.BossModAiPresetName?.Trim() ?? string.Empty;
            this.Version = 15;
            shouldSave = true;
        }

        if (this.Version < 16)
        {
            this.EnablePreparationAlerts = true;
            this.Version = 16;
            shouldSave = true;
        }

        if (this.Version < 17)
        {
            this.CombatEngine = this.EnableBossModCombatEngine
                ? CombatEngineKind.BossModReborn
                : CombatEngineKind.Manual;
            this.WrathComboIncludeNpcs = true;
            this.WrathComboOnlyAttackInCombat = false;
            this.Version = 17;
            shouldSave = true;
        }

        if (this.Version < 18)
        {
            this.EnableAdaptiveCombatLearning = true;
            this.Version = 18;
            shouldSave = true;
        }

        if (this.Version < 19)
        {
            this.NpcFateActionEngine = this.AutoInteractFateTargets
                ? NpcFateActionEngineKind.LocateWalkInteract
                : NpcFateActionEngineKind.Manual;
            this.Version = 19;
            shouldSave = true;
        }

        if (this.Version < 20)
        {
            this.MovementRouting = Enum.IsDefined(this.MovementRouting)
                ? this.MovementRouting
                : MovementRoutingKind.FullRoutePlayback;
            this.Version = 20;
            shouldSave = true;
        }

        if (this.Version < 21)
        {
            this.Version = 21;
            shouldSave = true;
        }

        if (this.Version < 22)
        {
            this.EnableCombatMobility = true;
            this.EnableCombatAvoidance = true;
            this.Version = 22;
            shouldSave = true;
        }

        if (this.Version < 23)
        {
            this.PresenceTelemetryEndpoint = string.IsNullOrWhiteSpace(this.PresenceTelemetryEndpoint)
                ? "http://127.0.0.1:5127"
                : NormalizePresenceTelemetryEndpoint(this.PresenceTelemetryEndpoint);
            this.PresenceTelemetrySharedSecret = this.PresenceTelemetrySharedSecret?.Trim() ?? string.Empty;
            this.PresenceTelemetryHeartbeatSeconds = Math.Clamp(this.PresenceTelemetryHeartbeatSeconds <= 0 ? 30 : this.PresenceTelemetryHeartbeatSeconds, 10, 300);
            this.PresenceTelemetryInstallationId = CreatePresenceTelemetryInstallationId(this.PresenceTelemetryInstallationId);
            this.Version = 23;
            shouldSave = true;
        }

        if (this.Version < 24)
        {
            this.UseControlPanelMode = false;
            this.Version = 24;
            shouldSave = true;
        }

        if (this.Version < 25)
        {
            if (string.Equals(this.BossModCombatPresetName?.Trim(), "VBM Default", StringComparison.OrdinalIgnoreCase))
            {
                this.BossModCombatPresetName = string.Empty;
            }

            this.Version = 25;
            shouldSave = true;
        }

        if (this.Version < 26)
        {
            this.PreventAfkWhileAutomating = true;
            this.Version = 26;
            shouldSave = true;
        }

        if (this.Version < 27)
        {
            this.PreferSelectedAnimusBookFates = true;
            this.Version = 27;
            shouldSave = true;
        }

        if (!Enum.IsDefined(this.CombatEngine))
        {
            this.CombatEngine = CombatEngineKind.Manual;
            shouldSave = true;
        }

        if (!Enum.IsDefined(this.NpcFateActionEngine))
        {
            this.NpcFateActionEngine = this.AutoInteractFateTargets
                ? NpcFateActionEngineKind.LocateWalkInteract
                : NpcFateActionEngineKind.Manual;
            shouldSave = true;
        }

        if (!Enum.IsDefined(this.MovementRouting))
        {
            this.MovementRouting = MovementRoutingKind.FullRoutePlayback;
            shouldSave = true;
        }

        var normalizedPresenceEndpoint = string.IsNullOrWhiteSpace(this.PresenceTelemetryEndpoint)
            ? string.Empty
            : NormalizePresenceTelemetryEndpoint(this.PresenceTelemetryEndpoint);
        if (!string.Equals(this.PresenceTelemetryEndpoint, normalizedPresenceEndpoint, StringComparison.Ordinal))
        {
            this.PresenceTelemetryEndpoint = normalizedPresenceEndpoint;
            shouldSave = true;
        }

        var normalizedPresenceSecret = this.PresenceTelemetrySharedSecret?.Trim() ?? string.Empty;
        if (!string.Equals(this.PresenceTelemetrySharedSecret, normalizedPresenceSecret, StringComparison.Ordinal))
        {
            this.PresenceTelemetrySharedSecret = normalizedPresenceSecret;
            shouldSave = true;
        }

        var normalizedBossModPreset = this.BossModCombatPresetName?.Trim() ?? string.Empty;
        if (!string.Equals(this.BossModCombatPresetName, normalizedBossModPreset, StringComparison.Ordinal))
        {
            this.BossModCombatPresetName = normalizedBossModPreset;
            shouldSave = true;
        }

        var normalizedBossModAiPreset = this.BossModAiPresetName?.Trim() ?? string.Empty;
        if (!string.Equals(this.BossModAiPresetName, normalizedBossModAiPreset, StringComparison.Ordinal))
        {
            this.BossModAiPresetName = normalizedBossModAiPreset;
            shouldSave = true;
        }

        var normalizedAnimusBookKey = this.SelectedAnimusBookKey?.Trim() ?? string.Empty;
        if (!string.Equals(this.SelectedAnimusBookKey, normalizedAnimusBookKey, StringComparison.Ordinal))
        {
            this.SelectedAnimusBookKey = normalizedAnimusBookKey;
            shouldSave = true;
        }

        var normalizedHeartbeatSeconds = Math.Clamp(this.PresenceTelemetryHeartbeatSeconds <= 0 ? 30 : this.PresenceTelemetryHeartbeatSeconds, 10, 300);
        if (this.PresenceTelemetryHeartbeatSeconds != normalizedHeartbeatSeconds)
        {
            this.PresenceTelemetryHeartbeatSeconds = normalizedHeartbeatSeconds;
            shouldSave = true;
        }

        var installationId = CreatePresenceTelemetryInstallationId(this.PresenceTelemetryInstallationId);
        if (!string.Equals(this.PresenceTelemetryInstallationId, installationId, StringComparison.Ordinal))
        {
            this.PresenceTelemetryInstallationId = installationId;
            shouldSave = true;
        }

        var canonicalBossModEnabled = this.CombatEngine == CombatEngineKind.BossModReborn;
        if (this.EnableBossModCombatEngine != canonicalBossModEnabled)
        {
            this.EnableBossModCombatEngine = canonicalBossModEnabled;
            shouldSave = true;
        }

        if (shouldSave)
        {
            this.Save();
        }
    }

    private void MigrateRecentSightingsIntoInbox()
    {
        if (this.RecentSightings.Count == 0)
        {
            return;
        }

        foreach (var memory in this.RecentSightings)
        {
            if (string.IsNullOrWhiteSpace(memory.Key) || string.IsNullOrWhiteSpace(memory.Name))
            {
                continue;
            }

            var lastSeenUtc = memory.LastSeenUtc == default ? DateTime.UtcNow : memory.LastSeenUtc;
            var record = this.SightingsInbox.FirstOrDefault(entry => string.Equals(entry.Key, memory.Key, StringComparison.Ordinal)
                || (entry.TerritoryTypeRowId == memory.TerritoryTypeRowId
                    && string.Equals(entry.Name, memory.Name, StringComparison.OrdinalIgnoreCase)));
            var isLikelyBoss = !string.IsNullOrWhiteSpace(memory.TagLine)
                && memory.TagLine.Contains("Likely boss", StringComparison.OrdinalIgnoreCase);
            if (record is null)
            {
                this.SightingsInbox.Add(new FateSightingRecord
                {
                    Key = memory.Key,
                    TerritoryTypeRowId = memory.TerritoryTypeRowId,
                    Name = memory.Name,
                    ZoneName = memory.ZoneName,
                    Source = "Local tracker",
                    DetailLabel = memory.TagLine,
                    UrgencyLabel = memory.UrgencyLabel,
                    StateLabel = string.Empty,
                    HasLocalObservation = true,
                    HasRelayIntel = false,
                    HasBonus = memory.HasBonus,
                    IsLikelyBoss = isLikelyBoss,
                    IsFarmPriority = memory.IsFarmPriority,
                    LastDistance = memory.LastDistance,
                    PositionX = memory.PositionX,
                    PositionZ = memory.PositionZ,
                    ProgressPercent = 0f,
                    TimeRemainingSeconds = 0,
                    ObservationCount = 1,
                    FirstSeenUtc = lastSeenUtc,
                    LastSeenUtc = lastSeenUtc,
                });
                continue;
            }

            record.Key = string.IsNullOrWhiteSpace(record.Key) ? memory.Key : record.Key;
            record.TerritoryTypeRowId = record.TerritoryTypeRowId == 0 ? memory.TerritoryTypeRowId : record.TerritoryTypeRowId;
            record.Name = string.IsNullOrWhiteSpace(record.Name) ? memory.Name : record.Name;
            record.ZoneName = string.IsNullOrWhiteSpace(record.ZoneName) ? memory.ZoneName : record.ZoneName;
            if (string.IsNullOrWhiteSpace(record.DetailLabel))
            {
                record.DetailLabel = memory.TagLine;
            }

            if (string.IsNullOrWhiteSpace(record.UrgencyLabel))
            {
                record.UrgencyLabel = memory.UrgencyLabel;
            }

            record.HasLocalObservation = true;
            record.Source = record.HasRelayIntel ? "Local + Sonar relay" : "Local tracker";
            record.HasBonus |= memory.HasBonus;
            record.IsLikelyBoss |= isLikelyBoss;
            record.IsFarmPriority |= memory.IsFarmPriority;
            if (record.LastDistance <= 0f)
            {
                record.LastDistance = memory.LastDistance;
            }

            if (record.PositionX == 0f && record.PositionZ == 0f)
            {
                record.PositionX = memory.PositionX;
                record.PositionZ = memory.PositionZ;
            }

            record.ObservationCount = Math.Max(1, record.ObservationCount);
            if (record.FirstSeenUtc == default || lastSeenUtc < record.FirstSeenUtc)
            {
                record.FirstSeenUtc = lastSeenUtc;
            }

            if (lastSeenUtc > record.LastSeenUtc)
            {
                record.LastSeenUtc = lastSeenUtc;
            }

        }
        this.SightingsInbox = this.SightingsInbox
            .OrderByDescending(entry => entry.LastSeenUtc)
            .Take(Math.Clamp(this.SightingsInboxLimit <= 0 ? 36 : this.SightingsInboxLimit, 12, 72))
            .ToList();
        this.RecentSightings.Clear();
    }

    public void Save()
    {
        this.pluginInterface?.SavePluginConfig(this);
    }

    private static string NormalizePresenceTelemetryEndpoint(string? endpoint)
    {
        var normalized = endpoint?.Trim() ?? string.Empty;
        return normalized.TrimEnd('/');
    }

    private static string CreatePresenceTelemetryInstallationId(string? installationId)
    {
        var candidate = installationId?.Trim();
        return Guid.TryParse(candidate, out var parsed)
            ? parsed.ToString("N")
            : Guid.NewGuid().ToString("N");
    }
}

public enum CombatEngineKind
{
    Manual = 0,
    BossModReborn = 1,
    WrathCombo = 2,
    RotationSolverReborn = 3,
    AdaptiveHybrid = 4,
    InternalTactical = 5,
}

public enum NpcFateActionEngineKind
{
    Manual = 0,
    NearbyOnly = 1,
    LocateWalkInteract = 2,
}

public enum MovementRoutingKind
{
    FullRoutePlayback = 0,
    StagedObjectiveHandoff = 1,
}

[Serializable]
public sealed class RecentFateMemory
{
    public string Key { get; set; } = string.Empty;
    public uint TerritoryTypeRowId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ZoneName { get; set; } = string.Empty;
    public string UrgencyLabel { get; set; } = string.Empty;
    public string TagLine { get; set; } = string.Empty;
    public bool HasBonus { get; set; }
    public bool IsFarmPriority { get; set; }
    public float LastDistance { get; set; }
    public float PositionX { get; set; }
    public float PositionZ { get; set; }
    public DateTime LastSeenUtc { get; set; }
}

[Serializable]
public sealed class FateSightingRecord
{
    public string Key { get; set; } = string.Empty;
    public uint TerritoryTypeRowId { get; set; }
    public uint MapId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ZoneName { get; set; } = string.Empty;
    public string Source { get; set; } = "Local tracker";
    public string DetailLabel { get; set; } = string.Empty;
    public string UrgencyLabel { get; set; } = string.Empty;
    public string StateLabel { get; set; } = string.Empty;
    public bool HasLocalObservation { get; set; } = true;
    public bool HasRelayIntel { get; set; }
    public bool HasBonus { get; set; }
    public bool IsLikelyBoss { get; set; }
    public bool IsFarmPriority { get; set; }
    public float LastDistance { get; set; }
    public float MapX { get; set; }
    public float MapY { get; set; }
    public float PositionX { get; set; }
    public float PositionZ { get; set; }
    public float ProgressPercent { get; set; }
    public long TimeRemainingSeconds { get; set; }
    public int ObservationCount { get; set; } = 1;
    public DateTime FirstSeenUtc { get; set; }
    public DateTime LastSeenUtc { get; set; }
}

[Serializable]
public sealed class ZoneSnapshot
{
    public uint TerritoryTypeRowId { get; set; }
    public string ZoneName { get; set; } = string.Empty;
    public int ObservationCount { get; set; }
    public int TotalLiveFatesObserved { get; set; }
    public int BonusObservations { get; set; }
    public int BossObservations { get; set; }
    public int FarmPriorityObservations { get; set; }
    public int HighUrgencyObservations { get; set; }
    public DateTime LastUpdateUtc { get; set; }
}

[Serializable]
public sealed class FateProgressState
{
    public string ProgressKey { get; set; } = string.Empty;
    public string CampaignKey { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public int Current { get; set; }
    public int Target { get; set; }
    public DateTime UpdatedUtc { get; set; }
    public bool IsTracked { get; set; } = false;
}

[Serializable]
public sealed class FateCompletionRecord
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public uint TerritoryTypeRowId { get; set; }
    public DateTime CompletedUtc { get; set; }
    public bool Applied { get; set; } = false;
}

[Serializable]
public sealed class FateLearningRecord
{
    public string FateKey { get; set; } = string.Empty;
    public string FateName { get; set; } = string.Empty;
    public uint TerritoryTypeRowId { get; set; }
    public string BestModuleId { get; set; } = string.Empty;
    public double BestCompletionSeconds { get; set; } = -1;
    public DateTime LastOptimizedUtc { get; set; }
    public int SuccessCount { get; set; }
    public int CombatSampleCount { get; set; }
    public int TimeToCombatSampleCount { get; set; }
    public int AggroOnApproachCount { get; set; }
    public int PullRequiredCount { get; set; }
    public int SwarmPressureCount { get; set; }
    public double AveragePeakNearbyHostiles { get; set; }
    public double AverageTimeToCombatSeconds { get; set; } = -1;
    public DateTime LastCombatObservationUtc { get; set; }
    public List<FateAttemptLog> History { get; set; } = [];
    public List<FateMobLearningProfile> MobProfiles { get; set; } = [];
}

[Serializable]
public sealed class FateAttemptLog
{
    public DateTime TimestampUtc { get; set; }
    public string ModuleId { get; set; } = string.Empty;
    public double DurationSeconds { get; set; }
    public uint JobId { get; set; }
    public bool Completed { get; set; }
    public bool HasAdaptiveObservation { get; set; }
    public bool AggroOnApproach { get; set; }
    public bool PullRequired { get; set; }
    public bool SwarmPressure { get; set; }
    public int PeakNearbyHostiles { get; set; }
    public double TimeToCombatSeconds { get; set; } = -1;
    public string PrimaryMobName { get; set; } = string.Empty;
    public bool DamagedOnEngage { get; set; }
}

[Serializable]
public sealed class FateMobLearningProfile
{
    public string MobName { get; set; } = string.Empty;
    public int ObservationCount { get; set; }
    public int AggroOnApproachCount { get; set; }
    public int SwarmSightings { get; set; }
    public int DamagedOnEngageCount { get; set; }
    public double HighestObservedHp { get; set; }
    public DateTime LastSeenUtc { get; set; }
}
