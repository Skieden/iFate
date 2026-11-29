namespace iFate.Services;

public enum NpcDialogueStep { Idle, Waiting, Complete, TimedOut }

/// <summary>NPC opening/dialogue owns the encounter until dialogue closure has settled.</summary>
public sealed class NpcDialogueHandoff
{
    public ulong Owner { get; private set; }
    private DateTime started, lastVisible;
    private bool seen;
    public bool Active => this.Owner != 0;
    public void Begin(ulong owner, DateTime now)
    { this.Owner = owner; this.started = this.lastVisible = now; this.seen = false; }
    public void Reset() { this.Owner = 0; this.seen = false; }
    public NpcDialogueStep Observe(bool visible, DateTime now)
    {
        if (!this.Active) return NpcDialogueStep.Idle;
        if (visible) { this.seen = true; this.lastVisible = now; }
        if (!visible && now - this.lastVisible >= TimeSpan.FromSeconds(this.seen ? 2 : 2.5)) return NpcDialogueStep.Complete;
        return now - this.started >= TimeSpan.FromSeconds(30) ? NpcDialogueStep.TimedOut : NpcDialogueStep.Waiting;
    }
    public static bool IsInteractionNpc(uint entity, uint starter, uint objective, bool trackedStarter)
        => entity != 0 && (entity == starter || entity == objective || trackedStarter);
}
