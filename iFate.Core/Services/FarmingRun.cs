namespace iFate.Services;

public enum FarmingFinishAction { Stop, ReturnHome, Logout, ReturnToInn, CloseGame }

public sealed partial class FarmingRunSettings
{
    public int FateLimit { get; set; }
    public int MinuteLimit { get; set; }
    public int LevelsToGain { get; set; }
    public uint GemstoneBalanceTarget { get; set; }
    public uint ItemGoalId { get; set; }
    public int ItemGoalQuantity { get; set; }
    public bool FinishTrackedCampaigns { get; set; }
    public FarmingFinishAction FinishAction { get; set; }
    public List<uint> Zones { get; set; } = [];
    public int EmptyZoneSeconds { get; set; } = 60;
    public int FatesPerZone { get; set; }
    public bool KeepTwistOfFate { get; set; } = true;
    public bool EconomyTravel { get; set; }
    public int MinimumSecondsLeft { get; set; }
    public int MaximumProgress { get; set; } = 99;
    public int MinimumLevel { get; set; }
    public int MaximumLevel { get; set; } = 100;
    public List<uint> BlacklistedFates { get; set; } = [];
    public List<FarmingGearset> Gearsets { get; set; } = [];
    public uint FoodItemId { get; set; }
    public uint MedicineItemId { get; set; }
    public bool PreferHqConsumables { get; set; } = true;
    public int RefreshBuffSeconds { get; set; } = 120;
    public bool RepairEnabled { get; set; }
    public int RepairAtPercent { get; set; } = 20;
    public int TradeThreshold { get; set; } = 1500;
    public FarmingNpc? RepairNpc { get; set; }
    public FarmingNpc? GemstoneVendor { get; set; }
    public List<FarmingTradeOrder> TradeOrders { get; set; } = [];
    public List<FarmingRunSummary> History { get; set; } = [];
}

public sealed record FarmingRunSummary(DateTime StartedUtc, DateTime EndedUtc, double ActiveSeconds, int Fates, string Result);

public sealed class FarmingNpc
{
    public uint BaseId { get; set; }
    public uint Zone { get; set; }
    public string Name { get; set; } = string.Empty;
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public int MenuIndex { get; set; }
}

public sealed class FarmingTradeOrder
{
    public uint ItemId { get; set; }
    public int TargetQuantity { get; set; } = 1;
}

public sealed class FarmingGearset
{
    public int Number { get; set; } = 1;
    public int LevelCap { get; set; } = 100;
}

/// <summary>Per-character, explicit-start session. Pausing excludes time; historical records never seed it.</summary>
public sealed class FarmingRun
{
    private readonly HashSet<string> completions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> recentCompletions = new(StringComparer.Ordinal);
    private DateTime? pauseStarted;
    private TimeSpan paused;
    public DateTime StartedUtc { get; }
    public ulong CharacterId { get; }
    public int StartLevel { get; }
    public int CompletedFates { get; private set; }
    public Dictionary<uint, int> CompletionsByZone { get; } = [];
    public bool IsPaused => this.pauseStarted.HasValue;
    public bool StopAfterCurrent { get; set; }

    public FarmingRun(DateTime now, ulong characterId, int level)
        => (this.StartedUtc, this.CharacterId, this.StartLevel) = (now, characterId, level);

    public TimeSpan Elapsed(DateTime now) => (this.pauseStarted ?? now) - this.StartedUtc - this.paused;

    public void ExcludeIdleTime(TimeSpan elapsed) { if (elapsed > TimeSpan.Zero) this.paused += elapsed; }

    public void SetPaused(bool value, DateTime now)
    {
        if (value && !this.pauseStarted.HasValue) this.pauseStarted = now;
        else if (!value && this.pauseStarted is { } start)
        { this.paused += now - start; this.pauseStarted = null; }
    }

    public bool RecordCompletion(string key, DateTime completedUtc, uint zone)
    {
        if (completedUtc < this.StartedUtc || this.IsPaused || string.IsNullOrWhiteSpace(key)
            || !this.completions.Add($"{key}:{completedUtc.Ticks}")) return false;
        if (this.recentCompletions.TryGetValue(key, out var recent) && Math.Abs((completedUtc - recent).TotalSeconds) < 60) return false;
        this.recentCompletions[key] = completedUtc;
        this.CompletedFates++;
        this.CompletionsByZone[zone] = this.CompletionsByZone.GetValueOrDefault(zone) + 1;
        return true;
    }

    public string? ReachedGoal(FarmingRunSettings settings, DateTime now, int level, uint gemstones, int itemCount)
    {
        if (settings.FateLimit > 0 && this.CompletedFates >= settings.FateLimit) return "FATE completion limit reached";
        if (settings.MinuteLimit > 0 && this.Elapsed(now).TotalMinutes >= settings.MinuteLimit) return "Run time limit reached";
        if (settings.LevelsToGain > 0 && level - this.StartLevel >= settings.LevelsToGain) return "Level gain target reached";
        if (settings.AutomaticGoal.Length == 0 && settings.GemstoneBalanceTarget > 0 && gemstones >= settings.GemstoneBalanceTarget) return "Gemstone balance target reached";
        if (settings.AutomaticGoal.Length == 0 && settings.ItemGoalId > 0 && settings.ItemGoalQuantity > 0 && itemCount >= settings.ItemGoalQuantity) return "Inventory item target reached";
        return null;
    }

    public static bool Accepts(FarmingRunSettings settings, uint fateId, int seconds, float progress, int level, bool waiting)
        => !settings.BlacklistedFates.Contains(fateId)
            && (waiting || seconds >= Math.Max(0, settings.MinimumSecondsLeft))
            && progress <= Math.Clamp(settings.MaximumProgress, 0, 100)
            && level >= Math.Max(0, settings.MinimumLevel)
            && level <= Math.Clamp(settings.MaximumLevel, 1, 100);
}
