using System.Threading;
using iFate.Services;
using Xunit;

namespace iFate.Tests;

public sealed class SightingsQueueProcessorTests
{
    [Fact]
    public async Task FlushBatch_WhenPublishFails_RequeuesItem()
    {
        var processor = new SightingsQueueProcessor<string>(
            flushThreshold: 8,
            publishAsync: (_, _) => Task.FromResult(false),
            persistPayload: payload => (true, $"persisted-{payload}", null),
            deletePersistedFile: _ => { });

        processor.Enqueue("payload-1", out _);
        Assert.Equal(1, processor.QueueLength);

        await processor.FlushBatchAsync(CancellationToken.None);

        Assert.Equal(1, processor.QueueLength);
    }

    [Fact]
    public async Task FlushBatch_WhenInMemoryItemFails_PersistsOnRequeue()
    {
        var persistCalls = 0;
        var processor = new SightingsQueueProcessor<string>(
            flushThreshold: 8,
            publishAsync: (_, _) => Task.FromResult(false),
            persistPayload: payload =>
            {
                persistCalls++;
                return persistCalls == 1
                    ? (false, (string?)null, (Exception?)null) // initial enqueue in-memory only
                    : (true, $"persisted-{payload}", null); // requeue should persist
            },
            deletePersistedFile: _ => { });

        processor.Enqueue("payload-1", out _);
        await processor.FlushBatchAsync(CancellationToken.None);

        Assert.Equal(2, persistCalls);
        Assert.Equal(1, processor.QueueLength);
    }

    [Fact]
    public async Task Metrics_TrackFailuresAndRequeues()
    {
        var processor = new SightingsQueueProcessor<string>(
            flushThreshold: 8,
            publishAsync: (_, _) => Task.FromResult(false),
            persistPayload: payload => (true, $"persisted-{payload}", null),
            deletePersistedFile: _ => { });

        processor.Enqueue("payload-1", out _);
        await processor.FlushBatchAsync(CancellationToken.None);

        var metrics = processor.GetMetrics();
        Assert.Equal(1, metrics.TotalEnqueued);
        Assert.Equal(1, metrics.TotalPublishFailures);
        Assert.Equal(1, metrics.TotalRequeues);
        Assert.Equal(0, metrics.TotalPersistFailures);
    }
}
