namespace iFate.Services;

public sealed class CompanionStanceRequest
{
    private uint command;
    private DateTime deadline;
    public bool Pending { get; private set; }
    public string Status { get; private set; } = "Choose a stance to apply it now";
    public void Begin(uint command, DateTime now)
    { this.command = command; this.deadline = now.AddSeconds(5); this.Pending = true; this.Status = "Stance command sent; waiting for game confirmation"; }
    public void Observe(uint actual, bool active, DateTime now)
    {
        if (!this.Pending) return;
        if (active && actual == this.command) { this.Pending = false; this.Status = "Stance confirmed by the game"; }
        else if (!active || now >= this.deadline) { this.Pending = false; this.Status = "Stance change was not confirmed; select again to retry"; }
    }
    public void Clear(string status) { this.Pending = false; this.Status = status; }
}
