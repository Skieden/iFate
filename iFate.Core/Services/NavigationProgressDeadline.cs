using System.Numerics;

namespace iFate.Services;

/// <summary>Replanning and provider task activity alone cannot renew a stationary route forever.</summary>
public sealed class NavigationProgressDeadline
{
    private string? route;
    private DateTime lastProgress;
    private Vector3 position;

    public bool Expired(string routeKey, Vector3 currentPosition, DateTime now, bool suspended = false)
    {
        if (suspended || this.route != routeKey || Vector3.Distance(currentPosition, this.position) >= 1f)
        {
            this.route = routeKey; this.position = currentPosition; this.lastProgress = now;
            return false;
        }
        return now - this.lastProgress >= TimeSpan.FromSeconds(90);
    }

    public void Reset() => this.route = null;
}
