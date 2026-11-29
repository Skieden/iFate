namespace iFate.Services;

public readonly record struct NativeFateReward(uint FateId, uint Zone, uint Medal, bool Success, string Name, DateTime ReceivedUtc, ulong Character);
public sealed class NativeFateRewardGate
{
    private readonly Dictionary<(ulong Character, uint Zone, uint Fate), DateTime> seen = [];
    public bool Accept(NativeFateReward reward)
    {
        if (reward.Character == 0 || reward.FateId == 0 || reward.Zone == 0 || !reward.Success || reward.Medal != 0) return false;
        var key = (reward.Character, reward.Zone, reward.FateId);
        if (this.seen.TryGetValue(key, out var prior) && reward.ReceivedUtc - prior < TimeSpan.FromSeconds(60)) return false;
        foreach (var expired in this.seen.Where(p => reward.ReceivedUtc - p.Value > TimeSpan.FromMinutes(5)).Select(p => p.Key).ToArray()) this.seen.Remove(expired);
        this.seen[key] = reward.ReceivedUtc;
        return true;
    }
}
