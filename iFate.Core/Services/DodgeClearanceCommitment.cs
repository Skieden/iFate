namespace iFate.Services;

public sealed class DodgeClearanceCommitment
{
    private ulong source;
    private uint action;
    private float elapsed;
    private bool active;
    public float Clearance { get; private set; }
    public void Reset() => this.active = false;
    public float ForCast(ulong sourceId, uint actionId, float castElapsed, Func<float> random)
    {
        if (!this.active || this.source != sourceId || this.action != actionId || castElapsed + .2f < this.elapsed)
        {
            this.Clearance = SidestepPolicy.Clearance(random());
            this.source = sourceId; this.action = actionId; this.active = true;
        }
        this.elapsed = castElapsed;
        return this.Clearance;
    }
}
