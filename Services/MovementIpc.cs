using System.Numerics;
using System.Threading;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using iFate.Services;

namespace iFate;

internal sealed class MovementIpc
{
    private readonly IIpcProvider? ipcProvider;
    private readonly IPluginLogProxy? pluginLog;

    public MovementIpc(IIpcProvider? ipcProvider, IPluginLogProxy? pluginLog = null)
    {
        this.ipcProvider = ipcProvider;
        this.pluginLog = pluginLog;
    }

    public bool IsVnavmeshAvailable()
    {
        var obj = this.ipcProvider?.GetSubscriber("vnavmesh.Nav.IsReady", typeof(bool));
        return obj is not null;
    }

    public bool IsVnavmeshReady()
    {
        var obj = this.ipcProvider?.GetSubscriber("vnavmesh.Nav.IsReady", typeof(bool));
        return IpcSubscriberHelper.TryInvokeObject<bool>(obj, out var ready) && ready;
    }

    public Task<List<Vector3>>? PathfindCancelable(Vector3 start, Vector3 end, bool flying, CancellationToken cancellationToken)
    {
        if (!IsFiniteVector(start) || !IsFiniteVector(end))
        {
            try { this.pluginLog?.Warning("MovementIpc.PathfindCancelable: invalid start/end vectors"); } catch { }
            return null;
        }

        var obj = this.ipcProvider?.GetSubscriber("vnavmesh.Nav.PathfindCancelable", typeof(Vector3), typeof(Vector3), typeof(bool), typeof(CancellationToken), typeof(Task<List<Vector3>>));
        return IpcSubscriberHelper.TryInvokeObject<Task<List<Vector3>>>(obj, out Task<List<Vector3>>? task, start, end, flying, cancellationToken)
            ? task
            : null;
    }

    public bool CancelAllPathfinds()
    {
        var obj = this.ipcProvider?.GetSubscriber("vnavmesh.Nav.PathfindCancelAll");
        return IpcSubscriberHelper.TryInvokeActionObject(obj);
    }

    public Vector3? NearestPoint(Vector3 position, float horizontalRadius, float verticalRadius)
    {
        if (!IsFiniteVector(position) || !IsFinite(horizontalRadius) || !IsFinite(verticalRadius))
        {
            try { this.pluginLog?.Warning("MovementIpc.NearestPoint: invalid arguments"); } catch { }
            return null;
        }

        var obj = this.ipcProvider?.GetSubscriber("vnavmesh.Query.Mesh.NearestPoint", typeof(Vector3), typeof(float), typeof(float), typeof(Vector3));
        return IpcSubscriberHelper.TryInvokeObject<Vector3?>(obj, out Vector3? point, position, horizontalRadius, verticalRadius)
            ? point
            : null;
    }

    public Vector3? PointOnFloor(Vector3 position, bool allowUnlandable, float verticalSearch)
    {
        if (!IsFiniteVector(position) || !IsFinite(verticalSearch))
        {
            try { this.pluginLog?.Warning("MovementIpc.PointOnFloor: invalid arguments"); } catch { }
            return null;
        }

        var obj = this.ipcProvider?.GetSubscriber("vnavmesh.Query.Mesh.PointOnFloor", typeof(Vector3), typeof(bool), typeof(float), typeof(Vector3));
        return IpcSubscriberHelper.TryInvokeObject<Vector3?>(obj, out Vector3? point, position, allowUnlandable, verticalSearch)
            ? point
            : null;
    }

    public bool MoveTo(IReadOnlyList<Vector3>? waypoints, bool flying)
    {
        if (!ValidateWaypoints(waypoints))
        {
            try { this.pluginLog?.Warning("MovementIpc.MoveTo: invalid or empty waypoint list"); } catch { }
            return false;
        }

        var obj = this.ipcProvider?.GetSubscriber("vnavmesh.Path.MoveTo", typeof(List<Vector3>), typeof(bool));
        return IpcSubscriberHelper.TryInvokeActionObject(obj, waypoints!.ToList(), flying);
    }

    public bool SupportsWaypointPlayback()
    {
        var obj = this.ipcProvider?.GetSubscriber("vnavmesh.Path.MoveTo", typeof(List<Vector3>), typeof(bool));
        return obj is not null;
    }

