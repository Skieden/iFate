using System.Text.Json.Nodes;
using iFate.Services;
using Xunit;

public sealed class FarmingParityTests
{
    [Fact] public void DutyTicketsCannotSurviveStopCharacterChangeOrNewDuty()
    {
        var tickets = new DutyReturnTicket();
        var first = tickets.Arm(123);
        Assert.True(tickets.Matches(first, 123));
        Assert.False(tickets.Matches(first, 456)); Assert.False(tickets.Matches(first, 0));
        tickets.Cancel(); Assert.False(tickets.Matches(first, 123));
        var next = tickets.Arm(123);
        Assert.False(tickets.Matches(first, 123)); Assert.True(tickets.Matches(next, 123));
    }

    [Theory]
    [InlineData(10, 4, 1, true)] [InlineData(20, 5, 1, true)]
    [InlineData(20, 4, 2, false)] [InlineData(20, 5, 2, false)]
    public void GroupExclusionsMatchOnlyTheirScope(uint territory, uint expansion, int type, bool expected)
    {
        FateTypeBlacklistGroup[] groups = [new() { Scope = FateBlacklistScope.Territory, Id = 10, Types = [1, 2] },
            new() { Scope = FateBlacklistScope.Expansion, Id = 5, Types = [1] }];
        Assert.Equal(expected, FarmingParityPolicy.Excluded(groups, territory, expansion, type));
    }

    [Fact] public void ExplicitGatherLimitsDoNotConstrainRetainedAttackersOrDefaultGathering()
    {
        GatheringEnemy[] contacts = [new(1, true, 2), new(2, false, 20), new(3, false, 150)];
        var now = DateTime.UtcNow;
        var capped = new TankGatheringController();
        Assert.Equal(0ul, capped.Observe(contacts, true, false, 1, .3f, .7f, now, 15));
        Assert.Equal(TankPullPhase.Burning, capped.Phase);
        var counted = new TankGatheringController();
        Assert.Equal(0ul, counted.Observe(contacts, true, false, 1, .3f, .7f, now, maximumCount: 1));
        var unlimited = new TankGatheringController();
        Assert.Equal(2ul, unlimited.Observe(contacts, true, false, 1, .3f, .7f, now));
        Assert.Equal(3ul, unlimited.Observe([new(1, true, 2), new(3, false, 150)], true, false, 1, .3f, .7f, now));
    }

    [Theory]
    [InlineData(.2f, .9f, .01f, .01f, 3, true)]
    [InlineData(.9f, .9f, .01f, .01f, 3, false)]
    [InlineData(.2f, .4f, .01f, .01f, 3, false)]
    [InlineData(.2f, .9f, .4f, .01f, 3, false)]
    [InlineData(.2f, .9f, .01f, .4f, 3, false)]
    [InlineData(.2f, .9f, .01f, .01f, 0, false)]
    public void FragmentedOrUnusableMapsAreRejected(float blocked, float largest, float tiny, float speckle, int count, bool expected)
        => Assert.Equal(expected, FarmingParityPolicy.SafeObstacleMap(blocked, largest, tiny, speckle, count));

    [Theory]
    [InlineData(4, 5, true, "None")] [InlineData(5, 5, true, "GapClose")]
    [InlineData(20, 5, true, "GapClose")] [InlineData(21, 5, true, "None")]
    [InlineData(10, 5, false, "None")] [InlineData(float.NaN, 5, true, "None")]
    public void ViperDashRequiresSafeTargetWithinConfiguredBand(float distance, int minimum, bool safe, string expected)
        => Assert.Equal(expected, FarmingParityPolicy.ViperDash(distance, minimum, safe));

    [Theory]
    [InlineData(true, 10, false, false, false, true)]
    [InlineData(false, 10, false, false, false, false)]
    [InlineData(true, 9, false, false, false, false)]
    [InlineData(true, 10, true, false, false, false)]
    [InlineData(true, 10, false, true, false, false)]
    [InlineData(true, 10, false, false, true, false)]
    public void HandinFallbackDoesNotRepeatOrReenterUncertainDialogue(bool enabled, int held, bool accepted, bool open, bool tried, bool expected)
        => Assert.Equal(expected, FarmingParityPolicy.AllowHandInFallback(enabled, held, accepted, open, tried));

    [Fact] public void PresetClonesPreserveUserStrategiesAndContainVerifiedHelpers()
    {
        const string original = """{"Name":"User","Modules":{"User.Custom":[{"Track":"Keep","Option":"Mine"}]}}""";
        var clone = JsonNode.Parse(IFateBossModPreset.Clone(original, "Session"))!;
        Assert.Equal("Session", clone["Name"]!.GetValue<string>());
        Assert.Equal("Mine", clone["Modules"]!["User.Custom"]![0]!["Option"]!.GetValue<string>());
        Assert.Equal("Hand-in", clone["Modules"]![IFateBossModPreset.FateHelper]![0]!["Track"]!.GetValue<string>());
        Assert.Equal("User", JsonNode.Parse(original)!["Name"]!.GetValue<string>());
        var bundled = IFateBossModPreset.Create();
        Assert.True(IFateBossModPreset.Contains(bundled, IFateBossModPreset.Module(41)));
        Assert.True(IFateBossModPreset.Contains(bundled, IFateBossModPreset.Module(21)));
        Assert.False(IFateBossModPreset.Contains(bundled, IFateBossModPreset.Module(36)));
        Assert.Equal(25, JsonNode.Parse(bundled)!["Modules"]!.AsObject().Count); // 21 jobs + four owned helpers.
        Assert.DoesNotContain("Reborn", bundled);
    }
}
