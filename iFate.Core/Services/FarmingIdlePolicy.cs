namespace iFate.Services;

public enum FarmingBreakActivity { IdleInCity, WanderInCity, SavedSpot }
public sealed partial class FarmingRunSettings
{
    public FarmingBreakActivity? BreakActivity { get; set; }
}
public static class FarmingIdlePolicy
{
    public static int EmptySecondsRemaining(DateTime? since, DateTime now, int seconds)
        => since is null ? Math.Clamp(seconds, 0, 300) : (int)Math.Ceiling(Math.Max(0,
            Math.Clamp(seconds, 0, 300) - Math.Max(0, (now - since.Value).TotalSeconds)));
    public static FarmingBreakActivity Activity(FarmingRunSettings settings)
        => settings.BreakActivity ?? (settings.IdleSpots.Count > 0 ? FarmingBreakActivity.SavedSpot
            : settings.WanderOnBreak ? FarmingBreakActivity.WanderInCity : FarmingBreakActivity.IdleInCity);
    public static int PickSpot(int count, int previous, int draw)
    {
        if (count <= 0) return -1;
        if (count == 1) return 0;
        if (previous < 0 || previous >= count) return Math.Clamp(draw, 0, count - 1);
        var selected = Math.Clamp(draw, 0, count - 2);
        return selected >= previous ? selected + 1 : selected;
    }
}
