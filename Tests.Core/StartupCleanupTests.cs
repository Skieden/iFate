using iFate.Services;
using Xunit;

namespace iFate.Core.Tests;

public sealed class StartupCleanupTests
{
    [Fact]
    public void FailedStartupReleasesEverythingInReverseOrderEvenWhenCleanupThrows()
    {
        var released = new List<int>();
        var failures = new List<Exception>();
        using (var startup = new StartupCleanup(failures.Add))
        {
            startup.Add(() => released.Add(1));
            startup.Add(() => { released.Add(2); throw new IOException("cleanup failed"); });
            startup.Add(() => released.Add(3));
        }
        Assert.Equal(new[] { 3, 2, 1 }, released);
        Assert.Single(failures);
    }

    [Fact]
    public void SuccessfulStartupTransfersOwnershipAndDoesNotDisposeResources()
    {
        var disposed = false;
        using (var startup = new StartupCleanup(_ => throw new Exception("unexpected failure")))
        {
            startup.Add(() => disposed = true);
            startup.Commit();
        }
        Assert.False(disposed);
    }
}
