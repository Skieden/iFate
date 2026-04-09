using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace GatherBuddy.Plugin;

internal static class VNavmesh
{
	internal static class Nav
	{
		[EzIPC("vnavmesh.Nav.IsReady", false)]
		internal static readonly Func<bool> IsReady;

		[EzIPC("vnavmesh.Nav.BuildProgress", false)]
		internal static readonly Func<float> BuildProgress;

		[EzIPC("vnavmesh.Nav.Reload", false)]
		internal static readonly Func<bool> Reload;

		[EzIPC("vnavmesh.Nav.Rebuild", false)]
		internal static readonly Func<bool> Rebuild;

		[EzIPC("vnavmesh.Nav.Pathfind", false)]
		internal static readonly Func<Vector3, Vector3, bool, Task<List<Vector3>>> Pathfind;

		[EzIPC("vnavmesh.Nav.PathfindCancelable", false)]
		internal static readonly Func<Vector3, Vector3, bool, CancellationToken, Task<List<Vector3>>> PathfindCancelable;

		[EzIPC("vnavmesh.Nav.PathfindCancelAll", false)]
		internal static readonly Action PathfindCancelAll;

		[EzIPC("vnavmesh.Nav.PathfindInProgress", false)]
		internal static readonly Func<bool> PathfindInProgress;

		[EzIPC("vnavmesh.Nav.PathfindNumQueued", false)]
		internal static readonly Func<int> PathfindNumQueued;

		[EzIPC("vnavmesh.Nav.IsAutoLoad", false)]
		internal static readonly Func<bool> IsAutoLoad;

		[EzIPC("vnavmesh.Nav.SetAutoLoad", false)]
		internal static readonly Action<bool> SetAutoLoad;

		static Nav()
		{
			EzIPC.Init(typeof(Nav), "vnavmesh");
		}
	}

	internal static class Query
	{
		internal static class Mesh
		{
			[EzIPC("vnavmesh.Query.Mesh.NearestPoint", false)]
			internal static readonly Func<Vector3, float, float, Vector3?> NearestPoint;

			[EzIPC("vnavmesh.Query.Mesh.PointOnFloor", false)]
			internal static readonly Func<Vector3, bool, float, Vector3?> PointOnFloor;

			static Mesh()
			{
				EzIPC.Init(typeof(Mesh), "vnavmesh");
			}
		}
	}

	internal static class Path
	{
		[EzIPC("vnavmesh.Path.MoveTo", false)]
		internal static readonly Action<List<Vector3>, bool> MoveTo;

		[EzIPC("vnavmesh.Path.Stop", false)]
		internal static readonly Action Stop;

		[EzIPC("vnavmesh.Path.IsRunning", false)]
		internal static readonly Func<bool> IsRunning;

		[EzIPC("vnavmesh.Path.NumWaypoints", false)]
		internal static readonly Func<int> NumWaypoints;

		[EzIPC("vnavmesh.Path.ListWaypoints", false)]
		internal static readonly Func<List<Vector3>> ListWaypoints;

		[EzIPC("vnavmesh.Path.GetMovementAllowed", false)]
		internal static readonly Func<bool> GetMovementAllowed;

		[EzIPC("vnavmesh.Path.SetMovementAllowed", false)]
		internal static readonly Action<bool> SetMovementAllowed;

		[EzIPC("vnavmesh.Path.GetAlignCamera", false)]
		internal static readonly Func<bool> GetAlignCamera;

		[EzIPC("vnavmesh.Path.SetAlignCamera", false)]
		internal static readonly Action<bool> SetAlignCamera;

		[EzIPC("vnavmesh.Path.GetTolerance", false)]
		internal static readonly Func<float> GetTolerance;

		[EzIPC("vnavmesh.Path.SetTolerance", false)]
		internal static readonly Action<float> SetTolerance;

		static Path()
		{
			EzIPC.Init(typeof(Path), "vnavmesh");
		}
	}

	internal static class SimpleMove
	{
		[EzIPC("vnavmesh.SimpleMove.PathfindAndMoveTo", false)]
		internal static readonly Func<Vector3, bool, bool> PathfindAndMoveTo;

		[EzIPC("vnavmesh.SimpleMove.PathfindAndMoveCloseTo", false)]
		internal static readonly Func<Vector3, bool, float, bool> PathfindAndMoveCloseTo;

		[EzIPC("vnavmesh.SimpleMove.PathfindInProgress", false)]
		internal static readonly Func<bool> PathfindInProgress;

		static SimpleMove()
		{
			EzIPC.Init(typeof(SimpleMove), "vnavmesh");
		}
	}

	internal static class Window
	{
		[EzIPC("vnavmesh.Window.IsOpen", false)]
		internal static readonly Func<bool> IsOpen;

		[EzIPC("vnavmesh.Window.SetOpen", false)]
		internal static readonly Action<bool> SetOpen;

		static Window()
		{
			EzIPC.Init(typeof(Window), "vnavmesh");
		}
	}

	internal static class DTR
	{
		[EzIPC("vnavmesh.DTR.IsShown", false)]
		internal static readonly Func<bool> IsShown;

		[EzIPC("vnavmesh.DTR.SetShown", false)]
		internal static readonly Action<bool> SetShown;

		static DTR()
		{
			EzIPC.Init(typeof(DTR), "vnavmesh");
		}
	}

	internal static bool Enabled => IPCSubscriber.IsReady("vnavmesh");
}
