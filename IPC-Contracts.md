# IPC Contract Map

This document lists known IPC channels, expected signatures, publishers, consumers in `iFate`, and current unit test coverage (quick status).

- **vnavmesh.Nav.IsReady**
  - Signature: `() -> bool`
  - Publisher: `vnavmesh` plugin (external)
  - Consumers: `MovementIpc.IsVnavmeshAvailable`, `MovementIpc.IsVnavmeshReady`
  - Tests: `Tests/IpcMocks/MovementIpcTests.cs` (availability)

- **vnavmesh.Nav.PathfindCancelable**
  - Signature: `(Vector3 start, Vector3 end, bool flying, CancellationToken) -> Task<List<Vector3>>`
  - Publisher: `vnavmesh` plugin
  - Consumers: `MovementIpc.PathfindCancelable`
  - Tests: partial (validation-only) — no invocation test

- **vnavmesh.Nav.PathfindCancelAll**
  - Signature: `() -> void` (action)
  - Publisher: `vnavmesh` plugin
  - Consumers: `MovementIpc.CancelAllPathfinds`, fallback in `MovementIpc.StopPath`
  - Tests: none (fallback behavior exercised indirectly)

- **vnavmesh.Query.Mesh.NearestPoint**
  - Signature: `(Vector3 position, float horizontalRadius, float verticalRadius) -> Vector3?`
  - Publisher: `vnavmesh` plugin
  - Consumers: `MovementIpc.NearestPoint`
  - Tests: none (validation-only present)

- **vnavmesh.Query.Mesh.PointOnFloor**
  - Signature: `(Vector3 position, bool allowUnlandable, float verticalSearch) -> Vector3?`
  - Publisher: `vnavmesh` plugin
  - Consumers: `MovementIpc.PointOnFloor`
  - Tests: none

- **vnavmesh.Path.MoveTo**
  - Signature: `(List<Vector3> waypoints, bool flying) -> void` (action)
  - Publisher: `vnavmesh` plugin
  - Consumers: `MovementIpc.MoveTo`, `MovementIpc.SupportsWaypointPlayback`
  - Tests: added `Tests/IpcMocks/MovementIpcInvocationTests.cs` (verifies invocation)

- **vnavmesh.Path.Stop**
  - Signature: `() -> void` (action)
  - Publisher: `vnavmesh` plugin
  - Consumers: `MovementIpc.StopPath` (primary) and fallback logic
  - Tests: none (StopPath has internal fallback tests)

- **vnavmesh.Path.IsRunning**
  - Signature: `() -> bool`
  - Publisher: `vnavmesh` plugin
  - Consumers: `MovementIpc.IsPathRunning`
  - Tests: none

- **vnavmesh.SimpleMove.PathfindAndMoveTo**
  - Signature: `(Vector3 destination, bool flying) -> bool`
  - Publisher: `vnavmesh` plugin
  - Consumers: `MovementIpc.PathfindAndMoveTo`
  - Tests: none

- **vnavmesh.SimpleMove.PathfindInProgress**
  - Signature: `() -> bool`
  - Publisher: `vnavmesh` plugin
  - Consumers: `MovementIpc.IsSimpleMovePathfindInProgress`
  - Tests: none

- **vnavmesh.Path.ListWaypoints**
  - Signature: `() -> List<Vector3>`
  - Publisher: `vnavmesh` plugin
  - Consumers: `MovementIpc.ListWaypoints`
  - Tests: `Tests/IpcMocks/MovementIpcTests.cs` (no-subscriber case)

- **Lifestream.ExecuteCommand**
  - Signature: `(string command) -> void`
  - Publisher: `Lifestream` plugin (external)
  - Consumers: `MovementIpc.ExecuteLifestreamCommand`
  - Tests: none

- **Lifestream.IsBusy**
  - Signature: `() -> bool`
  - Publisher: `Lifestream` plugin
  - Consumers: `MovementIpc.IsLifestreamBusy`
  - Tests: none

- **Lifestream.Abort**
  - Signature: `() -> void`
  - Publisher: `Lifestream` plugin
  - Consumers: `MovementIpc.AbortLifestream`
  - Tests: none

- **BossMod.* (presets / AI / active module queries)**
  - Example channels: `BossMod.Presets.SetActive`, `BossMod.Presets.GetActive`, `BossMod.AI.SetPreset`, `BossMod.AI.GetPreset`, `BossMod.HasActiveModule`, `BossMod.ActiveModuleName`
  - Publisher: `BossMod Reborn` plugin
  - Consumers: `BossModIpcClient` (various `Try*` methods)
  - Tests: many combat tests reference BossMod behaviours (see `Tests/*Combat*.cs`) — coverage focuses on high-level combat flows and telemetry rather than raw IPC invocation tests.

- **RotationSolverReborn.* (dynamic)**
  - Example channels: `RotationSolverReborn.Test`, `RotationSolverReborn.ChangeOperatingMode`
  - Publisher: `RotationSolver.Basic` (external) — loaded dynamically
  - Consumers: `RotationSolverIpcClient` (reflection-based calls)
  - Tests: some combat/backends tests assume mode switching; no direct IPC invocation tests

- **WrathCombo.* (reflection wrapper)**
  - Telemetry labels: `WrathCombo.RegisterForLease`, `WrathCombo.ReleaseControl`, `WrathCombo.GetAutoRotationState`, `WrathCombo.SetAutoRotationState`, `WrathCombo.SetConfig.<Option>`
  - Publisher: `WrathCombo.API` (external) — accessed via reflection-based wrapper
  - Consumers: `WrathComboIpcClient`
  - Tests: none; client is guarded by `EnsureLoaded()` checks

---

Notes and next actions:
- The `IIpcProvider` + `IpcSubscriberHelper` test seam is the recommended approach for adding unit tests that validate contract wiring without requiring Dalamud runtime.
- Current quick gaps: most `vnavmesh` query/invoke channels (NearestPoint, PointOnFloor, PathfindCancelable), `Lifestream.*`, and many BossMod/RotationSolver/WrathCombo invocation flows lack focused unit tests that assert argument/return marshaling.
- Next recommended tests: add small unit tests for `vnavmesh.Path.MoveTo`, `vnavmesh.Nav.PathfindCancelable` (task-returning), and a BossMod preset set/get roundtrip using the fake subscriber types in `Tests/IpcMocks`.

Generated: automated snapshot by Copilot agent on 2026-05-12
