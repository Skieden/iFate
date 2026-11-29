namespace iFate.Services;

public static class FarmingComparisonPolicies
{
    public static bool DeferBonus(bool enabled, bool bonus, float progress, long remaining, int minutes)
        => enabled && bonus && progress == 0 && remaining > Math.Clamp(minutes, 0, 30) * 60L;

    /// <summary>Equivalent picks: within 20% (+30y) of the best distance, 20 progress points and the same bonus state.</summary>
    public static bool RanksAlike(float bestDistance, float bestProgress, bool bestBonus, float distance, float progress, bool bonus)
        => bonus == bestBonus && Math.Abs(progress - bestProgress) <= 20f && distance <= bestDistance * 1.2f + 30f;

    public static bool AllowPull(float progress, int stopAt)
        => stopAt <= 0 || progress < Math.Clamp(stopAt, 1, 100);

    public static bool PartyElsewhere(uint current, IReadOnlyList<uint> territories)
        => territories.Count > 1 && (current == 0 || territories.Any(t => t == 0 || t != current));

    public static bool ArchiveOrder(List<FarmingTradeOrder> active, List<FarmingTradeOrder> archive, int index)
    {
        if (index < 0 || index >= active.Count || archive.Count >= 500 || active[index].ItemId == 0) return false;
        var order = active[index];
        archive.Add(new() { ItemId = order.ItemId, TargetQuantity = order.TargetQuantity });
        active.RemoveAt(index);
        return true;
    }

    public static bool RestoreOrder(List<FarmingTradeOrder> active, List<FarmingTradeOrder> archive, int index)
    {
        if (index < 0 || index >= archive.Count || active.Count >= 500 || archive[index].ItemId == 0
            || active.Any(o => o.ItemId == archive[index].ItemId)) return false;
        var order = archive[index];
        active.Add(new() { ItemId = order.ItemId, TargetQuantity = order.TargetQuantity });
        archive.RemoveAt(index);
        return true;
    }
}

public sealed class FarmingPlanProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Farming plan";
    public string PlanJson { get; set; } = "{}";
}

public sealed partial class FarmingRunSettings
{
    public bool PauseOnDutyReady { get; set; }
    public bool PauseWhenPartyElsewhere { get; set; }
    public bool KeepPartyZone { get; set; }
    public bool PreferPartyFateTargets { get; set; }
    public int PullStopAtProgress { get; set; }
    public List<FarmingTradeOrder> ArchivedTradeOrders { get; set; } = [];
    public bool FeedThavnairianOnion { get; set; }
    public bool ExtractEquippedMateria { get; set; }
    public int MateriaExtractionsPerRun { get; set; } = 3;
}
