using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using iFate.Services;

namespace iFate;

internal sealed class MovementIpc
{
    private readonly IIpcProvider? ipcProvider;
    private readonly IPluginLogProxy? pluginLog;

    // Cached IPC Subscribers
    private object? subIsReady;
    private object? subPathfindCancelable;
    private object? subPathfindCancelAll;
    private object? subNearestPoint;
    private object? subPointOnFloor;
    private object? subMoveToListBool;
    private object? subMoveToArrayBool;
    private object? subMoveToList;
    private object? subMoveToArray;
    private object? subPathIsRunning;
    private object? subPathfindAndMoveToTwoArg;
    private object? subPathfindAndMoveToOneArg;
    private object? subPathfindInProgress;
    private object? subListWaypoints;
    private object? subLifestreamExecute;
    private object? subLifestreamIsBusy;
    private object? subLifestreamAbort;
    private object? subLifestreamTeleportByte;
    private object? subLifestreamTeleportUint;
    private object? subLifestreamTeleportInt;

    // Stop fallback caching
    private readonly object?[] subStops = new object?[5];
    private readonly string[] stopLabels = new[]
    {
        "vnavmesh.Path.Stop",
        "vnavmesh.Stop",
        "vnavmesh.SimpleMove.Stop",
        "vnavmesh.Nav.Stop",
        "vnavmesh.Path.Cancel"
    };

    public MovementIpc(IIpcProvider? ipcProvider, IPluginLogProxy? pluginLog = null)
    {
        this.ipcProvider = ipcProvider;
        this.pluginLog = pluginLog;
    }

    public bool IsVnavmeshAvailable()
    {
        this.subIsReady ??= this.ipcProvider?.GetSubscriber("vnavmesh.Nav.IsReady", typeof(bool));
        return IpcSubscriberHelper.IsInvocable(this.subIsReady);
    }

    public bool IsVnavmeshReady()
    {
        this.subIsReady ??= this.ipcProvider?.GetSubscriber("vnavmesh.Nav.IsReady", typeof(bool));
        return IpcSubscriberHelper.TryInvokeObject<bool>(this.subIsReady, out var ready) && ready;
    }

    public Task<List<Vector3>>? PathfindCancelable(Vector3 start, Vector3 end, bool flying, CancellationToken cancellationToken)
    {
        if (!IsFiniteVector(start) || !IsFiniteVector(end))
        {
            try { this.pluginLog?.Warning("MovementIpc.PathfindCancelable: invalid start/end vectors"); } catch (Exception ex) { this.pluginLog?.Warning(ex, "MovementIpc.PathfindCancelable: log throw"); }
            return null;
        }

        this.subPathfindCancelable ??= this.ipcProvider?.GetSubscriber("vnavmesh.Nav.PathfindCancelable", typeof(Vector3), typeof(Vector3), typeof(bool), typeof(CancellationToken), typeof(Task<List<Vector3>>));
        return IpcSubscriberHelper.TryInvokeObject<Task<List<Vector3>>>(this.subPathfindCancelable, out var task, start, end, flying, cancellationToken)
            ? task
            : null;
    }

    public bool CancelAllPathfinds()
    {
        this.subPathfindCancelAll ??= this.ipcProvider?.GetSubscriber("vnavmesh.Nav.PathfindCancelAll", typeof(Action));
        return IpcSubscriberHelper.TryInvokeActionObject(this.subPathfindCancelAll);
    }

    public Vector3? NearestPoint(Vector3 position, float horizontalRadius, float verticalRadius)
    {
        if (!IsFiniteVector(position) || !IsFinite(horizontalRadius) || !IsFinite(verticalRadius))
        {
            try { this.pluginLog?.Warning("MovementIpc.NearestPoint: invalid arguments"); } catch (Exception ex) { this.pluginLog?.Warning(ex, "MovementIpc.NearestPoint: log throw"); }
            return null;
        }

        this.subNearestPoint ??= this.ipcProvider?.GetSubscriber("vnavmesh.Query.Mesh.NearestPoint", typeof(Vector3), typeof(float), typeof(float), typeof(Vector3?));
        return IpcSubscriberHelper.TryInvokeObject<Vector3?>(this.subNearestPoint, out var point, position, horizontalRadius, verticalRadius)
            ? point
            : null;
    }

