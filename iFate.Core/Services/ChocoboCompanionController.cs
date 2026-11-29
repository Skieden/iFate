namespace iFate.Services;

public enum CompanionStance { Automatic, Free, Healer, Defender, Attacker, Unchanged }
public sealed class ChocoboCompanionSettings
{
    public bool Enabled { get; set; } = true;
    public bool AutoSummon { get; set; } = true;
    public bool AutoRenew { get; set; } = true;
    public bool AutoResummon { get; set; } = true;
    public int RenewalMinutes { get; set; } = 5;
    public CompanionStance Stance { get; set; }
    public CompanionStance TankStance { get; set; } = CompanionStance.Healer;
    public CompanionStance DamageStance { get; set; } = CompanionStance.Healer;
    public CompanionStance HealerStance { get; set; } = CompanionStance.Attacker;
    public int LowStock { get; set; } = 5;
    public bool Notifications { get; set; } = true;
    public bool BetweenFates { get; set; } = true;
    public bool WhileWaiting { get; set; } = true;
}

/// <summary>Request acknowledgement is deliberately separate from observed summon success.</summary>
public sealed class ChocoboCompanionController
{
    private DateTime pendingUntil;
    private DateTime retryAfter;
    private float beforeDuration;
    private int attempts;
    private bool seenActive;
    public bool Pending => this.pendingUntil != default;
    public string BlockedReason { get; private set; } = "Stopped";
    public DateTime LastSuccess { get; private set; }
    public bool ShouldUse(ChocoboCompanionSettings settings, bool running, bool permitted, bool active,
        float duration, int greens, DateTime now)
    {
        this.seenActive |= active;
        if (this.Pending)
        {
            if (active && duration > this.beforeDuration + 5)
            { this.pendingUntil = default; this.attempts = 0; this.LastSuccess = now; this.retryAfter = now.AddSeconds(15); }
            else if (now < this.pendingUntil) { this.BlockedReason = "Waiting for native summon/duration confirmation"; return false; }
            else { this.pendingUntil = default; this.BlockedReason = "Summon was not confirmed; retry delayed"; this.retryAfter = now.AddSeconds(30); }
        }
        if (!running || !settings.Enabled) { this.BlockedReason = "Stopped"; return false; }
        if (!permitted) { this.BlockedReason = "Companion action restricted"; return false; }
        if (greens <= 0) { this.BlockedReason = "No Gysahl Greens"; return false; }
        if (now < this.retryAfter) { this.BlockedReason = "Item cooldown / retry delay"; return false; }
        if (this.attempts >= 3) { this.BlockedReason = "Three unconfirmed requests; retry after zone change or restart"; return false; }
        if (active && (!settings.AutoRenew || duration >= Math.Clamp(settings.RenewalMinutes, 1, 29) * 60))
        { this.BlockedReason = "Duration sufficient"; return false; }
        if (!active && (!settings.AutoSummon || this.seenActive && !settings.AutoResummon))
        { this.BlockedReason = "Automatic summon/resummon disabled"; return false; }
        this.BlockedReason = "Ready";
        return true;
    }
    public void Requested(bool accepted, float duration, DateTime now)
    {
        this.attempts++;
        this.retryAfter = now.AddSeconds(30);
        this.beforeDuration = duration;
        // Even a false return can race a game update. Never immediately send another item request.
        this.pendingUntil = now.AddSeconds(15);
        this.BlockedReason = accepted ? "Waiting for confirmation" : "Item request rejected; awaiting state before retry";
    }
    public void Reset() { this.pendingUntil = default; this.attempts = 0; this.retryAfter = default; this.seenActive = false; this.BlockedReason = "Stopped"; }
    public static CompanionStance Desired(ChocoboCompanionSettings settings, byte role)
        => settings.Stance != CompanionStance.Automatic ? settings.Stance : role switch
        { 1 => settings.TankStance, 4 => settings.HealerStance, _ => settings.DamageStance };
}
