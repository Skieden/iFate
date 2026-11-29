namespace iFate.Services;

/// <summary>Counts completed FATEs between breaks; travel is part of the break, never active farming time.</summary>
public sealed class FarmingBreakClock
{
    private int baseline;
    public DateTime? StartedUtc { get; private set; }
    public DateTime? EndsUtc { get; private set; }
    public bool Active => this.StartedUtc.HasValue;
    public void EndEarly(DateTime now) { if (this.Active && now < this.EndsUtc) this.EndsUtc = now; }
    public bool Due(FarmingRunSettings settings, int completed)
        => settings.ScheduledBreaks && !this.Active && completed - this.baseline >= Math.Clamp(settings.FatesBeforeBreak, 1, 10000);
    public void Start(DateTime now, TimeSpan duration)
    {
        if (this.Active) return;
        this.StartedUtc = now;
        this.EndsUtc = now + (duration < TimeSpan.Zero ? TimeSpan.Zero : duration);
    }
    public TimeSpan Finish(DateTime now, int completed)
    {
        var elapsed = this.StartedUtc is { } start && now > start ? now - start : TimeSpan.Zero;
        this.StartedUtc = this.EndsUtc = null;
        this.baseline = completed;
        return elapsed;
    }
}
