using System.Text.Json;
using iFate.Services;
using Xunit;

public sealed class ZoneRankPaceStateTests
{
    private static readonly DateTime Start = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
    private static ZoneRankPaceState NewState() => new() { Character = 7, Zone = 816 };

    [Fact] public void EveryNewGoldUpdatesProgressAndEta()
    {
        var state = NewState();
        state.Observe(20, 66, Start);
        state.Observe(21, 66, Start.AddMinutes(5));
        var first = SharedFateRankEstimate.Calculate((int)state.Current, false, state.GoldPerHour);
        state.Observe(22, 66, Start.AddMinutes(10));
        var second = SharedFateRankEstimate.Calculate((int)state.Current, false, state.GoldPerHour);
        Assert.Equal(45, first.Remaining);
        Assert.Equal(44, second.Remaining);
        Assert.True(second.EstimatedTime < first.EstimatedTime);
        Assert.False(state.Provisional);
    }

    [Fact] public void ReloadAndRepeatedServerReplyPreserveProgressPaceAndBaseline()
    {
        var state = NewState();
        state.Observe(20, 66, Start);
        state.Observe(21, 66, Start.AddMinutes(5));
        var saved = JsonSerializer.Deserialize<ZoneRankPaceState>(JsonSerializer.Serialize(state))!;
        Assert.False(saved.Observe(21, 66, Start.AddMinutes(7)));
        Assert.Equal(state.GoldPerHour, saved.GoldPerHour);
        Assert.Equal(state.LastClearUtc, saved.LastClearUtc);
        saved.Observe(22, 66, Start.AddMinutes(10));
        Assert.Equal(12, saved.GoldPerHour);
        Assert.Equal(22u, saved.Current);
    }

    [Fact] public void LongBreakDoesNotEraseLearnedPace()
    {
        var state = NewState();
        state.Observe(20, 66, Start);
        state.Observe(21, 66, Start.AddMinutes(5));
        state.Observe(22, 66, Start.AddDays(1));
        Assert.Equal(12, state.GoldPerHour);
        state.Observe(23, 66, Start.AddDays(1).AddMinutes(6));
        Assert.Equal(10, state.GoldPerHour);
    }

    [Fact] public void CharacterAndZoneStatesRemainIndependent()
    {
        var first = NewState();
        var other = new ZoneRankPaceState { Character = 8, Zone = 816 };
        var zone = new ZoneRankPaceState { Character = 7, Zone = 817 };
        first.Observe(20, 66, Start);
        other.Observe(3, 66, Start);
        zone.Observe(5, 66, Start);
        first.Observe(21, 66, Start.AddMinutes(5));
        Assert.Equal(3u, other.Current);
        Assert.Equal(5u, zone.Current);
        Assert.Equal(0, other.GoldPerHour);
    }

    [Fact] public void InvalidRepliesAndDuplicateCountsDoNotCreateGoldSamples()
    {
        var state = NewState();
        Assert.False(state.Observe(10, 0, Start));
        Assert.False(state.Observe(67, 66, Start));
        state.Observe(20, 66, Start);
        Assert.False(state.Observe(20, 66, Start.AddMinutes(5)));
        Assert.Empty(state.ClearIntervalsSeconds);
    }

    [Fact] public void MultipleServerCreditsAndRankBoundaryAreHandled()
    {
        var state = NewState();
        state.Observe(4, 66, Start);
        state.Observe(6, 66, Start.AddMinutes(10));
        var rank = SharedFateRankEstimate.Calculate((int)state.Current, false, state.GoldPerHour);
        Assert.Equal(2, rank.Rank);
        Assert.Equal(60, rank.Remaining);
        Assert.Equal(12, state.GoldPerHour);
    }
}
