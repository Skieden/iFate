using iFate.Services;
using Xunit;
public sealed class FateLifecyclePolicyTests
{
    [Theory]
    [InlineData(3,0,0,true)]
    [InlineData(4,0,600,true)]
    [InlineData(4,99,30,true)]
    [InlineData(4,100,300,false)]
    [InlineData(4,50,0,false)]
    [InlineData(5,99,300,false)]
    [InlineData(7,100,300,false)]
    [InlineData(8,99,300,false)]
    [InlineData(2,0,300,false)]
    public void RoutesOnlyPreparingAndActiveFates(byte state,float progress,long seconds,bool expected)
        => Assert.Equal(expected,FateLifecyclePolicy.CanRoute(state,progress,seconds));
    [Fact] public void FailedHighProgressFateNeverCountsAsSuccess()
    {
        Assert.False(FateLifecyclePolicy.CanInferDisappearanceSuccess(8,99));
        Assert.False(FateLifecyclePolicy.CanInferDisappearanceSuccess(3,99));
        Assert.True(FateLifecyclePolicy.CanInferDisappearanceSuccess(7,100));
    }
    [Fact] public void UnstartedAndHistoricTimersHaveExplicitLabels()
    {
        Assert.Equal("Waiting to start",FateLifecyclePolicy.TimerLabel(true,0));
        Assert.Contains("when last seen",FateLifecyclePolicy.HistoricalTimerLabel(600));
    }
}
