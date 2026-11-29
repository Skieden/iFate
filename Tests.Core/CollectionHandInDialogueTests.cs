using iFate.Services;
using Xunit;

public sealed class CollectionHandInDialogueTests
{
    private static readonly DateTime Start = new(2026, 11, 25, 16, 0, 0, DateTimeKind.Utc);
    [Fact] public void FullNpcRequestHandoverAndClosingDialogueMustFinishBeforeSuccess()
    {
        var flow = new CollectionHandInDialogue(); flow.Begin(5, Start);
        Assert.Equal(HandInDialogueResult.Waiting, flow.Observe(5, true, Start.AddSeconds(1)));
        Assert.Equal(HandInDialogueResult.Waiting, flow.Observe(5, true, Start.AddSeconds(3)));
        Assert.Equal(HandInDialogueResult.Waiting, flow.Observe(0, true, Start.AddSeconds(4)));
        Assert.True(flow.ItemsAccepted);
        Assert.Equal(HandInDialogueResult.Waiting, flow.Observe(0, true, Start.AddSeconds(6)));
        Assert.Equal(HandInDialogueResult.Waiting, flow.Observe(0, false, Start.AddSeconds(6.5)));
        Assert.Equal(HandInDialogueResult.Waiting, flow.Observe(0, false, Start.AddSeconds(7)));
        Assert.Equal(HandInDialogueResult.Confirmed, flow.Observe(0, false, Start.AddSeconds(8)));
    }
    [Fact] public void DialogClosingWithoutTakingItemsIsNotSuccess()
    {
        var flow = new CollectionHandInDialogue(); flow.Begin(5, Start);
        flow.Observe(5, true, Start.AddSeconds(1));
        Assert.Equal(HandInDialogueResult.Retry, flow.Observe(5, false, Start.AddSeconds(4)));
        Assert.False(flow.ItemsAccepted);
    }
    [Fact] public void NoDialogAfterInteractionRequestsRetry()
    {
        var flow = new CollectionHandInDialogue(); flow.Begin(5, Start);
        Assert.Equal(HandInDialogueResult.Waiting, flow.Observe(5, false, Start.AddSeconds(2)));
        Assert.Equal(HandInDialogueResult.Retry, flow.Observe(5, false, Start.AddSeconds(2.5)));
    }
    [Fact] public void AcceptedItemsWithStuckDialogueTimeOutInsteadOfReopeningNpc()
    {
        var flow = new CollectionHandInDialogue(); flow.Begin(5, Start);
        flow.Observe(0, true, Start.AddSeconds(4));
        Assert.Equal(HandInDialogueResult.TimedOut, flow.Observe(0, true, Start.AddSeconds(20)));
        Assert.True(flow.ItemsAccepted);
    }
    [Fact] public void ResetAndNextBatchDoNotReuseOldAcceptance()
    {
        var flow = new CollectionHandInDialogue(); flow.Begin(5, Start);
        flow.Observe(0, true, Start.AddSeconds(1)); flow.Reset();
        Assert.False(flow.Active); Assert.False(flow.ItemsAccepted);
        flow.Begin(8, Start.AddSeconds(10));
        Assert.Equal(HandInDialogueResult.Waiting, flow.Observe(8, true, Start.AddSeconds(11)));
        Assert.False(flow.ItemsAccepted);
    }
}
