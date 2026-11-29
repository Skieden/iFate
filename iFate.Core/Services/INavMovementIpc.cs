using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace iFate.Services
{
    public interface INavMovementIpc
    {
        bool IsPathRunning();
        bool IsSimpleMovePathfindInProgress();
        bool CancelAllPathfinds();
        bool StopPath();
        List<Vector3> ListWaypoints();
        Task<List<Vector3>>? PathfindCancelable(Vector3 start, Vector3 end, bool flying, CancellationToken cancellationToken);
        bool PathfindAndMoveTo(Vector3 destination, bool flying);
    }
}
