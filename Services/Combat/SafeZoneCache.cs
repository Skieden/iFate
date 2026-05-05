using System.Numerics;

namespace iFate.Services.Combat;

/// <summary>
/// Spatial cache for computed danger values and safe positions.
/// Uses a grid-based approach for fast lookups.
/// </summary>
internal sealed class SafeZoneCache
{
    private readonly Dictionary<(long, long), SafeZoneCacheEntry> cache = new();
    private readonly float cellSize;
    private readonly TimeSpan entryLifetime;
    private Vector3 lastPlayerPosition = Vector3.Zero;
    private DateTime lastInvalidationCheck = DateTime.MinValue;

    public SafeZoneCache(float cellSize = 2.0f, float entryLifetimeSeconds = 1.0f)
    {
        this.cellSize = cellSize;
        this.entryLifetime = TimeSpan.FromSeconds(entryLifetimeSeconds);
    }

    /// <summary>
    /// Gets the cache key for a world position.
    /// </summary>
    private static (long x, long z) GetCellKey(Vector3 position, float cellSize)
    {
        return (
            (long)MathF.Floor(position.X / cellSize),
            (long)MathF.Floor(position.Z / cellSize));
    }

    /// <summary>
    /// Attempts to get a cached danger value for a position.
    /// </summary>
    public bool TryGetDangerValue(Vector3 position, out float dangerValue)
    {
        dangerValue = 0f;
        var key = GetCellKey(position, this.cellSize);

        if (this.cache.TryGetValue(key, out var entry) && entry.IsValid)
        {
            dangerValue = entry.DangerValue;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Caches a danger value for a position.
    /// </summary>
    public void CacheDangerValue(Vector3 position, float dangerValue)
    {
        var key = GetCellKey(position, this.cellSize);
        this.cache[key] = new SafeZoneCacheEntry
        {
            Position = position,
            DangerValue = dangerValue,
            ComputedAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Checks if a position is considered safe based on cached values.
    /// </summary>
    public bool IsSafe(Vector3 position, float threshold)
    {
        if (TryGetDangerValue(position, out var dangerValue))
        {
            return dangerValue < threshold;
        }
        return false; // Unknown = not safe
    }

    /// <summary>
    /// Invalidates cache entries based on player movement and events.
    /// Call periodically (e.g., every frame or every few frames).
    /// </summary>
    public void Update(Vector3 playerPosition, bool forceInvalidate = false)
    {
        var now = DateTime.UtcNow;

        // Throttle invalidation checks
        if ((now - this.lastInvalidationCheck).TotalMilliseconds < 100 && !forceInvalidate)
            return;

        this.lastInvalidationCheck = now;

        // Invalidate if player moved significantly (increased from 1.0f to 2.0f)
        var playerMoved = Vector3.DistanceSquared(playerPosition, this.lastPlayerPosition) > 4.0f;
        if (playerMoved || forceInvalidate)
        {
            InvalidateStaleEntries();
            this.lastPlayerPosition = playerPosition;
        }
    }

    /// <summary>
    /// Invalidates all entries near a specific position (e.g., when a new cast starts).
    /// </summary>
    public void InvalidateNear(Vector3 position, float radius)
    {
        var radiusSquared = radius * radius;
        var keysToRemove = new List<(long, long)>();

        foreach (var kvp in this.cache)
        {
            if (Vector3.DistanceSquared(kvp.Value.Position, position) <= radiusSquared)
            {
                keysToRemove.Add(kvp.Key);
            }
        }

        foreach (var key in keysToRemove)
        {
            this.cache.Remove(key);
        }
    }

    /// <summary>
    /// Clears all cached entries.
    /// </summary>
    public void Clear()
    {
        this.cache.Clear();
        this.lastPlayerPosition = Vector3.Zero;
    }

    /// <summary>
    /// Gets cache statistics for debugging.
    /// </summary>
    public CacheStatistics GetStatistics()
    {
        var total = this.cache.Count;
        var valid = this.cache.Values.Count(e => e.IsValid);
        var hitRate = total > 0 ? (float)valid / total : 0f;

        return new CacheStatistics(total, valid, hitRate);
    }

    private void InvalidateStaleEntries()
    {
        var now = DateTime.UtcNow;
        var staleKeys = this.cache
            .Where(kvp => now - kvp.Value.ComputedAt > this.entryLifetime)
            .Select(kvp => kvp.Key)
            .ToList();

        foreach (var key in staleKeys)
        {
            this.cache.Remove(key);
        }
    }
}

/// <summary>
/// Statistics for cache performance monitoring.
/// </summary>
public readonly record struct CacheStatistics(
    int TotalEntries,
    int ValidEntries,
    float HitRate)
{
    public override string ToString()
        => $"Cache: {ValidEntries}/{TotalEntries} valid ({HitRate:P0} hit rate)";
}
