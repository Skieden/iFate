namespace iFate.Services;

public sealed class GilSessionCounter
{
    public ulong CharacterId { get; set; }
    public bool Initialized { get; set; }
    public uint LastBalance { get; set; }
    public long Gained { get; set; }
    public long Spent { get; set; }
    public DateTime StartedUtc { get; set; }
    public long Net => this.Gained - this.Spent;

    public bool Observe(ulong characterId, uint balance, DateTime now)
    {
        if (characterId == 0) return false;
        if (!this.Initialized || this.CharacterId != characterId)
        { this.Reset(characterId, balance, now); return true; }
        long delta = (long)balance - this.LastBalance;
        this.LastBalance = balance;
        if (delta > 0) this.Gained += delta;
        else if (delta < 0) this.Spent -= delta;
        return delta != 0;
    }

    public void Reset(ulong characterId, uint balance, DateTime now)
    {
        this.CharacterId = characterId; this.LastBalance = balance; this.StartedUtc = now;
        this.Gained = this.Spent = 0; this.Initialized = characterId != 0;
    }
}
