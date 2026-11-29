namespace iFate.Services;

public sealed class StrategyApplicationState
{
    private string key = "";
    private DateTime retryAt;
    private int attempts;
    private bool applied;
    public bool Exhausted => !this.applied && this.attempts >= 3;
    public bool ShouldAttempt(string desired, DateTime now)
    {
        if (this.key != desired) { this.Reset(); this.key = desired; }
        return !this.applied && !this.Exhausted && now >= this.retryAt;
    }
    public void Complete(bool success, DateTime now)
    { this.applied = success; ++this.attempts; this.retryAt = now.AddSeconds(this.attempts == 1 ? 2 : 5); }
    public void Reset() { this.key = ""; this.retryAt = default; this.attempts = 0; this.applied = false; }
}
