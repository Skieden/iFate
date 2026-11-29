using System.Numerics;
using iFate.Services;
using Xunit;

public sealed class FateRuntimePolicyTests
{
    [Fact] public void AnEmptyZoneDoesNotNeedToBeScannedEveryRenderFrame()
    {
        var now = DateTime.UtcNow; var second = TimeSpan.FromSeconds(1);
        Assert.True(FateRuntimePolicy.RefreshDue(DateTime.MinValue, 0, uint.MaxValue, 1188, 1, now, second));
        Assert.False(FateRuntimePolicy.RefreshDue(now, 1188, 1, 1188, 1, now.AddMilliseconds(16), second));
        Assert.True(FateRuntimePolicy.RefreshDue(now, 1188, 1, 1188, 1, now.AddSeconds(1), second));
    }
    [Fact] public void ChangingInstancesInvalidatesSameZoneDetectionImmediately()
    {
        var now = DateTime.UtcNow;
        Assert.True(FateRuntimePolicy.RefreshDue(now, 1188, 1, 1188, 2, now.AddMilliseconds(16), TimeSpan.FromSeconds(1)));
        Assert.True(FateRuntimePolicy.RefreshDue(now, 1188, 1, 1190, 1, now.AddMilliseconds(16), TimeSpan.FromSeconds(1)));
        Assert.True(FateRuntimePolicy.RefreshDue(now, 1188, 1, 1188, 1, now.AddMinutes(-1), TimeSpan.FromSeconds(1)));
    }
    [Theory]
    [InlineData(false, true, true, false, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, true, true, true, false)]
    [InlineData(true, true, true, false, true)]
    public void LoadingLogoutMissingActorsAndDeathSuspendAutomation(bool logged, bool loaded, bool actor, bool loading, bool dead)
        => Assert.False(FateRuntimePolicy.CanTick(logged, loaded, actor, loading, dead));

    [Fact] public void HealthyPlayerResumesAutomation()
        => Assert.True(FateRuntimePolicy.CanTick(true, true, true, false, false));

    [Fact] public void CombatReplanningDoesNotAdoptForeignPathsOrReactToSmallTargetJitter()
    {
        Assert.False(FateRuntimePolicy.ShouldReplaceCombatPath(false, true, Vector3.Zero, new Vector3(10), true));
        Assert.False(FateRuntimePolicy.ShouldReplaceCombatPath(true, true, Vector3.Zero, Vector3.UnitX, false));
        Assert.True(FateRuntimePolicy.ShouldReplaceCombatPath(true, true, Vector3.Zero, Vector3.UnitX, true));
        Assert.True(FateRuntimePolicy.ShouldReplaceCombatPath(true, true, Vector3.Zero, new Vector3(4, 0, 0), false));
        Assert.False(FateRuntimePolicy.ShouldReplaceCombatPath(true, true, Vector3.Zero, new Vector3(float.NaN), true));
    }

    [Fact] public void BoundaryReturnRetainsHealthyPathAndReplansAStallOrChangedGoal()
    {
        var path = new FateRecoveryPath(); var now = DateTime.UtcNow; var goal = new Vector3(100, 0, 0);
        path.Started(goal, Vector3.Zero, now);
        Assert.True(path.ShouldContinue(true, goal, new Vector3(2, 0, 0), now.AddSeconds(2)));
        Assert.True(path.ShouldContinue(true, goal, new Vector3(4, 0, 0), now.AddSeconds(4)));
        Assert.False(path.ShouldContinue(true, goal, new Vector3(4, 0, 0), now.AddSeconds(10)));
        Assert.False(path.ShouldContinue(true, goal + new Vector3(5, 0, 0), new Vector3(5, 0, 0), now.AddSeconds(5)));
        Assert.False(path.ShouldContinue(false, goal, new Vector3(5, 0, 0), now.AddSeconds(5)));
        path.Reset(); Assert.False(path.ShouldContinue(true, goal, Vector3.Zero, now));
    }

    [Fact] public void InstanceChangeResetsWaitingClocksAndDoesNotProduceAFalseSpawnAlert()
    {
        var observer = new FateQuickObserver(); var now = DateTime.UtcNow; var quiet = TimeSpan.FromSeconds(60);
        observer.Update(1188, ["fate"], true, false, now, quiet, instance: 1);
        Assert.Equal(65, observer.WaitingSeconds("fate", now.AddSeconds(65)));
        Assert.Equal((false, false), observer.Update(1188, ["fate"], true, true, now.AddSeconds(65), quiet, instance: 2));
        Assert.Equal(0, observer.WaitingSeconds("fate", now.AddSeconds(65)));
    }

    [Fact] public void NpcStartedFateIsNotMistakenForAnExpiredCountdown()
    {
        Assert.True(FateRuntimePolicy.CanRouteToFate(0, 0, true, true));
        Assert.False(FateRuntimePolicy.CanRouteToFate(0, 0, true, false));
        Assert.False(FateRuntimePolicy.CanRouteToFate(0, 50, false, true));
        Assert.False(FateRuntimePolicy.CanRouteToFate(60, 100, false, true));
        Assert.True(FateRuntimePolicy.CanRouteToFate(60, 50, false, false));
    }
}
