using System;
using System.Threading;

namespace iFate.Services;

/// <summary>
/// Manages post-FATE mount attempts: after completing a FATE, ensure the player is mounted.
/// This service uses simple retry logic and exposes hooks for tests.
/// </summary>
public sealed class PostFateMountManager
{
    private readonly ITeleportController teleportController;
    private readonly TimeSpan retryInterval;
    private readonly TimeSpan timeout;

    public PostFateMountManager(ITeleportController teleportController, TimeSpan retryInterval, TimeSpan timeout)
    {
        this.teleportController = teleportController ?? throw new ArgumentNullException(nameof(teleportController));
        this.retryInterval = retryInterval;
        this.timeout = timeout;
    }

    public bool EnsureMountedAfterFate(Func<bool> isMounted, Action tryMountUp)
    {
        var start = DateTime.UtcNow;
        while ((DateTime.UtcNow - start) < this.timeout)
        {
            if (isMounted()) return true;
            tryMountUp();
            Thread.Sleep(this.retryInterval);
        }

        return isMounted();
    }
}
