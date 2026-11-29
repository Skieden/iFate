using iFate.Services;
using Xunit;

namespace iFate.Core.Tests;

public sealed class CompletionCreditBatchTests
{
    [Fact]
    public void FailedSaveRollsBackEveryCreditAndAcknowledgement()
    {
        var time = DateTime.UtcNow.AddMinutes(-1);
        var first = new FateProgressState { Current = 2, Target = 10, UpdatedUtc = time };
        var second = new FateProgressState { Current = 4, Target = 10, IsTracked = true, UpdatedUtc = time };
        var records = new[] { new FateCompletionRecord(), new FateCompletionRecord() };
        Assert.Throws<IOException>(() => CompletionCreditBatch.Commit([(first, 1, false), (second, 2, false)], records, true, DateTime.UtcNow, () =>
        {
            Assert.Equal(3, first.Current);
            Assert.Equal(6, second.Current);
            Assert.All(records, record => Assert.True(record.Applied));
            throw new IOException("disk full");
        }));
        Assert.Equal(2, first.Current); Assert.Equal(4, second.Current);
        Assert.False(first.IsTracked); Assert.True(second.IsTracked);
        Assert.Equal(time, first.UpdatedUtc); Assert.Equal(time, second.UpdatedUtc);
        Assert.All(records, record => Assert.False(record.Applied));
    }

    [Fact]
    public void BatchSavesOnceAndDoesNotInventRandomItemDrops()
    {
        var rank = new FateProgressState { Current = 65, Target = 66 };
        var item = new FateProgressState { Current = 2, Target = 20 };
        var records = new[] { new FateCompletionRecord() };
        var saves = 0;
        CompletionCreditBatch.Commit([(rank, int.MaxValue, false), (item, 3, true)], records, true, DateTime.UtcNow, () => saves++);
        Assert.Equal(1, saves); Assert.Equal(66, rank.Current); Assert.Equal(2, item.Current);
        Assert.True(records[0].Applied);
    }
}
