using System.Numerics;

namespace iFate.Services;

internal sealed partial class MovementAutomationService
{
    private async Task<List<Vector3>> FindFarmingFlightAsync(Vector3 start, Vector3 end, CancellationToken cancellationToken)
    {
        var height = this.mainWindow.ManagedFarmingFlightHeight;
        if (height > 0 && Vector3.Distance(start, end) > 40)
        {
            var apex = (start + end) / 2;
            apex.Y = Math.Max(start.Y, end.Y) + height;
            var up = this.movementIpc.PathfindCancelable(start, apex, true, cancellationToken);
            if (up is not null)
            {
                var first = await up.WaitAsync(TimeSpan.FromSeconds(12), cancellationToken).ConfigureAwait(false);
                if (first.Count > 0)
                {
                    var down = this.movementIpc.PathfindCancelable(first[^1], end, true, cancellationToken);
                    if (down is not null)
                    {
                        var second = await down.WaitAsync(TimeSpan.FromSeconds(12), cancellationToken).ConfigureAwait(false);
                        if (second.Count > 0) { first.AddRange(second); return first; }
                    }
                }
            }
        }
        var direct = this.movementIpc.PathfindCancelable(start, end, true, cancellationToken);
        return direct is null ? [] : await direct.WaitAsync(TimeSpan.FromSeconds(12), cancellationToken).ConfigureAwait(false);
    }
}