    public Vector3? PointOnFloor(Vector3 position, bool allowUnlandable, float verticalSearch)
    {
        if (!IsFiniteVector(position) || !IsFinite(verticalSearch))
        {
            try { this.pluginLog?.Warning("MovementIpc.PointOnFloor: invalid arguments"); } catch (Exception ex) { this.pluginLog?.Warning(ex, "MovementIpc.PointOnFloor: log throw"); }
            return null;
        }

        this.subPointOnFloor ??= this.ipcProvider?.GetSubscriber("vnavmesh.Query.Mesh.PointOnFloor", typeof(Vector3), typeof(bool), typeof(float), typeof(Vector3?));
        return IpcSubscriberHelper.TryInvokeObject<Vector3?>(this.subPointOnFloor, out var point, position, allowUnlandable, verticalSearch)
            ? point
            : null;
    }

    public bool MoveTo(IReadOnlyList<Vector3>? waypoints, bool flying)
    {
        if (!ValidateWaypoints(waypoints))
        {
            try { this.pluginLog?.Warning("MovementIpc.MoveTo: invalid or empty waypoint list"); } catch (Exception ex) { this.pluginLog?.Warning(ex, "MovementIpc.MoveTo: log throw"); }
            return false;
        }

        var waypointList = waypoints!.ToList();
        var waypointArray = waypointList.ToArray();

        this.subMoveToListBool ??= this.ipcProvider?.GetSubscriber("vnavmesh.Path.MoveTo", typeof(List<Vector3>), typeof(bool), typeof(Action));
        if (IpcSubscriberHelper.TryInvokeObject<bool>(this.subMoveToListBool, out var moved, waypointList, flying)) return moved;
        if (IpcSubscriberHelper.TryInvokeActionObject(this.subMoveToListBool, waypointList, flying)) return true;

        this.subMoveToArrayBool ??= this.ipcProvider?.GetSubscriber("vnavmesh.Path.MoveTo", typeof(Vector3[]), typeof(bool), typeof(Action));
        if (IpcSubscriberHelper.TryInvokeObject<bool>(this.subMoveToArrayBool, out moved, waypointArray, flying)) return moved;
        if (IpcSubscriberHelper.TryInvokeActionObject(this.subMoveToArrayBool, waypointArray, flying)) return true;

        this.subMoveToList ??= this.ipcProvider?.GetSubscriber("vnavmesh.Path.MoveTo", typeof(List<Vector3>), typeof(Action));
        if (IpcSubscriberHelper.TryInvokeObject<bool>(this.subMoveToList, out moved, waypointList)) return moved;
        if (IpcSubscriberHelper.TryInvokeActionObject(this.subMoveToList, waypointList)) return true;

        this.subMoveToArray ??= this.ipcProvider?.GetSubscriber("vnavmesh.Path.MoveTo", typeof(Vector3[]), typeof(Action));
        if (IpcSubscriberHelper.TryInvokeObject<bool>(this.subMoveToArray, out moved, waypointArray)) return moved;
        if (IpcSubscriberHelper.TryInvokeActionObject(this.subMoveToArray, waypointArray)) return true;

        try
        {
            this.pluginLog?.Warning(
                "MovementIpc.MoveTo failed; subscribers: list+bool={ListBool}, array+bool={ArrayBool}, listOnly={ListOnly}, arrayOnly={ArrayOnly}; waypointCount={WaypointCount}, flying={Flying}",
                this.subMoveToListBool is not null,
                this.subMoveToArrayBool is not null,
                this.subMoveToList is not null,
                this.subMoveToArray is not null,
                waypointList.Count,
                flying);
        }
        catch (Exception ex) { this.pluginLog?.Warning(ex, "MovementIpc.MoveTo: log throw"); }

        return false;
    }

    public bool SupportsWaypointPlayback()
    {
        this.subMoveToListBool ??= this.ipcProvider?.GetSubscriber("vnavmesh.Path.MoveTo", typeof(List<Vector3>), typeof(bool), typeof(Action));
        return IpcSubscriberHelper.IsInvocable(this.subMoveToListBool);
    }

