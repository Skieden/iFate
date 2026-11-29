namespace iFate.Services;

public readonly record struct GatheringEnemy(ulong Id, bool Engaged, float Distance, bool PullEligible = true);
public enum TankPullPhase { Disabled, Gathering, Burning }

/// <summary>Encounter-scoped observations, with bounded retries per enemy and no pack-size cap.</summary>
public sealed class TankGatheringController
{
    private readonly Dictionary<ulong, (int Failures, DateTime Until)> unreachable = [];
    private readonly HashSet<ulong> pack = [];
    private DateTime gatheringSince;
    public TankPullPhase Phase { get; private set; }
    public int Total { get; private set; }
    public int Engaged { get; private set; }
    public int Unreachable { get; private set; }
    public bool Emergency { get; private set; }
    public ulong Target { get; private set; }
    public ulong Observe(IReadOnlyList<GatheringEnemy> enemies, bool tank, bool boss, float hp,
        float stopHp, float resumeHp, DateTime now, float maximumDistance = 0, int maximumCount = 0)
    {
        var ids = enemies.Select(e => e.Id).ToHashSet();
        foreach (var id in this.unreachable.Keys.Where(id => !ids.Contains(id)).ToArray()) this.unreachable.Remove(id);
        this.Total = enemies.Count;
        this.Engaged = enemies.Count(e => e.Engaged);
        this.Unreachable = enemies.Count(e => this.IsExcluded(e.Id, now));
        if (hp <= stopHp) this.Emergency = true;
        else if (hp >= Math.Max(stopHp, resumeHp)) this.Emergency = false;
        this.pack.IntersectWith(ids);
        if (!tank || boss)
        { this.Phase = TankPullPhase.Disabled; this.pack.Clear(); this.gatheringSince = default; return this.Target = 0; }
        if (this.Phase == TankPullPhase.Burning && this.pack.Count > 0)
        {
            this.pack.UnionWith(enemies.Where(e => e.Engaged).Select(e => e.Id));
            return this.Target = 0;
        }
        if (this.Emergency)
        {
            this.pack.UnionWith(enemies.Where(e => e.Engaged).Select(e => e.Id));
            if (this.pack.Count > 0) this.Phase = TankPullPhase.Burning;
            return this.Target = 0;
        }
        if (this.Phase != TankPullPhase.Gathering)
        { this.Phase = TankPullPhase.Gathering; this.gatheringSince = now; }
        var pending = enemies.Where(e => e.PullEligible && !e.Engaged && !this.IsExcluded(e.Id, now)
            && (maximumDistance <= 0 || e.Distance <= maximumDistance)).ToArray();
        if (this.Engaged > 0 && (pending.Length == 0 || maximumCount > 0 && this.Engaged >= maximumCount
            || now - this.gatheringSince >= TimeSpan.FromSeconds(20)))
        {
            this.Phase = TankPullPhase.Burning;
            this.pack.UnionWith(enemies.Where(e => e.Engaged).Select(e => e.Id));
            return this.Target = 0;
        }
        return this.Target = pending.Any(e => e.Id == this.Target) ? this.Target
            : pending.OrderBy(e => e.Distance).Select(e => e.Id).FirstOrDefault();
    }
    public bool IsExcluded(ulong id, DateTime now)
        => this.unreachable.TryGetValue(id, out var state) && (state.Failures >= 3 || now < state.Until);
    public void Failed(ulong id, DateTime now)
    {
        this.unreachable.TryGetValue(id, out var state);
        this.unreachable[id] = (state.Failures + 1, now.AddSeconds(30));
        if (this.Target == id) this.Target = 0;
    }
}
