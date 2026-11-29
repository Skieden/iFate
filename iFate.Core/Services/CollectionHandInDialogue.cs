namespace iFate.Services;

public enum HandInDialogueResult { Waiting, Confirmed, Retry, TimedOut }

public sealed class CollectionHandInDialogue
{
    public bool Active { get; private set; }
    public bool ItemsAccepted { get; private set; }
    private int before;
    private DateTime started;
    private DateTime lastDialog;
    private bool sawDialog;
    public void Begin(int held, DateTime now)
    {
        this.Active = true; this.ItemsAccepted = false; this.before = held;
        this.started = this.lastDialog = now; this.sawDialog = false;
    }
    public void Reset() { this.Active = this.ItemsAccepted = false; }
    public HandInDialogueResult Observe(int held, bool dialogOpen, DateTime now)
    {
        if (!this.Active) return HandInDialogueResult.Retry;
        this.ItemsAccepted |= held < this.before;
        if (dialogOpen) { this.lastDialog = now; this.sawDialog = true; }
        if (this.ItemsAccepted && !dialogOpen && now - this.lastDialog >= TimeSpan.FromSeconds(2))
            return HandInDialogueResult.Confirmed;
        if (now - this.started >= TimeSpan.FromSeconds(20)) return HandInDialogueResult.TimedOut;
        if (!dialogOpen && !this.ItemsAccepted && now - this.lastDialog >= TimeSpan.FromSeconds(this.sawDialog ? 2 : 2.5))
            return HandInDialogueResult.Retry;
        return HandInDialogueResult.Waiting;
    }
}
