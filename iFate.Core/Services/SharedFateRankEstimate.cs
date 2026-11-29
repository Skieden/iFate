namespace iFate.Services;

public readonly record struct SharedFateRankEstimate(int Rank, int MaximumRank, int RankProgress,
    int RankRequirement, int Remaining, int RanksRemaining, TimeSpan? EstimatedTime)
{
    // Requirements are per rank: 6 + 60 (ShB/EW), 6 + 20 + 40 (DT).
    public static SharedFateRankEstimate Calculate(int total, bool dawntrail, double goldPerHour)
    {
        int[] thresholds = dawntrail ? [0, 6, 26, 66] : [0, 6, 66];
        total = Math.Clamp(total, 0, thresholds[^1]);
        var index = 0;
        while (index + 1 < thresholds.Length && total >= thresholds[index + 1]) index++;
        var complete = index == thresholds.Length - 1;
        var needed = complete ? 0 : thresholds[index + 1] - total;
        var hours = goldPerHour > 0 && double.IsFinite(goldPerHour) ? needed / goldPerHour : double.NaN;
        return new(index + 1, thresholds.Length, total - thresholds[index],
            complete ? 0 : thresholds[index + 1] - thresholds[index], needed, thresholds.Length - index - 1,
            !complete && double.IsFinite(hours) && hours < TimeSpan.MaxValue.TotalHours ? TimeSpan.FromHours(hours) : null);
    }
}