    public bool StopPath()
    {
        try
        {
            for (int i = 0; i < stopLabels.Length; i++)
            {
                var label = stopLabels[i];
                try
                {
                    this.subStops[i] ??= this.ipcProvider?.GetSubscriber(label, typeof(Action));
                    var subscriber = this.subStops[i];
                    var available = IpcSubscriberHelper.IsInvocable(subscriber);
                    try { this.pluginLog?.Information("MovementIpc.StopPath: {0} subscriber available={1}", label, available); } catch (Exception ex) { this.pluginLog?.Warning(ex, "MovementIpc.StopPath: log throw"); }
                    if (!available)
                    {
                        continue;
                    }

                    if (!IpcSubscriberHelper.TryInvokeActionObject(subscriber)) continue;
                    try { this.pluginLog?.Information("MovementIpc.StopPath: invoked {0} successfully", label); } catch (Exception ex) { this.pluginLog?.Warning(ex, "MovementIpc.StopPath: log throw"); }
                    return true;
                }
                catch (Exception ex)
                {
                    try { this.pluginLog?.Warning(ex, "MovementIpc.StopPath: invoking {0} failed, trying next fallback", label); } catch (Exception ex2) { this.pluginLog?.Warning(ex2, "MovementIpc.StopPath: log throw"); }
                }
            }

            // Fallback
            try
            {
                var cancelled = this.CancelAllPathfinds();
                try { this.pluginLog?.Information("MovementIpc.StopPath: fallback CancelAllPathfinds result={0}", cancelled); } catch (Exception ex) { this.pluginLog?.Warning(ex, "MovementIpc.StopPath: log throw"); }
                return cancelled;
            }
            catch (Exception ex)
            {
                try { this.pluginLog?.Warning(ex, "MovementIpc.StopPath: CancelAllPathfinds fallback failed"); } catch (Exception ex2) { this.pluginLog?.Warning(ex2, "MovementIpc.StopPath: log throw"); }
                return false;
            }
        }
        catch (Exception ex)
        {
            try { this.pluginLog?.Warning(ex, "MovementIpc.StopPath: unexpected error"); } catch (Exception ex2) { this.pluginLog?.Warning(ex2, "MovementIpc.StopPath: log throw"); }
            return false;
        }
    }

    public bool IsPathRunning()
    {
        this.subPathIsRunning ??= this.ipcProvider?.GetSubscriber("vnavmesh.Path.IsRunning", typeof(bool));
        return IpcSubscriberHelper.TryInvokeObject<bool>(this.subPathIsRunning, out var running) && running;
    }

    public bool PathfindAndMoveTo(Vector3 destination, bool flying)
    {
        if (!IsFiniteVector(destination))
        {
            try { this.pluginLog?.Warning("MovementIpc.PathfindAndMoveTo: invalid destination"); } catch (Exception ex) { this.pluginLog?.Warning(ex, "MovementIpc.PathfindAndMoveTo: log throw"); }
            return false;
        }

        this.subPathfindAndMoveToTwoArg ??= this.ipcProvider?.GetSubscriber("vnavmesh.SimpleMove.PathfindAndMoveTo", typeof(Vector3), typeof(bool), typeof(bool));
        if (IpcSubscriberHelper.TryInvokeObject<bool>(this.subPathfindAndMoveToTwoArg, out var moved, destination, flying))
        {
            if (!moved) this.pluginLog?.Warning("MovementIpc.PathfindAndMoveTo: provider rejected destination={Destination}, flying={Flying}", destination, flying);
            return moved;
        }
        if (IpcSubscriberHelper.TryInvokeActionObject(this.subPathfindAndMoveToTwoArg, destination, flying)) return true;

        this.subPathfindAndMoveToOneArg ??= this.ipcProvider?.GetSubscriber("vnavmesh.SimpleMove.PathfindAndMoveTo", typeof(Vector3), typeof(bool));
        if (IpcSubscriberHelper.TryInvokeObject<bool>(this.subPathfindAndMoveToOneArg, out moved, destination))
        {
            if (!moved) this.pluginLog?.Warning("MovementIpc.PathfindAndMoveTo: provider rejected destination={Destination}", destination);
            return moved;
        }
        if (IpcSubscriberHelper.TryInvokeActionObject(this.subPathfindAndMoveToOneArg, destination)) return true;

        try
        {
            this.pluginLog?.Warning(
                "MovementIpc.PathfindAndMoveTo failed; subscribers: twoArg={TwoArg}, oneArg={OneArg}, destination={Destination}, flying={Flying}",
                this.subPathfindAndMoveToTwoArg is not null,
                this.subPathfindAndMoveToOneArg is not null,
                destination,
                flying);
        }
        catch (Exception ex) { this.pluginLog?.Warning(ex, "MovementIpc.PathfindAndMoveTo: log throw"); }

        return false;
    }

    public bool IsSimpleMovePathfindInProgress()
    {
        this.subPathfindInProgress ??= this.ipcProvider?.GetSubscriber("vnavmesh.SimpleMove.PathfindInProgress", typeof(bool));
        return IpcSubscriberHelper.TryInvokeObject<bool>(this.subPathfindInProgress, out var inProgress) && inProgress;
    }

    public List<Vector3> ListWaypoints()
    {
        this.subListWaypoints ??= this.ipcProvider?.GetSubscriber("vnavmesh.Path.ListWaypoints", typeof(List<Vector3>));
        return IpcSubscriberHelper.TryInvokeObject<List<Vector3>>(this.subListWaypoints, out var points)
            ? points ?? []
            : [];
    }

    private static bool IsFinite(float f) => !(float.IsNaN(f) || float.IsInfinity(f));

