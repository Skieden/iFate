using System.Numerics;

namespace iFate.Services;

public sealed class NpcApproachRecovery
{
    private ulong target;
    private DateTime started, progressed;
    private Vector3 lastPosition;
    public int Attempts { get; private set; }
    public bool Exhausted => this.Attempts >= 3;
    public List<Vector3> Rejected { get; } = [];
    public void Reset() { this.target = 0; this.started = this.progressed = default; this.Attempts = 0; this.Rejected.Clear(); }
    public bool Observe(ulong id, Vector3 position, DateTime now)
    {
        if (this.target != id) { this.Reset(); this.target = id; }
        if (this.started == default) { this.started = this.progressed = now; this.lastPosition = position; }
        if (Vector3.DistanceSquared(position, this.lastPosition) >= .25f) { this.lastPosition = position; this.progressed = now; }
        return now - this.started >= TimeSpan.FromSeconds(60) || now - this.progressed >= TimeSpan.FromSeconds(5);
    }
    public void Reject(Vector3 destination, DateTime now)
    { this.Rejected.Add(destination); ++this.Attempts; this.started = this.progressed = now; }
    public bool Allows(Vector3 point) => this.Rejected.All(p => Vector3.DistanceSquared(p, point) >= .64f);
}
