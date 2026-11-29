using iFate.Services;
using Xunit;
public sealed class OccultAssistPolicyTests
{
    [Fact] public void LockedJobsAreNeverSelected()
    {
        var levels = new byte[24]; levels[1] = 1; levels[3] = 2;
        Assert.Empty(OccultAssistPolicy.Plan(levels, new Dictionary<uint, float>(), 300));
        levels[1] = 2;
        var task = Assert.Single(OccultAssistPolicy.Plan(levels, new Dictionary<uint, float>(), 300));
        Assert.Equal(1, task.Job); Assert.Equal(41589u, task.Action);
    }
    [Fact] public void FreshBuffsArePreservedAndFreelancerCoversAllMissingUnlockedBuffs()
    {
        var levels = Enumerable.Repeat((byte)15, 24).ToArray();
        var task = Assert.Single(OccultAssistPolicy.Plan(levels, new Dictionary<uint, float> { [4233] = 900 }, 300));
        Assert.Equal(0, task.Job); Assert.Equal(46606u, task.Action); Assert.Equal(3, task.Statuses.Length); Assert.DoesNotContain(4233u, task.Statuses);
    }
    [Fact] public void VerificationRequiresEveryRequestedStatusToActuallyRefresh()
    {
        var task = new OccultBuffTask(0, 46606, [4233, 4239]);
        var before = new Dictionary<uint, float> { [4233] = 20 };
        Assert.False(OccultAssistPolicy.BuffConfirmed(task, before, new Dictionary<uint, float> { [4233] = 19, [4239] = 900 }));
        Assert.False(OccultAssistPolicy.BuffConfirmed(task, before, new Dictionary<uint, float> { [4233] = 900 }));
        Assert.True(OccultAssistPolicy.BuffConfirmed(task, before, new Dictionary<uint, float> { [4233] = 900, [4239] = 900 }));
    }
}
