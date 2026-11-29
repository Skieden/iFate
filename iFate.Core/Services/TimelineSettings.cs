namespace iFate.Services;
public sealed class CombatTimelineProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Imported timeline";
    public uint Territory { get; set; }
    public string Source { get; set; } = "";
    public List<TimelineReactionBinding> Reactions { get; set; } = [];
}
public sealed class TimelineReactionBinding
{
    public string Name { get; set; } = "";
    public uint JobId { get; set; }
    public bool Enabled { get; set; } = true;
    public FarmingReactionAction Action { get; set; }
    public string Special { get; set; } = "DefenseSingle";
    public int LeadSeconds { get; set; } = 5;
    public int DurationSeconds { get; set; } = 3;
}
public sealed class OccultJobRecovery
{
    public ulong Character { get; set; }
    public uint Territory { get; set; }
    public byte Original { get; set; }
    public byte Requested { get; set; }
    public byte Previous { get; set; }
}
public sealed partial class FarmingRunSettings
{
    public bool TimelinesEnabled { get; set; }
    public string SelectedTimelineId { get; set; } = "";
    public List<CombatTimelineProfile> Timelines { get; set; } = [];
    public OccultJobRecovery? OccultJobRecovery { get; set; }
    public bool OccultBuffUpkeep { get; set; }
    public bool OccultCollectCoffers { get; set; }
    public int OccultBuffRefreshSeconds { get; set; } = 300;
    public int OccultDetourMeters { get; set; } = 25;
}
