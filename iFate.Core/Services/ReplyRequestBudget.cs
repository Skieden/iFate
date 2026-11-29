namespace iFate.Services;

/// <summary>Generation guards for one-shot native reply deadlines, not a repeating refresh.</summary>
public sealed class ReplyRequestBudget
{
    private long generation;
    public int Attempts { get; private set; }
    public bool TimedOut { get; private set; }
    public long Sent() { this.TimedOut = false; ++this.Attempts; return ++this.generation; }
    public void Complete() { ++this.generation; this.TimedOut = false; }
    public bool Timeout(long ticket)
    {
        if (ticket != this.generation) return false;
        ++this.generation;
        this.TimedOut = this.Attempts >= 3;
        return !this.TimedOut;
    }
}
