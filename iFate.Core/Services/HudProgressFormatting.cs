namespace iFate.Services;

public readonly record struct HudProgressLine(string Label, string Details, float? Fraction);

public static class HudProgressFormatting
{
    public static HudProgressLine Companion(int rank, int stars, uint experience, uint required, bool available)
    {
        if (!available || rank is < 0 or > 20) return new("Chocobo · rank unavailable", "Companion progression is not loaded for the current character.", null);
        var cap = Math.Clamp(10 + stars, 10, 20);
        if (rank >= 20) return new("Chocobo · Rank 20/20 MAX", "Maximum companion rank reached.", 1);
        if (rank >= cap && experience == 0) return new($"Chocobo · Rank {rank}/20 · cap reached", $"Current rank cap {cap}. Feed a Thavnairian onion to unlock rank {cap + 1}.", null);
        if (required == 0) return new($"Chocobo · Rank {rank}/20 · XP {experience:N0}", $"Current rank cap {cap}; next-rank XP requirement unavailable.", null);
        return new($"Chocobo · Rank {rank}/20 · XP {Compact(experience)}/{Compact(required)} ({Math.Clamp((float)experience / required, 0, 1):P0})",
            $"Companion rank {rank}/20 · current cap {cap}. {experience:N0} / {required:N0} XP; {(experience < required ? required - experience : 0):N0} XP to rank {rank + 1}.",
            Math.Clamp((float)experience / required, 0, 1));
    }
    public static HudProgressLine Character(string job, int level, uint experience, uint required, bool available)
    {
        var title = $"{job} Lv.{level}".Trim();
        if (!available || level <= 0) return new(level > 0 ? title + " · XP loading" : "Character XP loading", "Waiting for current-character/job experience data.", null);
        if (required == 0) return new(title + " · XP —", "No XP requirement reported: the job is at its level cap or XP data is unavailable.", null);
        var fraction = Math.Clamp((float)experience / required, 0, 1);
        return new($"{title} · XP {Compact(experience)}/{Compact(required)} ({fraction:P0})",
            $"{experience:N0} / {required:N0} XP · {(required > experience ? required - experience : 0):N0} XP to the next level.", fraction);
    }

    public static HudProgressLine Rank(string zone, SharedFateRankEstimate? rank, string status, bool provisional)
    {
        if (rank is not { } value) return new($"{zone} · Rank —", status, null);
        if (value.RankRequirement <= 0 && value.Remaining == 0)
            return new($"{zone} · Rank {value.Rank}/{value.MaximumRank} MAX", "Maximum shared-FATE rank reached in this zone.", 1);
        var eta = value.EstimatedTime is { } time ? Eta(time) : "learning";
        return new($"{zone} · Rank {value.Rank}/{value.MaximumRank} · {value.RankProgress}/{value.RankRequirement} · {value.Remaining} left · {eta}{(provisional && value.EstimatedTime is not null ? "*" : "")}",
            $"Shared FATE rank {value.Rank}/{value.MaximumRank}: {value.RankProgress}/{value.RankRequirement} gold clears; {value.Remaining} to rank {value.Rank + 1}. {value.RanksRemaining} rank(s) remaining. "
            + (value.EstimatedTime is null ? "ETA needs confirmed gold-clear pace." : provisional ? "* First-clear ETA estimate." : "ETA uses this zone's recorded gold-clear pace.") + " " + status,
            value.RankRequirement > 0 ? Math.Clamp((float)value.RankProgress / value.RankRequirement, 0, 1) : null);
    }

    private static string Compact(uint value) => value >= 1_000_000 ? $"{value / 1_000_000d:0.##}m" : value >= 10_000 ? $"{value / 1_000d:0.#}k" : $"{value:N0}";
    private static string Eta(TimeSpan time)
    {
        if (time.TotalSeconds < 60) return $"{Math.Max(0, (long)Math.Ceiling(time.TotalSeconds))}s";
        var minutes = (long)Math.Ceiling(time.TotalMinutes);
        return minutes >= 60 ? $"{minutes / 60}h{minutes % 60:00}m" : $"{minutes}m";
    }
}