    public bool StopPath()
    {
        try
        {
            var subscriber = this.ipcProvider?.GetSubscriber("vnavmesh.Path.Stop");
            var available = subscriber is not null;
            try { this.pluginLog?.Information("MovementIpc.StopPath: vnavmesh.Path.Stop subscriber available={0}", available); } catch { }

            if (available)
            {
                try
                {
                    IpcSubscriberHelper.TryInvokeActionObject(subscriber);
                    try { this.pluginLog?.Information("MovementIpc.StopPath: invoked vnavmesh.Path.Stop successfully"); } catch { }
                    return true;
                }
                catch (Exception ex)
                {
                    try { this.pluginLog?.Warning(ex, "MovementIpc.StopPath: invoking vnavmesh.Path.Stop failed, will attempt fallback"); } catch { }
                    // fall through to fallback
                }
            }

            // Fallback: try canceling active pathfinds if Stop isn't available or failed
            try
            {
                var cancelled = this.CancelAllPathfinds();
                try { this.pluginLog?.Information("MovementIpc.StopPath: fallback CancelAllPathfinds result={0}", cancelled); } catch { }
                return cancelled;
            }
            catch (Exception ex)
            {
                try { this.pluginLog?.Warning(ex, "MovementIpc.StopPath: CancelAllPathfinds fallback failed"); } catch { }
                return false;
            }
        }
        catch (Exception ex)
        {
            try { this.pluginLog?.Warning(ex, "MovementIpc.StopPath: unexpected error"); } catch { }
            return false;
        }
    }

    public bool IsPathRunning()
    {
        var obj = this.ipcProvider?.GetSubscriber("vnavmesh.Path.IsRunning", typeof(bool));
        return IpcSubscriberHelper.TryInvokeObject<bool>(obj, out var running) && running;
    }

    public bool PathfindAndMoveTo(Vector3 destination, bool flying)
    {
        if (!IsFiniteVector(destination))
        {
            try { this.pluginLog?.Warning("MovementIpc.PathfindAndMoveTo: invalid destination"); } catch { }
            return false;
        }

        var obj = this.ipcProvider?.GetSubscriber("vnavmesh.SimpleMove.PathfindAndMoveTo", typeof(Vector3), typeof(bool));
        return IpcSubscriberHelper.TryInvokeObject<bool>(obj, out bool moved, destination, flying) && moved;
    }

    public bool IsSimpleMovePathfindInProgress()
    {
        var obj = this.ipcProvider?.GetSubscriber("vnavmesh.SimpleMove.PathfindInProgress", typeof(bool));
        return IpcSubscriberHelper.TryInvokeObject<bool>(obj, out var inProgress) && inProgress;
    }

    public List<Vector3> ListWaypoints()
    {
        var obj = this.ipcProvider?.GetSubscriber("vnavmesh.Path.ListWaypoints", typeof(List<Vector3>));
        return IpcSubscriberHelper.TryInvokeObject<List<Vector3>>(obj, out var points)
            ? points ?? new List<Vector3>()
            : new List<Vector3>();
    }

    private static bool IsFinite(float f) => !(float.IsNaN(f) || float.IsInfinity(f));

    private static bool IsFiniteVector(Vector3 v) => IsFinite(v.X) && IsFinite(v.Y) && IsFinite(v.Z);

    private static bool ValidateWaypoints(IReadOnlyList<Vector3>? waypoints)
    {
        if (waypoints is null || waypoints.Count == 0)
            return false;
        if (waypoints.Count > 1000)
            return false;
        foreach (var v in waypoints)
        {
            if (!IsFiniteVector(v))
                return false;
        }
        return true;
    }

    public bool IsLifestreamAvailable()
    {
        var obj = this.ipcProvider?.GetSubscriber("Lifestream.ExecuteCommand", typeof(string));
        return obj is not null;
    }

    public bool IsLifestreamBusy()
    {
        return IpcSubscriberHelper.TryInvoke(IpcSubscriberHelper.GetSubscriber<bool>(this.ipcProvider, "Lifestream.IsBusy"), out var busy)
            && busy;
    }

    public bool ExecuteLifestreamCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return false;
        }

        var obj = this.ipcProvider?.GetSubscriber("Lifestream.ExecuteCommand", typeof(string));
        return IpcSubscriberHelper.TryInvokeActionObject(obj, command);
    }

    public bool AbortLifestream()
    {
        var obj = this.ipcProvider?.GetSubscriber("Lifestream.Abort");
        return IpcSubscriberHelper.TryInvokeActionObject(obj);
    }
}
