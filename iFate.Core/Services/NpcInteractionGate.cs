namespace iFate.Services;

public enum NpcInteractionStep { Wait, Target, Interact, Exhausted }

/// <summary>Target confirmation and readiness/opening waits on the existing FATE decision path.</summary>
public sealed class NpcInteractionGate
{
    private ulong target;
    private DateTime targetRequested, readySince, nextAttempt;
    public int Attempts { get; private set; }
    public ulong LastResult { get; private set; }
    public DateTime LastAcceptedUtc { get; private set; }
    public bool OwnsDialogue(DateTime now) => this.LastResult != 0 && now >= this.LastAcceptedUtc && now - this.LastAcceptedUtc <= TimeSpan.FromSeconds(30);
    public void Reset()
    { this.target = this.LastResult = 0; this.Attempts = 0; this.LastAcceptedUtc = this.targetRequested = this.readySince = this.nextAttempt = default; }
    public NpcInteractionStep Observe(ulong id, bool targeted, bool ready, DateTime now)
    {
        if (this.target != id) { this.Reset(); this.target = id; }
        if (id == 0 || this.Attempts >= 3) return NpcInteractionStep.Exhausted;
        if (now < this.nextAttempt) return NpcInteractionStep.Wait;
        if (!ready)
        {
            if (this.readySince == default) this.readySince = now;
            if (now - this.readySince >= TimeSpan.FromSeconds(10)) this.Reject(now);
            return this.Attempts >= 3 ? NpcInteractionStep.Exhausted : NpcInteractionStep.Wait;
        }
        this.readySince = default;
        if (targeted) { this.targetRequested = default; return NpcInteractionStep.Interact; }
        if (this.targetRequested == default) { this.targetRequested = now; return NpcInteractionStep.Target; }
        if (now - this.targetRequested >= TimeSpan.FromMilliseconds(500)) this.Reject(now);
        return this.Attempts >= 3 ? NpcInteractionStep.Exhausted : NpcInteractionStep.Wait;
    }
    private void Reject(DateTime now)
    { ++this.Attempts; this.targetRequested = this.readySince = default; this.nextAttempt = now.AddSeconds(1); }
    public void Interacted(ulong result, DateTime now)
    {
        ++this.Attempts; this.LastResult = result;
        if (result != 0) this.LastAcceptedUtc = now;
        this.nextAttempt = now.AddSeconds(result == 0 ? 1 : 2.5);
    }
}
