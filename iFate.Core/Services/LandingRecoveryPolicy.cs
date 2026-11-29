using System.Numerics;
namespace iFate.Services;

public sealed class LandingRecoveryPolicy
{
    private DateTime progressUtc;
    private Vector3 position;
    public int Attempts { get; private set; }
    public bool Exhausted => this.Attempts >= 8;
    public bool NeedsAlternative(Vector3 current, DateTime now)
    {
        if (this.progressUtc == default || Vector3.DistanceSquared(current, this.position) >= .25f)
        { this.progressUtc = now; this.position = current; return false; }
        return !this.Exhausted && now - this.progressUtc >= TimeSpan.FromSeconds(5);
    }
    public void Attempted(DateTime now) { this.Attempts++; this.progressUtc = now; }
    public void Reset() { this.progressUtc = default; this.Attempts = 0; }
}
