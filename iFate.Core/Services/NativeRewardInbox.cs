using System.Text.Json;

namespace iFate.Services;

public sealed class NativeRewardDelivery
{
    public NativeFateReward Reward { get; set; }
    public int Attempts { get; set; }
}
public sealed class NativeRewardInboxState
{
    public List<NativeRewardDelivery> Pending { get; set; } = [];
    public List<NativeFateReward> Committed { get; set; } = [];
}

/// <summary>A durable receipt queue. Only a successful consumer and journal save acknowledge a reward.</summary>
public sealed class NativeRewardInbox
{
    private readonly Action<NativeRewardInboxState> save;
    private readonly NativeRewardInboxState state;
    public NativeRewardInbox(NativeRewardInboxState state, Action<NativeRewardInboxState> save)
    { this.state = state; this.save = save; state.Pending ??= []; state.Committed ??= []; }
    public static NativeRewardInbox Open(string path)
    {
        // Unreadable evidence is never silently replaced by an empty journal.
        var state = File.Exists(path) ? JsonSerializer.Deserialize<NativeRewardInboxState>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Native reward journal is empty") : new();
        return new(state, data => AtomicFile.WriteAllText(path, JsonSerializer.Serialize(data)));
    }
    private static bool Same(NativeFateReward a, NativeFateReward b)
        => a.Character == b.Character && a.Zone == b.Zone && a.FateId == b.FateId
            && Math.Abs((a.ReceivedUtc - b.ReceivedUtc).TotalSeconds) < 60;
    public bool Enqueue(NativeFateReward reward)
    {
        if (reward.Character == 0 || reward.Zone == 0 || reward.FateId == 0 || !reward.Success || reward.Medal != 0
            || this.state.Pending.Any(p => Same(p.Reward, reward)) || this.state.Committed.Any(p => Same(p, reward))) return false;
        if (this.state.Pending.Count >= 256) throw new InvalidOperationException("Native reward journal needs review: 256 pending receipts");
        var entry = new NativeRewardDelivery { Reward = reward };
        this.state.Pending.Add(entry);
        try { this.save(this.state); }
        catch { this.state.Pending.Remove(entry); throw; }
        return true;
    }
    public bool HasPending(ulong character) => this.state.Pending.Any(p => p.Reward.Character == character && p.Attempts < 3);
    public int ReviewCount => this.state.Pending.Count(p => p.Attempts >= 3);
    public void RetryReviewed(ulong character)
    {
        var entries = this.state.Pending.Where(p => p.Reward.Character == character && p.Attempts >= 3).ToArray();
        foreach (var entry in entries) entry.Attempts = 0;
        try { this.save(this.state); }
        catch { foreach (var entry in entries) entry.Attempts = 3; throw; }
    }
    public bool DeliverOne(ulong character, Action<NativeFateReward> consume)
    {
        var entry = this.state.Pending.FirstOrDefault(p => p.Reward.Character == character && p.Attempts < 3);
        if (entry is null) return false;
        ++entry.Attempts;
        try { this.save(this.state); }
        catch { --entry.Attempts; throw; }
        consume(entry.Reward);
        this.state.Pending.Remove(entry); this.state.Committed.Add(entry.Reward);
        var removed = this.state.Committed.Count > 256 ? this.state.Committed[0] : (NativeFateReward?)null;
        if (removed.HasValue) this.state.Committed.RemoveAt(0);
        try { this.save(this.state); }
        catch
        {
            this.state.Committed.Remove(entry.Reward);
            if (removed.HasValue) this.state.Committed.Insert(0, removed.Value);
            this.state.Pending.Add(entry); throw;
        }
        return true;
    }
}
