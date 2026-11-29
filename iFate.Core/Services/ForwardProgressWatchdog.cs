using System.Numerics;

namespace iFate.Services;

/// <summary>
/// Run-level safety net: if automation is armed but nothing moves forward (position, zone, FATE progress,
/// target health or completions) for the limit, the run is recovered; repeated recoveries pause it.
/// </summary>
public sealed class ForwardProgressWatchdog(TimeSpan limit, int maxRecoveries, TimeSpan recoveryWindow)
{
    private readonly Queue<DateTime> recoveries = new();
    private DateTime since = DateTime.MinValue;
    private uint territory;
    private Vector3 position;
    private int completions = -1;
    private string fateKey = "";
    private int fateProgress = -1;
    private uint targetHp;

    public TimeSpan Limit => limit;
    public TimeSpan Stalled(DateTime now) => this.since == DateTime.MinValue ? TimeSpan.Zero : now - this.since;

    public void Reset(DateTime now) { this.since = now; this.completions = -1; }

    /// <summary>Returns true once no forward progress has been observed for the limit.</summary>
    public bool Observe(DateTime now, bool exempt, uint zone, Vector3 player, int completed, string activeFate, int progress, uint hp)
    {
        var moved = this.completions < 0 || completed != this.completions || zone != this.territory
            || Vector3.Distance(player, this.position) > 1.5f || !string.Equals(activeFate, this.fateKey, StringComparison.Ordinal)
            || progress != this.fateProgress || hp != this.targetHp;
        if (exempt || moved)
        {
            (this.since, this.territory, this.position, this.completions, this.fateKey, this.fateProgress, this.targetHp)
                = (now, zone, player, completed, activeFate, progress, hp);
            return false;
        }
        return now - this.since >= limit;
    }

    /// <summary>Records a recovery; false when the window budget is exhausted and the run should pause instead.</summary>
    public bool TryRecover(DateTime now)
    {
        while (this.recoveries.Count > 0 && now - this.recoveries.Peek() > recoveryWindow) this.recoveries.Dequeue();
        if (this.recoveries.Count >= maxRecoveries) return false;
        this.recoveries.Enqueue(now);
        this.Reset(now);
        return true;
    }
}
