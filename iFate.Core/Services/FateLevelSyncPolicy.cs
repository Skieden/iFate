namespace iFate.Services;

public static class FateLevelSyncPolicy
{
    // Check the effective character level, not an old completion flag or retry count.
    public static bool IsConfirmed(int effectiveLevel, int maximumLevel)
        => effectiveLevel > 0 && maximumLevel > 0 && effectiveLevel <= maximumLevel;
    // Sync is a level state, not a position: the client keeps a synced level briefly outside the
    // ring, so combat must not be paused just because the player stepped over the edge.
    public static bool IsConfirmed(int naturalLevel, int effectiveLevel, int maximumLevel, uint expectedFate, uint currentFate, uint syncedFate)
        => expectedFate != 0
            && IsConfirmed(effectiveLevel, maximumLevel)
            && naturalLevel > 0 && (naturalLevel <= maximumLevel || syncedFate == expectedFate);

    public static double RetrySeconds(int attempts) => attempts switch { <= 0 => 2, 1 => 2, 2 => 4, 3 => 8, _ => 15 };
}

