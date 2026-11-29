using iFate.Services;
using Xunit;

public sealed class NativeFateRewardTests
{
    [Theory]
    [InlineData(0u, true, true)] [InlineData(1u, true, false)] [InlineData(2u, true, false)]
    [InlineData(0u, false, false)] [InlineData(3u, true, false)] [InlineData(4u, true, false)]
    public void OnlySuccessfulGoldRewardsCount(uint medal, bool success, bool expected)
        => Assert.Equal(expected, new NativeFateRewardGate().Accept(new(100, 816, medal, success, "Fate", DateTime.UtcNow, 7)));
    [Fact] public void SetupAndRefreshForSameRewardCountOnceButNextOccurrenceCounts()
    {
        var gate = new NativeFateRewardGate(); var now = DateTime.UtcNow;
        var reward = new NativeFateReward(100, 816, 0, true, "Fate", now, 7);
        Assert.True(gate.Accept(reward));
        Assert.False(gate.Accept(reward with { ReceivedUtc = now.AddSeconds(1) }));
        Assert.False(gate.Accept(reward with { ReceivedUtc = now.AddSeconds(8) }));
        Assert.True(gate.Accept(reward with { ReceivedUtc = now.AddMinutes(3) }));
    }
    [Fact] public void DifferentFatesCanCompleteAtTheSameTime()
    {
        var gate = new NativeFateRewardGate(); var now = DateTime.UtcNow;
        Assert.True(gate.Accept(new(100, 816, 0, true, "First", now, 7)));
        Assert.True(gate.Accept(new(101, 816, 0, true, "Second", now, 7)));
    }
    [Fact] public void ChatUpgradeAndNativeResultDoNotDoubleSessionCredit()
    {
        var now = DateTime.UtcNow; var run = new FarmingRun(now, 7, 74);
        Assert.True(run.RecordCompletion("816:fate:100", now.AddSeconds(10), 816));
        Assert.False(run.RecordCompletion("816:fate:100", now.AddSeconds(10), 816));
        Assert.Equal(1, run.CompletedFates);
    }
}
