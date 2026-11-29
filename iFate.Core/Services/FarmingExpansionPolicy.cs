namespace iFate.Services;

public static class FarmingExpansionPolicy
{
    public const uint GreensItemId = 4868;
    public static int GreensQuantity(int owned, int target, uint gil, uint reserve, uint price, int capacity)
    {
        if (price == 0 || gil <= reserve || owned < 0) return 0;
        return (int)Math.Min(Math.Min(Math.Max(0, Math.Clamp(target, 1, 999) - owned), Math.Max(0, capacity)),
            Math.Min(99u, (gil - reserve) / price));
    }
    public static int NextInstance(int current, int count, IReadOnlySet<int> visited)
        => current < 1 || current > count || count > 9 ? 0
            : Enumerable.Range(1, count).Select(offset => (current - 1 + offset) % count + 1)
                .FirstOrDefault(instance => instance != current && !visited.Contains(instance));
}
