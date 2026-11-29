namespace iFate.Services;
public static class FateLifecyclePolicy
{
    // Dalamud/FFXIVClientStructs FateState values, not inferred progress labels.
    public static bool CanRoute(byte state, float progress, long seconds)
        => state == 3 || (state == 4 && progress < 100 && seconds > 0);
    public static bool CanInferDisappearanceSuccess(byte state, float progress)
        => state is 4 or 5 or 7 && progress >= 95;
    public static string TimerLabel(bool preparing, long seconds)
        => preparing ? "Waiting to start" : FateDisplayMath.FormatTimeRemaining(Math.Max(0,seconds));
    public static string HistoricalTimerLabel(long seconds)
        => $"{FateDisplayMath.FormatTimeRemaining(Math.Max(0, seconds))} remaining when last seen";
}
