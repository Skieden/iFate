namespace iFate.Services;

public sealed class CombatProgressWatchdog
{
    private DateTime lastProgress;
    private int progress = -1;
    private ulong? lastSequence;
    private readonly Dictionary<ulong, uint> health = [];
    public void Reset() { this.lastProgress = default; this.progress = -1; this.lastSequence = null; this.health.Clear(); }
    public bool Observe(DateTime now, int fateProgress, IReadOnlyList<(ulong Id, uint Hp)> targets, bool suspended, ulong? actionSequence = null)
    {
        if (suspended) { this.Reset(); return false; }
        var changed = this.lastProgress == default || fateProgress > this.progress;
        if (actionSequence.HasValue && this.lastSequence.HasValue && actionSequence != this.lastSequence) changed = true;
        this.lastSequence = actionSequence;
        foreach (var (id, hp) in targets)
        {
            if (this.health.TryGetValue(id, out var prior) && hp < prior) changed = true;
            // New targets and target switching do not erase a stall already in progress.
            this.health[id] = hp;
        }
        var ids = targets.Select(t => t.Id).ToHashSet();
        foreach (var id in this.health.Keys.Where(id => !ids.Contains(id)).ToArray()) this.health.Remove(id);
        this.progress = fateProgress;
        if (changed) this.lastProgress = now;
        if (now - this.lastProgress < TimeSpan.FromSeconds(30)) return false;
        this.Reset(); return true;
    }
}
