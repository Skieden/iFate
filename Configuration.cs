using Dalamud.Configuration;
using Dalamud.Plugin;
using iFate.Services;
using iFate.Services.Combat;

namespace iFate;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 37;

    [Newtonsoft.Json.JsonConverter(typeof(FarmingRunSettingsConverter))]
    public FarmingRunSettings FarmingRun { get; set; } = new();
    public bool ManagedFarmingRunWasActive { get; set; }
    public List<FarmingPlanProfile> FarmingProfiles { get; set; } = [];
    public Dictionary<ulong, string> CharacterFarmingProfiles { get; set; } = [];
    public bool AutoApplyCharacterFarmingProfile { get; set; }
    public InventoryMaintenanceIntent? PendingInventoryMaintenance { get; set; }
    public string InventoryMaintenanceLastResult { get; set; } = "No inventory maintenance performed.";
    public ChocoboCompanionSettings ChocoboCompanion { get; set; } = new();

    public bool ShowZoneBanner { get; set; } = true;
    public bool EnableDebugDetails { get; set; }
    public bool CompactWindow { get; set; }
    public bool UseControlPanelMode { get; set; }
    public bool UseFarmingDashboard { get; set; }
    public bool UseModernWorkspace { get; set; } = true;
    public string WorkspacePage { get; set; } = "Overview";
    public bool ShowHudOverlay { get; set; }
    public FateQuickSort HudFateSort { get; set; } = FateQuickSort.BonusThenTime;
    public int HudFateLimit { get; set; } = 6;
    public bool HudShowCompass { get; set; } = true;
    public bool HudShowCurrency { get; set; } = true;
    public bool HudForlornAlert { get; set; } = true;
    public bool HudQuietSpawnAlert { get; set; }
    public int HudQuietSeconds { get; set; } = 60;
    public bool ShowOnlyBonusFates { get; set; }
    public bool ShowOnlyLikelyBossFates { get; set; }
    public bool ShowOnlyFarmPriority { get; set; }
    public bool EnforcePlayerLevelRequirementForFates { get; set; } = true;
    public bool PreferFarmPrioritySorting { get; set; } = true;
    public bool RememberRecentSightings { get; set; } = true;
    public bool EnableSightingsInbox { get; set; } = true;
    public bool EnableSonarRelayIngestion { get; set; } = true;
    public bool EnablePreparationAlerts { get; set; } = true;
    public CombatEngineKind CombatEngine { get; set; } = CombatEngineKind.AdaptiveHybrid;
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
    public string BossModRotationPresetName { get; set; } = string.Empty;
    public bool WrathComboIncludeNpcs { get; set; } = true;
    public bool WrathComboOnlyAttackInCombat { get; set; }
    public bool RotationSolverKeepAutoAfterRelease { get; set; }
    public bool EnableCombatMobility { get; set; } = true;
    public bool StandAndFightAfterRoundup { get; set; } = true;
    public bool EnableJobAwareCombatPlanning { get; set; } = true;
    public bool DodgeAreaAttacksWhileHolding { get; set; } = true;
    public int RoundupMobTargetCount { get; set; } = 5;
    public GilSessionCounter GilSession { get; set; } = new();
    public bool EnableCombatAvoidance { get; set; } = true;
    public CombatAvoidanceAggressiveness AvoidanceAggressiveness { get; set; } = CombatAvoidanceAggressiveness.Balanced;
    public float AvoidancePredictionSeconds { get; set; } = 2.0f;
    public float AvoidanceSafeDistanceMelee { get; set; } = 3.5f;
    public float AvoidanceSafeDistanceRanged { get; set; } = 12.0f;
    public bool AvoidanceEnableMelee { get; set; } = true;
    public bool AvoidanceDebugOverlay { get; set; } = false;
    public bool UseNewAvoidanceSystem { get; set; } = false;
    public bool EnableHumanizedCombatAvoidance { get; set; } = true;
    public bool EnableAdaptiveCombatLearning { get; set; } = true;
    public List<RecentFateMemory> RecentSightings { get; set; } = [];
    public List<FateSightingRecord> SightingsInbox { get; set; } = [];
    public List<ZoneSnapshot> ZoneSnapshots { get; set; } = [];
    public List<FateProgressState> FateProgress { get; set; } = [];
    public List<FateCompletionRecord> FateCompletions { get; set; } = [];
    public List<ZoneRankPaceState> ZoneRankPaces { get; set; } = [];
    public bool AutoTrackFateCampaigns { get; set; } = false;
    public bool EnableContinuousFateAutomation { get; set; }
    public bool PreventAfkWhileAutomating { get; set; } = true;
    public bool AutoAcceptFateDialogs { get; set; } = false;
    // Disabled by default to avoid accidental purchases/disposals; enable explicitly to allow automation.
    public bool EnableRelicBookDialogAutomation { get; set; } = false;
    public bool AutoInteractFateTargets { get; set; } = false;
    public NpcFateActionEngineKind NpcFateActionEngine { get; set; } = NpcFateActionEngineKind.LocateWalkInteract;
    public bool AutoLevelSyncAtFates { get; set; } = true;
    // On-disk activity journal encryption and retention
    public bool EncryptActivityJournal { get; set; } = false;
    public int ActivityJournalRetentionHours { get; set; } = 12;

    // Self-audit settings
    public bool EnablePeriodicSelfAudit { get; set; } = false;
    public int SelfAuditIntervalMinutes { get; set; } = 10;
    // IPC preference tuning
    public bool EnableIpcDynamicPreferenceUpdates { get; set; } = true;
    public int IpcPreferenceWeightProbe { get; set; } = 60;
    public double AdaptiveCombatStopOutcomeDeltaThreshold { get; set; } = 20.0;
    public int AdaptiveCombatStopOutcomeConfidenceAdjustment { get; set; } = 3;
    [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
    public List<string> FateCompletionPatterns { get; set; } = new List<string>
    {
        "(?i)fate.*(complete|completed|has ended|ended|ends)",
        "(?i)(complete|completed).*fate",
        "(?i)the fate has ended",
        "(?i)fate ended",
    };
    public bool AutoApplyMappedCompletions { get; set; } = false;
    public bool AutoTrackOnApply { get; set; } = false;
    // When true, disable any UI or automated "apply completions" behavior.
    // This is useful for temporarily preventing automatic or manual application
    // of detected FATE completions while debugging or during maintenance.
    public bool DisableApplyFeature { get; set; } = false;
    public string PreferredGreeting { get; set; } = "Welcome to iFate";
    // Planner integration: store the planner-selected zone id for cross-feature sync
    public string PlannerCurrentZoneId { get; set; } = string.Empty;
    public List<FateLearningRecord> LearningDatabase { get; set; } = [];
    // Maximum number of processor worker threads the plugin should use for parallel tasks.
    // 0 = automatic (use Environment.ProcessorCount)
    public int ProcessorCoreLimit { get; set; } = 0;

    // Optional mapping from Fate progress keys (e.g. "atma_maiden") to
    // inventory item IDs. When present, the plugin will consult the
    // player's inventory to infer progress for those objectives.
    public Dictionary<string, uint> ProgressKeyToItemId { get; set; } = [];
    // BookKeyToItemId moved to ARR Books plugin; kept out of iFate config.

    [NonSerialized]
    private IDalamudPluginInterface? pluginInterface;

    public void Initialize(IDalamudPluginInterface pluginInterface)
    {
        this.pluginInterface = pluginInterface;

        var shouldSave = false;

        // JSON can contain explicit nulls even for non-nullable properties. Repair
        // collection roots before migrations or runtime code enumerates them.
        List<T> RestoreList<T>(List<T>? value)
        {
            if (value is null) { shouldSave = true; return []; }
            shouldSave |= value.RemoveAll(item => item is null) > 0;
            return value;
        }
        this.RecentSightings = RestoreList(this.RecentSightings);
        this.SightingsInbox = RestoreList(this.SightingsInbox);
        this.ZoneSnapshots = RestoreList(this.ZoneSnapshots);
        this.FateProgress = RestoreList(this.FateProgress);
        this.FateCompletions = RestoreList(this.FateCompletions);
        this.ZoneRankPaces = RestoreList(this.ZoneRankPaces);
        this.FarmingProfiles = RestoreList(this.FarmingProfiles).Where(p => !string.IsNullOrWhiteSpace(p.Id)
            && !string.IsNullOrWhiteSpace(p.Name) && p.PlanJson is { Length: <= 128000 }).Take(30).ToList();
        this.CharacterFarmingProfiles ??= [];
        this.LearningDatabase = RestoreList(this.LearningDatabase);
        this.FateCompletionPatterns = RestoreList(this.FateCompletionPatterns);
        if (this.FarmingRun is null) { this.FarmingRun = new(); shouldSave = true; }
        if (this.ChocoboCompanion is null) { this.ChocoboCompanion = new(); shouldSave = true; }
        if (this.GilSession is null) { this.GilSession = new(); shouldSave = true; }
        if (this.ProgressKeyToItemId is null) { this.ProgressKeyToItemId = []; shouldSave = true; }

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
            this.BossModRotationPresetName = this.BossModRotationPresetName?.Trim() ?? string.Empty;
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

        if (this.Version < 29)
        {
            // Introduced ProcessorCoreLimit setting (0 = auto)
            this.ProcessorCoreLimit = 0;
            this.Version = 29;
            shouldSave = true;
        }

        if (this.Version < 30)
        {
            this.EncryptActivityJournal = false;
            this.ActivityJournalRetentionHours = 12;
            this.Version = 30;
            shouldSave = true;
        }

        if (this.Version < 31)
        {
            this.DisableApplyFeature = false;
            this.Version = 31;
            shouldSave = true;
        }

        if (this.Version < 32)
        {
            // Upgrading settings must preserve a user's stopped automation state.
            this.Version = 32;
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

        var normalizedBossModPreset = this.BossModCombatPresetName?.Trim() ?? string.Empty;
        if (!string.Equals(this.BossModCombatPresetName, normalizedBossModPreset, StringComparison.Ordinal))
        {
            this.BossModCombatPresetName = normalizedBossModPreset;
            shouldSave = true;
        }

        var normalizedBossModRotationPreset = this.BossModRotationPresetName?.Trim() ?? string.Empty;
        if (!string.Equals(this.BossModRotationPresetName, normalizedBossModRotationPreset, StringComparison.Ordinal))
        {
            this.BossModRotationPresetName = normalizedBossModRotationPreset;
            shouldSave = true;
        }

        var canonicalBossModEnabled = this.CombatEngine == CombatEngineKind.BossModReborn;
        if (this.EnableBossModCombatEngine != canonicalBossModEnabled)
        {
            this.EnableBossModCombatEngine = canonicalBossModEnabled;
            shouldSave = true;
        }

        if (this.Version < 33)
        {
            this.FateCompletionPatterns = this.FateCompletionPatterns.Distinct(StringComparer.Ordinal).ToList();
            this.Version = 33;
            shouldSave = true;
        }

        if (this.Version < 34)
        {
            this.ChocoboCompanion ??= new();
            this.ChocoboCompanion.Stance = this.FarmingRun.ChocoboStance switch
            { 1 => CompanionStance.Free, 2 => CompanionStance.Defender, 3 => CompanionStance.Attacker, 4 => CompanionStance.Healer, _ => CompanionStance.Automatic };
            this.Version = 34;
            shouldSave = true;
        }

        if (this.Version < 35) { this.UseFarmingDashboard = false; this.UseModernWorkspace = true; this.UseControlPanelMode = false; this.Version = 35; shouldSave = true; }
        if (this.Version < 36)
        {
            this.CombatEngine = CombatEngineKind.AdaptiveHybrid;
            this.Version = 36;
            shouldSave = true;
        }
        if (this.Version < 37)
        {
            this.FarmingRun.TradeThreshold = 1500;
            this.FarmingRun.StopAfterTrading = false;
            this.Version = 37;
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
    public FateCompletionRating Rating { get; set; }
    public string DetectionSource { get; set; } = string.Empty;
}

public enum FateCompletionRating
{
    Unknown = 0,
    Bronze = 1,
    Silver = 2,
    Gold = 3,
}