    private static bool IsFiniteVector(Vector3 v) => IsFinite(v.X) && IsFinite(v.Y) && IsFinite(v.Z);

    private static bool ValidateWaypoints(IReadOnlyList<Vector3>? waypoints)
    {
        if (waypoints is null || waypoints.Count == 0) return false;
        if (waypoints.Count > 1000) return false;
        foreach (var v in waypoints)
        {
            if (!IsFiniteVector(v)) return false;
        }
        return true;
    }

    public bool IsLifestreamAvailable()
    {
        this.subLifestreamExecute ??= this.ipcProvider?.GetSubscriber("Lifestream.ExecuteCommand", typeof(string), typeof(Action));
        return IpcSubscriberHelper.IsInvocable(this.subLifestreamExecute);
    }

    public bool IsLifestreamBusy()
    {
        this.subLifestreamIsBusy ??= this.ipcProvider?.GetSubscriber("Lifestream.IsBusy", typeof(bool));
        return IpcSubscriberHelper.TryInvokeObject<bool>(this.subLifestreamIsBusy, out var busy) && busy;
    }

    public bool ExecuteLifestreamCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return false;

        this.subLifestreamExecute ??= this.ipcProvider?.GetSubscriber("Lifestream.ExecuteCommand", typeof(string), typeof(Action));
        return IpcSubscriberHelper.TryInvokeActionObject(this.subLifestreamExecute, command);
    }

    public bool ExecuteLifestreamTeleport(uint aetheryteId, uint subIndex = 0)
    {
        if (aetheryteId == 0 || subIndex > byte.MaxValue || this.IsLifestreamBusy()) return false;
        // Current Lifestream exposes Teleport(uint, byte). A rejected request must not be retried through another signature.
        this.subLifestreamTeleportByte ??= this.ipcProvider?.GetSubscriber("Lifestream.Teleport", typeof(uint), typeof(byte), typeof(bool));
        if (IpcSubscriberHelper.TryInvokeObject<bool>(this.subLifestreamTeleportByte, out var started, aetheryteId, (byte)subIndex)) return started;
        this.subLifestreamTeleportUint ??= this.ipcProvider?.GetSubscriber("Lifestream.Teleport", typeof(uint), typeof(uint), typeof(bool));
        if (IpcSubscriberHelper.TryInvokeObject<bool>(this.subLifestreamTeleportUint, out started, aetheryteId, subIndex)) return started;
        if (aetheryteId > int.MaxValue) return false;
        this.subLifestreamTeleportInt ??= this.ipcProvider?.GetSubscriber("Lifestream.Teleport", typeof(int), typeof(int), typeof(bool));
        return IpcSubscriberHelper.TryInvokeObject<bool>(this.subLifestreamTeleportInt, out started, (int)aetheryteId, (int)subIndex) && started;
    }

    private bool TryLifestreamRead<T>(string label, out T value)
    {
        try { return IpcSubscriberHelper.TryInvokeObject<T>(this.ipcProvider?.GetSubscriber("Lifestream." + label, typeof(T)), out value); }
        catch { value = default!; return false; }
    }

    public bool TryGetInstances(out int current, out int count)
    {
        current = count = 0;
        return this.TryLifestreamRead("GetCurrentInstance", out current)
            && this.TryLifestreamRead("GetNumberOfInstances", out count) && current > 0 && count > 1;
    }

    public bool TryChangeInstance(int instance)
    {
        if (!this.TryLifestreamRead<bool>("IsBusy", out var busy) || busy || !this.TryGetInstances(out var current, out var count)
            || instance < 1 || instance > count || instance == current
            || !this.TryLifestreamRead<bool>("CanChangeInstance", out var canChange) || !canChange) return false;
        try { return IpcSubscriberHelper.TryInvokeActionObject(this.ipcProvider?.GetSubscriber("Lifestream.ChangeInstance", typeof(int), typeof(Action)), instance); }
        catch { return false; }
    }

    public bool TryChangeWorld(uint worldId)
    {
        if (!this.TryLifestreamRead<bool>("IsBusy", out var busy) || busy || worldId == 0) return false;
        try { return IpcSubscriberHelper.TryInvokeObject<bool>(this.ipcProvider?.GetSubscriber("Lifestream.ChangeWorldById", typeof(uint), typeof(bool)), out var accepted, worldId) && accepted; }
        catch { return false; }
    }

    public bool AbortLifestream()
    {
        this.subLifestreamAbort ??= this.ipcProvider?.GetSubscriber("Lifestream.Abort", typeof(Action));
        return IpcSubscriberHelper.TryInvokeActionObject(this.subLifestreamAbort);
    }
}
