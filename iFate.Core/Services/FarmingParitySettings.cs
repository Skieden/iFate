namespace iFate.Services;

public enum FateBlacklistScope { Expansion, Territory }
public sealed class FateTypeBlacklistGroup
{
    public FateBlacklistScope Scope { get; set; }
    public uint Id { get; set; }
    public List<int> Types { get; set; } = [];
}

public sealed partial class FarmingRunSettings
{
    public bool AutoRecoverCombat { get; set; } = true;
    public bool OptimizeFateClearSpeed { get; set; } = true;
    public bool AutoResumeAfterDuty { get; set; }
    public bool CollectionBossModFallback { get; set; } = true;
    public bool LimitGatherDistance { get; set; }
    public bool LimitGatherCount { get; set; }
    public List<FateTypeBlacklistGroup> TypeBlacklistGroups { get; set; } = [];
    public bool GenerateBossModObstacleMaps { get; set; }
    public bool LimitViperDashDistance { get; set; }
    public int ViperDashMinimumDistance { get; set; } = 5;
}

public static class FarmingParityPolicy
{
    public static bool Excluded(IEnumerable<FateTypeBlacklistGroup> groups, uint territory, uint expansion, int type)
        => groups.Any(g => (g.Scope == FateBlacklistScope.Territory ? g.Id == territory && territory != 0
            : g.Scope == FateBlacklistScope.Expansion && g.Id == expansion) && g.Types.Contains(type));

    public static bool SafeObstacleMap(float blocked, float largest, float tiny, float speckle, int components)
        => float.IsFinite(blocked) && float.IsFinite(largest) && float.IsFinite(tiny) && float.IsFinite(speckle)
        && blocked is >= 0 and < .85f && largest is >= .7f and <= 1 && tiny is >= 0 and <= .1f
        && speckle is >= 0 and <= .1f && components > 0;

    public static string ViperDash(float distance, int minimum, bool safe)
        => safe && float.IsFinite(distance) && distance >= Math.Clamp(minimum, 3, 15) && distance <= 20 ? "GapClose" : "None";

    public static bool AllowHandInFallback(bool enabled, int held, bool accepted, bool dialogueOpen, bool alreadyTried)
        => enabled && held >= 10 && !accepted && !dialogueOpen && !alreadyTried;
}

/// <summary>A duty-owned pause ticket. Manual stop, logout and every new arm invalidate old callbacks.</summary>
public sealed class DutyReturnTicket
{
    private long generation;
    private ulong character;
    public long Arm(ulong characterId) { this.character = characterId; return ++this.generation; }
    public void Cancel() { this.character = 0; ++this.generation; }
    public bool Matches(long ticket, ulong characterId) => characterId != 0 && this.character == characterId && this.generation == ticket;
}
