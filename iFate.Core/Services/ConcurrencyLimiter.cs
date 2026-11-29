using System;
using System.Threading;
using System.Threading.Tasks;

namespace iFate.Services;

/// <summary>
/// Lightweight concurrency limiter for plugin tasks. Use AcquireAsync to obtain a disposable
/// token that releases back to the limiter when disposed.
/// If limit is 0 (auto) the limiter is disabled and AcquireAsync returns a no-op disposable.
/// </summary>
public static class ConcurrencyLimiter
{
    private static SemaphoreSlim? limiter;

    public static void SetLimit(int maxConcurrency)
    {
        if (maxConcurrency <= 0)
        {
            limiter = null;
            return;
        }

        limiter = new SemaphoreSlim(maxConcurrency, maxConcurrency);
    }

    public static async Task<IDisposable> AcquireAsync(CancellationToken ct = default)
    {
        var semaphore = Volatile.Read(ref limiter);
        if (semaphore is null)
        {
            return NullDisposable.Instance;
        }
        await semaphore.WaitAsync(ct).ConfigureAwait(false);
        return new Releaser(semaphore);
    }

    private sealed class Releaser : IDisposable
    {
        private SemaphoreSlim sem;
        private bool disposed;

        public Releaser(SemaphoreSlim sem)
        {
            this.sem = sem;
        }

        public void Dispose()
        {
            if (this.disposed) return;
            this.sem.Release();
            this.disposed = true;
        }
    }

    private sealed class NullDisposable : IDisposable
    {
        public static readonly NullDisposable Instance = new NullDisposable();
        private NullDisposable() { }
        public void Dispose() { }
    }
}
