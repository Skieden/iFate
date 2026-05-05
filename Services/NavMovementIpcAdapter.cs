using System.Numerics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace iFate.Services
{
    internal sealed class NavMovementIpcAdapter : INavMovementIpc
    {
        private readonly MovementIpc movement;

        public NavMovementIpcAdapter(MovementIpc movement)
        {
            this.movement = movement;
        }

        public bool IsPathRunning() => this.movement?.IsPathRunning() ?? false;

        public bool IsSimpleMovePathfindInProgress() => this.movement?.IsSimpleMovePathfindInProgress() ?? false;

        public bool CancelAllPathfinds() => this.movement?.CancelAllPathfinds() ?? false;

        public bool StopPath()
        {
            try
            {
                if (this.movement is null)
                {
                    return false;
                }

                var stopped = false;
                try { stopped = this.movement.StopPath(); } catch { stopped = false; }
                if (stopped) return true;

                // Fallback: try canceling all pathfinds
                try { return this.movement.CancelAllPathfinds(); } catch { return false; }
            }
            catch
            {
                return false;
            }
        }

        public List<Vector3> ListWaypoints() => this.movement?.ListWaypoints() ?? new List<Vector3>();

        public Task<List<Vector3>>? PathfindCancelable(Vector3 start, Vector3 end, bool flying, CancellationToken cancellationToken)
            => this.movement?.PathfindCancelable(start, end, flying, cancellationToken);

        public bool PathfindAndMoveTo(Vector3 destination, bool flying) => this.movement?.PathfindAndMoveTo(destination, flying) ?? false;
    }
}
