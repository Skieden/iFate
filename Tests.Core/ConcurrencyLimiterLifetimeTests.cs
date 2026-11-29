using iFate.Services;
using Xunit;
public sealed class ConcurrencyLimiterLifetimeTests
{
    [Fact] public async Task ChangingLimitWhileAnAcquireWaitsReleasesTheOriginalSemaphore()
    {
        ConcurrencyLimiter.SetLimit(1);
        try
        {
            var first=await ConcurrencyLimiter.AcquireAsync();
            var pending=ConcurrencyLimiter.AcquireAsync();
            Assert.False(pending.IsCompleted);
            ConcurrencyLimiter.SetLimit(1);
            first.Dispose();
            var previousLimiterLease=await pending.WaitAsync(TimeSpan.FromSeconds(2));
            previousLimiterLease.Dispose();
            using var newLimiterLease=await ConcurrencyLimiter.AcquireAsync();
        }
        finally { ConcurrencyLimiter.SetLimit(0); }
    }
}
