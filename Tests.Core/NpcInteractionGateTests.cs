using iFate.Services;
using Xunit;

public sealed class NpcInteractionGateTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 10, 0, 0, DateTimeKind.Utc);
    [Fact] public void InteractionWaitsForConfirmedTargetInsteadOfAssumingAssignmentSucceeded()
    {
        var gate = new NpcInteractionGate();
        Assert.Equal(NpcInteractionStep.Target, gate.Observe(1, false, true, Now));
        Assert.Equal(NpcInteractionStep.Wait, gate.Observe(1, false, true, Now.AddMilliseconds(250)));
        Assert.Equal(NpcInteractionStep.Interact, gate.Observe(1, true, true, Now.AddMilliseconds(300)));
        gate.Interacted(123, Now.AddMilliseconds(300));
        Assert.True(gate.OwnsDialogue(Now.AddSeconds(1))); Assert.False(gate.OwnsDialogue(Now.AddSeconds(31)));
        Assert.Equal(NpcInteractionStep.Wait, gate.Observe(1, true, true, Now.AddSeconds(2)));
        Assert.Equal(NpcInteractionStep.Interact, gate.Observe(1, true, true, Now.AddSeconds(3)));
    }
    [Fact] public void RejectedInteractionUsesBackoffAndOnlyThreeAttempts()
    {
        var gate = new NpcInteractionGate(); gate.Observe(1, true, true, Now);
        for (var i = 0; i < 3; i++)
        { Assert.Equal(NpcInteractionStep.Interact, gate.Observe(1, true, true, Now.AddSeconds(i))); gate.Interacted(0, Now.AddSeconds(i)); }
        Assert.Equal(NpcInteractionStep.Exhausted, gate.Observe(1, true, true, Now.AddSeconds(20)));
        Assert.Equal(3, gate.Attempts); Assert.Equal(0ul, gate.LastResult);
    }
    [Fact] public void ReadinessTimeoutAndFailedTargetConfirmationAreBounded()
    {
        var gate = new NpcInteractionGate();
        Assert.Equal(NpcInteractionStep.Wait, gate.Observe(1, true, false, Now));
        gate.Observe(1, true, false, Now.AddSeconds(10)); Assert.Equal(1, gate.Attempts);
        Assert.Equal(NpcInteractionStep.Target, gate.Observe(1, false, true, Now.AddSeconds(11)));
        gate.Observe(1, false, true, Now.AddSeconds(12)); Assert.Equal(2, gate.Attempts);
        gate.Observe(1, false, true, Now.AddSeconds(13));
        Assert.Equal(NpcInteractionStep.Exhausted, gate.Observe(1, false, true, Now.AddSeconds(14)));
        Assert.Equal(NpcInteractionStep.Target, gate.Observe(2, false, true, Now.AddSeconds(15)));
        Assert.Equal(0, gate.Attempts);
    }
}
