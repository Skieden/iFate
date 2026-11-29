using iFate.Services;
using Xunit;
public sealed class CombatTimelineTests
{
    private static CombatTimeline Parse(string source)
    {
        var result = CombatTimelineParser.Parse(source);
        Assert.Empty(result.Errors); return Assert.IsType<CombatTimeline>(result.Timeline);
    }
    [Fact] public void ParsesLabelsDurationsHiddenEventsAndJson5Arrays()
    {
        var timeline = Parse("""
        hideall "marker"
        -2 "Prepare"
        0 "marker" InCombat { inGameCombat: '1', } window 0,1
        10.5 label "loop"
        11 "Raid hit" Ability { id: ["AB01", "AB02"], source: "Example.*", } duration 3 window 10,2 jump "loop"
        30 "Loop end" forcejump "loop"
        """);
        Assert.True(timeline.Entries[1].Hidden);
        Assert.Equal(10.5, timeline.Entries[2].Jump); Assert.Equal(3, timeline.Entries[2].Duration);
        Assert.Equal(10, timeline.Entries[2].Before); Assert.True(timeline.Entries[3].ForceJump);
        Assert.True(timeline.Entries[2].Matches(["21", "now", "id", "Example Boss", "AB02"], "", null));
        Assert.True(timeline.Entries[2].Matches(["22", "now", "id", "Example Boss", "AB01"], "", null));
        Assert.False(timeline.Entries[2].Matches(["21", "now", "id", "Example Boss", "AB03"], "", null));
    }
    [Theory]
    [InlineData("1 \"Mechanic\" unknown 5")]
    [InlineData("1 \"Mechanic\" jump \"missing\"")]
    [InlineData("1 \"Mechanic\" jump 2 forcejump 3")]
    [InlineData("1 \"Mechanic\" Ability { badField: \"x\" }")]
    [InlineData("1 \"Mechanic\" Ability { id: \"(\" }")]
    [InlineData("1 \"Mechanic\" duration -5")]
    [InlineData("1 \"Mechanic\" Ability { id: [] }")]
    [InlineData("1 \"Mechanic\" Ability { id: 'A' } sync /A/")]
    [InlineData("1 \"Mechanic\" sync /A/ Ability { id: 'A' }")]
    public void RejectsInvalidImportAsAWhole(string source)
    {
        var result = CombatTimelineParser.Parse(source);
        Assert.Null(result.Timeline); Assert.NotEmpty(result.Errors);
    }
    [Fact] public void CommentsAndEscapedStringsDoNotBreakRegexes()
    {
        var timeline = Parse("1 \"A # label\" Ability { source: \"Boss\\\\.One\" } # note\n2 \"Legacy\" sync /A\\/B/ window 20");
        Assert.True(timeline.Entries[0].Matches(["21", "now", "id", "Boss.One"], "", null));
        Assert.Equal(10, timeline.Entries[1].Before);
        Assert.True(timeline.Entries[1].Matches([], "", "A/B"));
    }
    [Fact] public void SyncWindowsJumpLoopsAndWipeResetFollowActualLogs()
    {
        var timeline = Parse("""
        0 "Start" InCombat { inGameCombat: "1" } window 0,1
        0 "Reset" ActorControl { command: "4000000F" } window 0,100000 jump 0
        10 "Phase" Ability { id: "AA" } window 5,5 jump 20
        30 "Loop" Ability { id: "BB" } window 5,5 jump 20
        """);
        var clock = new CombatTimelineClock(timeline);
        Assert.False(clock.Running);
        Assert.False(clock.Feed(["21", "now", "id", "Boss", "AA"], "", null, 100));
        Assert.True(clock.Feed(["260", "now", "0", "1"], "", null, 101));
        Assert.True(clock.Running); Assert.Equal(5, clock.Time(106));
        Assert.True(clock.Feed(["21", "now", "id", "Boss", "AA"], "", null, 106));
        Assert.Equal(20, clock.Time(106));
        var generation = clock.Generation;
        Assert.True(clock.Feed(["21", "now", "id", "Boss", "BB"], "", null, 116));
        Assert.Equal(20, clock.Time(116)); Assert.True(clock.Generation > generation);
        Assert.False(clock.Feed(["21", "now", "id", "Boss", "BB"], "", null, 116.01));
        Assert.True(clock.Feed(["33", "now", "instance", "4000000F"], "", null, 116.02));
        Assert.False(clock.Running); Assert.Equal(0, clock.Time(118));
    }
    [Fact] public void ForcejumpWorksWithoutLogsAndPreservesOverhang()
    {
        var clock = new CombatTimelineClock(Parse("0 \"Start\" InCombat { inGameCombat: \"1\" } window 0,1\n10 \"Loop\" Ability { id: \"AA\" } forcejump 2 window 2,3"));
        clock.Start(100); clock.Advance(111); Assert.Equal(3, clock.Time(111));
        Assert.True(clock.Feed(["21", "now", "id", "Boss", "AA"], "", null, 111)); Assert.Equal(2, clock.Time(111));
    }
    [Fact] public void OversizedInputsAreRejected()
        => Assert.Null(CombatTimelineParser.Parse(new string('x', 2_000_001)).Timeline);

    [Fact] public void ResetAllowsAnImmediateFreshSync()
    {
        var clock = new CombatTimelineClock(Parse("0 \"Start\" InCombat { inGameCombat: '1' } window 0,1"));
        Assert.True(clock.Feed(["260", "now", "0", "1"], "", null, 100));
        clock.Reset();
        Assert.True(clock.Feed(["260", "now", "0", "1"], "", null, 100.01));
    }
}
