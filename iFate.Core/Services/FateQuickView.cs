using System.Numerics;

namespace iFate.Services;

public enum FateQuickSort { Recommended, BonusThenTime, Time, Progress, Distance, Level }

public sealed record FateQuickEntry(string Key, string Name, string Objective, int Level,
    bool HasBonus, int Priority, float Progress, long SecondsRemaining, float Distance,
    bool Waiting, long WaitingSeconds, float Bearing)
{
    public uint IconId { get; init; }
    public int HandInCount { get; init; }
}

public static class FateQuickView
{
    public static IReadOnlyList<FateQuickEntry> Sort(IEnumerable<FateQuickEntry> source, FateQuickSort sort, int limit)
    {
        // Waiting FATEs have no countdown; keep them after timed FATEs instead of treating 0 as urgent.
        var ordered = sort switch
        {
            FateQuickSort.BonusThenTime => source.OrderByDescending(f => f.HasBonus).ThenBy(f => f.Waiting).ThenBy(f => f.Waiting ? -f.WaitingSeconds : f.SecondsRemaining),
            FateQuickSort.Time => source.OrderBy(f => f.Waiting).ThenBy(f => f.Waiting ? -f.WaitingSeconds : f.SecondsRemaining),
            FateQuickSort.Progress => source.OrderByDescending(f => f.Progress),
            FateQuickSort.Distance => source.OrderBy(f => float.IsFinite(f.Distance) ? f.Distance : float.MaxValue),
            FateQuickSort.Level => source.OrderByDescending(f => f.Level),
            _ => source.OrderByDescending(f => f.Priority),
        };
        return ordered.ThenBy(f => f.Distance).ThenBy(f => f.Key, StringComparer.Ordinal).Take(Math.Clamp(limit, 1, 30)).ToArray();
    }

    public static string Timer(long seconds, bool waiting)
    {
        var span = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, 31536000));
        var text = span.TotalHours >= 1 ? $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}" : $"{span.Minutes}:{span.Seconds:00}";
        return waiting ? $"+{text}" : text;
    }

    // Screen angle: forward is up, right is right. FFXIV rotation 0 faces world +Z.
    public static float Bearing(Vector3 player, float rotation, Vector3 destination)
        => MathF.IEEERemainder(MathF.Atan2(destination.X - player.X, destination.Z - player.Z) - rotation, MathF.Tau);
}

public sealed class FateQuickObserver
{
    private readonly Dictionary<string, DateTime> waiting = new(StringComparer.Ordinal);
    private uint territory;
    private uint instance;
    private bool initialized;
    private bool hadFates;
    private bool hadForlorn;
    private DateTime emptySince;

    public (bool NewAfterQuiet, bool ForlornSpawned) Update(uint zone, IReadOnlyCollection<string> waitingKeys,
        bool hasFates, bool hasForlorn, DateTime now, TimeSpan quietPeriod, uint instance = 0)
    {
        if (!this.initialized || zone != this.territory || instance != this.instance)
        {
            this.waiting.Clear(); this.territory = zone; this.instance = instance; this.initialized = true;
            this.hadFates = hasFates; this.hadForlorn = hasForlorn; this.emptySince = now;
            foreach (var key in waitingKeys) this.waiting[key] = now;
            return (false, false); // Login/zoning is not a spawn notification.
        }
        var quietSpawn = hasFates && !this.hadFates && now - this.emptySince >= quietPeriod;
        var forlornSpawn = hasForlorn && !this.hadForlorn;
        if (this.hadFates && !hasFates) this.emptySince = now;
        this.hadFates = hasFates; this.hadForlorn = hasForlorn;
        var current = waitingKeys.ToHashSet(StringComparer.Ordinal);
        foreach (var key in this.waiting.Keys.Where(k => !current.Contains(k)).ToArray()) this.waiting.Remove(key);
        foreach (var key in waitingKeys) this.waiting.TryAdd(key, now);
        return (quietSpawn, forlornSpawn);
    }

    public long WaitingSeconds(string key, DateTime now)
        => this.waiting.TryGetValue(key, out var first) ? Math.Max(0, (long)(now - first).TotalSeconds) : 0;

    public void Reset() { this.initialized = false; this.waiting.Clear(); }
}
