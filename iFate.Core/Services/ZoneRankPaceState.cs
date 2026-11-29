namespace iFate.Services;

/// <summary>Saved per-character, per-zone server progress and gold-clear timing.</summary>
public sealed class ZoneRankPaceState
{
    public ulong Character { get; set; }
    public uint Zone { get; set; }
    public uint Current { get; set; }
    public uint Maximum { get; set; }
    public DateTime LastClearUtc { get; set; }
    public List<double> ClearIntervalsSeconds { get; set; } = [];
    public bool Provisional { get; set; } = true;

    public double GoldPerHour => this.ClearIntervalsSeconds is { Count: > 0 }
        && this.ClearIntervalsSeconds.All(s => double.IsFinite(s) && s > 0)
        ? 3600 / this.ClearIntervalsSeconds.Average() : 0;

    // Called only with an authoritative achievement reply. Repeated reads/reloads
    // neither move the timing baseline nor discard the last measured pace.
    public bool Observe(uint current, uint maximum, DateTime now)
    {
        if (maximum == 0 || current > maximum) return false;
        if (this.Maximum == maximum && this.Current == current) return false;
        this.ClearIntervalsSeconds ??= [];
        if (this.Maximum != 0 && current > this.Current)
        {
            var seconds = (now - this.LastClearUtc).TotalSeconds;
            if (seconds >= 10 && seconds <= 3600)
            {
                if (this.Provisional && this.ClearIntervalsSeconds.Count > 0)
                { this.ClearIntervalsSeconds.Clear(); this.Provisional = false; }
                this.ClearIntervalsSeconds.Add(seconds / (current - this.Current));
                while (this.ClearIntervalsSeconds.Count > 10) this.ClearIntervalsSeconds.RemoveAt(0);
            }
        }
        else if (this.Maximum != 0 && current < this.Current)
        { this.ClearIntervalsSeconds.Clear(); this.Provisional = true; }
        this.Current = current;
        this.Maximum = maximum;
        this.LastClearUtc = now;
        return true;
    }
}
