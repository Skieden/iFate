namespace iFate.Services;

public readonly record struct BossModDamageStrategy(string Module, string Track, string Option);
public static class BossModDamagePolicy
{
    public static IReadOnlyList<BossModDamageStrategy> Plan(uint job, bool optimize, bool gathering, bool forlorn)
    {
        if (!optimize && !forlorn) return [];
        List<BossModDamageStrategy> result = [new("BossMod.Autorotation.MiscAI.AutoTarget", "Retarget", "Never")];
        var rotation = IFateBossModPreset.Module(job);
        if (rotation.Length == 0) return result;
        result.Add(new(rotation, "Targeting", forlorn ? "Manual" : "AutoPrimary"));
        if (!optimize) return result;
        // AOE asks the rotation to use AoE when beneficial, rather than forcing AoE on one enemy.
        result.Add(new(rotation, "AOE", job is 3 or 21 ? "AutoFinishCombo" : "AOE"));
        var buffs = gathering && !forlorn ? "Delay" : "Automatic";
        foreach (var track in job is 2 or 20 ? new[] { "RoF", "BH", "RoW" } : new[] { "Buffs" }) result.Add(new(rotation, track, buffs));
        return result;
    }
}
