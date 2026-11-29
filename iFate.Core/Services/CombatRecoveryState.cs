namespace iFate.Services;

public enum RecoverableCombatProvider { BossMod, RotationSolver }
public enum CombatRecoveryAction { Retry, SwitchProvider, Pause }
public readonly record struct CombatRecoveryDecision(CombatRecoveryAction Action, DateTime RetryAt, int Failures);

/// <summary>Encounter-scoped retry budget; successful restarts do not erase repeated failures.</summary>
public sealed class CombatRecoveryState
{
    private readonly int[] failures = new int[2];
    public DateTime RetryAt { get; private set; }
    public bool Blocked { get; private set; }
    public string Reason { get; private set; } = "";
    public int Failures(RecoverableCombatProvider provider) => this.failures[(int)provider];
    public bool CanAttempt(DateTime now) => !this.Blocked && now >= this.RetryAt;
    public void Reset() { Array.Clear(this.failures); this.RetryAt = default; this.Blocked = false; this.Reason = ""; }
    public CombatRecoveryDecision Fail(RecoverableCombatProvider provider, DateTime now, string reason)
    {
        var count = ++this.failures[(int)provider];
        this.Reason = reason;
        var other = provider == RecoverableCombatProvider.BossMod ? RecoverableCombatProvider.RotationSolver : RecoverableCombatProvider.BossMod;
        var action = count <= 2 ? CombatRecoveryAction.Retry
            : this.Failures(other) <= 2 ? CombatRecoveryAction.SwitchProvider : CombatRecoveryAction.Pause;
        this.Blocked = action == CombatRecoveryAction.Pause;
        this.RetryAt = now.AddSeconds(count == 1 ? 2 : 5);
        return new(action, this.RetryAt, count);
    }
}
