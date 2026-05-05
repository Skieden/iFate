using System.Numerics;
using System.Threading;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using iFate.Services;

namespace iFate;

internal sealed class MovementIpc
{
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly IPluginLog? pluginLog;

    public MovementIpc(IDalamudPluginInterface pluginInterface, IPluginLog? pluginLog = null)
    {
        this.pluginInterface = pluginInterface;
        this.pluginLog = pluginLog;
    }

    public bool IsVnavmeshAvailable()
    {
        return IpcSubscriberHelper.GetSubscriber<bool>(this.pluginInterface, "vnavmesh.Nav.IsReady") is { HasFunction: true };
    }

    public bool IsVnavmeshReady()
    {
        return IpcSubscriberHelper.TryInvoke(IpcSubscriberHelper.GetSubscriber<bool>(this.pluginInterface, "vnavmesh.Nav.IsReady"), out var ready)
            && ready;
    }

    public Task<List<Vector3>>? PathfindCancelable(Vector3 start, Vector3 end, bool flying, CancellationToken cancellationToken)
    {
        if (!IsFiniteVector(start) || !IsFiniteVector(end))
        {
            try { this.pluginLog?.Warning("MovementIpc.PathfindCancelable: invalid start/end vectors"); } catch { }
            return null;
        }

        return IpcSubscriberHelper.TryInvoke(
            IpcSubscriberHelper.GetSubscriber<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>>(this.pluginInterface, "vnavmesh.Nav.PathfindCancelable"),
            out Task<List<Vector3>>? task,
            start,
            end,
            flying,
            cancellationToken)
            ? task
            : null;
    }

    public bool CancelAllPathfinds()
    {
        return IpcSubscriberHelper.TryInvokeAction(IpcSubscriberHelper.GetSubscriber<object>(this.pluginInterface, "vnavmesh.Nav.PathfindCancelAll"));
    }

    public Vector3? NearestPoint(Vector3 position, float horizontalRadius, float verticalRadius)
    {
        if (!IsFiniteVector(position) || !IsFinite(horizontalRadius) || !IsFinite(verticalRadius))
        {
            try { this.pluginLog?.Warning("MovementIpc.NearestPoint: invalid arguments"); } catch { }
            return null;
        }

        return IpcSubscriberHelper.TryInvoke(
            IpcSubscriberHelper.GetSubscriber<Vector3, float, float, Vector3?>(this.pluginInterface, "vnavmesh.Query.Mesh.NearestPoint"),
            out Vector3? point,
            position,
            horizontalRadius,
            verticalRadius)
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

        return IpcSubscriberHelper.TryInvoke(
            IpcSubscriberHelper.GetSubscriber<Vector3, bool, float, Vector3?>(this.pluginInterface, "vnavmesh.Query.Mesh.PointOnFloor"),
            out Vector3? point,
            position,
            allowUnlandable,
            verticalSearch)
            ? point
            : null;
    }

    public bool MoveTo(IReadOnlyList<Vector3> waypoints, bool flying)
    {
        if (!ValidateWaypoints(waypoints))
        {
            try { this.pluginLog?.Warning("MovementIpc.MoveTo: invalid or empty waypoint list"); } catch { }
            return false;
        }

        return IpcSubscriberHelper.TryInvokeAction(
            IpcSubscriberHelper.GetSubscriber<List<Vector3>, bool, object>(this.pluginInterface, "vnavmesh.Path.MoveTo"),
            waypoints.ToList(),
            flying);
    }

    public bool SupportsWaypointPlayback()
    {
        return IpcSubscriberHelper.GetSubscriber<List<Vector3>, bool, object>(this.pluginInterface, "vnavmesh.Path.MoveTo") is { HasFunction: true };
    }

    public bool StopPath()
    {
        try
        {
            var subscriber = IpcSubscriberHelper.GetSubscriber<object>(this.pluginInterface, "vnavmesh.Path.Stop");
            var available = subscriber is { HasFunction: true };
            try { this.pluginLog?.Information("MovementIpc.StopPath: vnavmesh.Path.Stop subscriber available={0}", available); } catch { }

            if (available)
            {
                try
                {
                    IpcSubscriberHelper.TryInvokeAction(subscriber);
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
        return IpcSubscriberHelper.TryInvoke(IpcSubscriberHelper.GetSubscriber<bool>(this.pluginInterface, "vnavmesh.Path.IsRunning"), out var running)
            && running;
    }

    public bool PathfindAndMoveTo(Vector3 destination, bool flying)
    {
        if (!IsFiniteVector(destination))
        {
            try { this.pluginLog?.Warning("MovementIpc.PathfindAndMoveTo: invalid destination"); } catch { }
            return false;
        }

        return IpcSubscriberHelper.TryInvoke(
            IpcSubscriberHelper.GetSubscriber<Vector3, bool, bool>(this.pluginInterface, "vnavmesh.SimpleMove.PathfindAndMoveTo"),
            out bool moved,
            destination,
            flying)
            && moved;
    }

    public bool IsSimpleMovePathfindInProgress()
    {
        return IpcSubscriberHelper.TryInvoke(IpcSubscriberHelper.GetSubscriber<bool>(this.pluginInterface, "vnavmesh.SimpleMove.PathfindInProgress"), out var inProgress)
            && inProgress;
    }

    public List<Vector3> ListWaypoints()
    {
        return IpcSubscriberHelper.TryInvoke(IpcSubscriberHelper.GetSubscriber<List<Vector3>>(this.pluginInterface, "vnavmesh.Path.ListWaypoints"), out var points)
            ? points ?? []
            : [];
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
        return IpcSubscriberHelper.GetSubscriber<string, object>(this.pluginInterface, "Lifestream.ExecuteCommand") is { HasFunction: true };
    }

    public bool IsLifestreamBusy()
    {
        return IpcSubscriberHelper.TryInvoke(IpcSubscriberHelper.GetSubscriber<bool>(this.pluginInterface, "Lifestream.IsBusy"), out var busy)
            && busy;
    }

    public bool ExecuteLifestreamCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return false;
        }

        return IpcSubscriberHelper.TryInvokeAction(
            IpcSubscriberHelper.GetSubscriber<string, object>(this.pluginInterface, "Lifestream.ExecuteCommand"),
            command);
    }

    public bool AbortLifestream()
    {
        return IpcSubscriberHelper.TryInvokeAction(IpcSubscriberHelper.GetSubscriber<object>(this.pluginInterface, "Lifestream.Abort"));
    }
}
