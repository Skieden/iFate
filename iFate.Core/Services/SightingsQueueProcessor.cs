using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace iFate.Services;

public sealed class SightingsQueueProcessor<TPayload>
{
    private readonly Func<TPayload, CancellationToken, Task<bool>> publishAsync;
    private readonly Func<TPayload, (bool Persisted, string? FilePath, Exception? Error)> persistPayload;
    private readonly Action<string> deletePersistedFile;
    private readonly Action<Exception>? onItemError;
    private readonly ConcurrentQueue<QueueItem> queue = new();
    private int queuedCount;
    private int flushLock;
    private long totalEnqueued;
    private long totalPublishFailures;
    private long totalRequeues;
    private long totalPersistFailures;

    public SightingsQueueProcessor(
        int flushThreshold,
        Func<TPayload, CancellationToken, Task<bool>> publishAsync,
        Func<TPayload, (bool Persisted, string? FilePath, Exception? Error)> persistPayload,
        Action<string> deletePersistedFile,
        Action<Exception>? onItemError = null)
    {
        this.FlushThreshold = Math.Max(1, flushThreshold);
        this.publishAsync = publishAsync;
        this.persistPayload = persistPayload;
        this.deletePersistedFile = deletePersistedFile;
        this.onItemError = onItemError;
    }

    public int FlushThreshold { get; }

    public int QueueLength => Interlocked.CompareExchange(ref this.queuedCount, 0, 0);

    public bool FlushInProgress => Interlocked.CompareExchange(ref this.flushLock, 0, 0) != 0;

    public SightingsQueueMetrics GetMetrics()
        => new(
            Interlocked.Read(ref this.totalEnqueued),
            Interlocked.Read(ref this.totalPublishFailures),
            Interlocked.Read(ref this.totalRequeues),
            Interlocked.Read(ref this.totalPersistFailures));

    public bool Enqueue(TPayload payload, out Exception? persistError)
    {
        var persisted = this.persistPayload(payload);
        persistError = persisted.Error;
        Interlocked.Increment(ref this.totalEnqueued);
        if (!persisted.Persisted && persisted.Error is not null)
        {
            Interlocked.Increment(ref this.totalPersistFailures);
        }
        this.queue.Enqueue(new QueueItem(payload, persisted.FilePath));
        Interlocked.Increment(ref this.queuedCount);
        return persisted.Persisted;
    }

    public void EnqueueRecovered(TPayload payload, string? filePath)
    {
        this.queue.Enqueue(new QueueItem(payload, filePath));
        Interlocked.Increment(ref this.queuedCount);
    }

    public async Task FlushBatchAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref this.flushLock, 1, 0) != 0)
        {
            return;
        }

        try
        {
            List<QueueItem> batch = [];
            for (var i = 0; i < this.FlushThreshold; i++)
            {
                if (!this.queue.TryDequeue(out var item))
                {
                    break;
                }

                batch.Add(item);
                Interlocked.Decrement(ref this.queuedCount);
            }

            var next = 0;
            try
            {
            for (; next < batch.Count; next++)
            {
                var item = batch[next];
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var published = await this.publishAsync(item.Payload, cancellationToken).ConfigureAwait(false);
                    if (!published)
                    {
                        Interlocked.Increment(ref this.totalPublishFailures);
                        this.RequeueFailedItem(item);
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(item.FilePath))
                    {
                        this.deletePersistedFile(item.FilePath);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    this.ReportItemError(ex);
                    this.RequeueFailedItem(item);
                }
            }
            }
            finally
            {
                // Cancellation leaves both the current item and the untouched tail owned by us.
                for (; next < batch.Count; next++) this.RequeueFailedItem(batch[next]);
            }
        }
        finally
        {
            Interlocked.Exchange(ref this.flushLock, 0);
        }
    }

    private void RequeueFailedItem(QueueItem queued)
    {
        if (!string.IsNullOrWhiteSpace(queued.FilePath))
        {
            this.queue.Enqueue(queued);
            Interlocked.Increment(ref this.queuedCount);
            Interlocked.Increment(ref this.totalRequeues);
            return;
        }

        (bool Persisted, string? FilePath, Exception? Error) persisted;
        try { persisted = this.persistPayload(queued.Payload); }
        catch (Exception ex) { persisted = (false, null, ex); }
        var requeued = persisted.Persisted
            ? new QueueItem(queued.Payload, persisted.FilePath)
            : queued;

        if (persisted.Error is not null)
        {
            Interlocked.Increment(ref this.totalPersistFailures);
            this.ReportItemError(persisted.Error);
        }

        this.queue.Enqueue(requeued);
        Interlocked.Increment(ref this.queuedCount);
        Interlocked.Increment(ref this.totalRequeues);
    }

    private void ReportItemError(Exception error)
    {
        // A diagnostic callback must never take ownership of a queued payload.
        try { this.onItemError?.Invoke(error); }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Sightings error callback failed: {0}", ex.Message); }
    }

    private sealed class QueueItem
    {
        public QueueItem(TPayload payload, string? filePath)
        {
            this.Payload = payload;
            this.FilePath = filePath;
        }

        public TPayload Payload { get; }

        public string? FilePath { get; }
    }

    public readonly record struct SightingsQueueMetrics(
        long TotalEnqueued,
        long TotalPublishFailures,
        long TotalRequeues,
        long TotalPersistFailures);
}
