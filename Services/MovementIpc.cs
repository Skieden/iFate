using System.Numerics;
using System.Threading;
using Dalamud.Plugin;

namespace iFate;

internal sealed class MovementIpc
{
    private readonly IDalamudPluginInterface pluginInterface;

    public MovementIpc(IDalamudPluginInterface pluginInterface)
    {
        this.pluginInterface = pluginInterface;
    }

    public bool IsVnavmeshAvailable()
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");
            return IsSubscriberAvailable(subscriber);
        }
        catch
        {
            return false;
        }
    }

    public bool IsVnavmeshReady()
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");
            return subscriber.HasFunction && subscriber.InvokeFunc();
        }
        catch
        {
            return false;
        }
    }

    public Task<List<Vector3>>? PathfindCancelable(Vector3 start, Vector3 end, bool flying, CancellationToken cancellationToken)
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>>("vnavmesh.Nav.PathfindCancelable");
            return subscriber.HasFunction
                ? subscriber.InvokeFunc(start, end, flying, cancellationToken)
                : null;
        }
        catch
        {
            return null;
        }
    }

    public bool CancelAllPathfinds()
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<object>("vnavmesh.Nav.PathfindCancelAll");
            if (!IsSubscriberAvailable(subscriber))
            {
                return false;
            }

            subscriber.InvokeAction();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public Vector3? NearestPoint(Vector3 position, float horizontalRadius, float verticalRadius)
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<Vector3, float, float, Vector3?>("vnavmesh.Query.Mesh.NearestPoint");
            return subscriber.HasFunction
                ? subscriber.InvokeFunc(position, horizontalRadius, verticalRadius)
                : null;
        }
        catch
        {
            return null;
        }
    }

    public Vector3? PointOnFloor(Vector3 position, bool allowUnlandable, float verticalSearch)
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<Vector3, bool, float, Vector3?>("vnavmesh.Query.Mesh.PointOnFloor");
            return subscriber.HasFunction
                ? subscriber.InvokeFunc(position, allowUnlandable, verticalSearch)
                : null;
        }
        catch
        {
            return null;
        }
    }

    public bool MoveTo(IReadOnlyList<Vector3> waypoints, bool flying)
    {
        if (waypoints.Count == 0)
        {
            return false;
        }

        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<List<Vector3>, bool, object>("vnavmesh.Path.MoveTo");
            if (!IsSubscriberAvailable(subscriber))
            {
                return false;
            }

            subscriber.InvokeAction(waypoints.ToList(), flying);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool SupportsWaypointPlayback()
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<List<Vector3>, bool, object>("vnavmesh.Path.MoveTo");
            return IsSubscriberAvailable(subscriber);
        }
        catch
        {
            return false;
        }
    }

    public bool StopPath()
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<object>("vnavmesh.Path.Stop");
            if (!IsSubscriberAvailable(subscriber))
            {
                return false;
            }

            subscriber.InvokeAction();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool IsPathRunning()
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
            return subscriber.HasFunction && subscriber.InvokeFunc();
        }
        catch
        {
            return false;
        }
    }

    public bool PathfindAndMoveTo(Vector3 destination, bool flying)
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<Vector3, bool, bool>("vnavmesh.SimpleMove.PathfindAndMoveTo");
            return subscriber.HasFunction && subscriber.InvokeFunc(destination, flying);
        }
        catch
        {
            return false;
        }
    }

    public bool IsSimpleMovePathfindInProgress()
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");
            return subscriber.HasFunction && subscriber.InvokeFunc();
        }
        catch
        {
            return false;
        }
    }

    public List<Vector3> ListWaypoints()
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<List<Vector3>>("vnavmesh.Path.ListWaypoints");
            return subscriber.HasFunction
                ? subscriber.InvokeFunc() ?? []
                : [];
        }
        catch
        {
            return [];
        }
    }

    public bool IsLifestreamAvailable()
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<string, object>("Lifestream.ExecuteCommand");
            return IsSubscriberAvailable(subscriber);
        }
        catch
        {
            return false;
        }
    }

    public bool IsLifestreamBusy()
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<bool>("Lifestream.IsBusy");
            return subscriber.HasFunction && subscriber.InvokeFunc();
        }
        catch
        {
            return false;
        }
    }

    public bool ExecuteLifestreamCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return false;
        }

        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<string, object>("Lifestream.ExecuteCommand");
            if (!IsSubscriberAvailable(subscriber))
            {
                return false;
            }

            subscriber.InvokeAction(command);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool AbortLifestream()
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<object>("Lifestream.Abort");
            if (!IsSubscriberAvailable(subscriber))
            {
                return false;
            }

            subscriber.InvokeAction();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsSubscriberAvailable(object subscriber)
    {
        if (subscriber is null)
        {
            return false;
        }
        var type = subscriber.GetType();

        var hasAnyAvailabilityFlag = false;
        var hasAction = type.GetProperty("HasAction");
        if (hasAction?.PropertyType == typeof(bool))
        {
            hasAnyAvailabilityFlag = true;
            if ((bool)(hasAction.GetValue(subscriber) ?? false))
            {
                return true;
            }
        }

        var hasFunction = type.GetProperty("HasFunction");
        if (hasFunction?.PropertyType == typeof(bool))
        {
            hasAnyAvailabilityFlag = true;
            if ((bool)(hasFunction.GetValue(subscriber) ?? false))
            {
                return true;
            }
        }

        return !hasAnyAvailabilityFlag;
    }
}
