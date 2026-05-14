using System;
using System.Numerics;

namespace iFate.Services;

/// <summary>
/// Manages staged manual teleport lifecycle for testability.
/// </summary>
public sealed class TeleportManager
{
    private readonly TeleportOrchestrator orchestrator;
    public ManualTeleportState? ActiveManualTeleport { get; set; }

    public TeleportManager(TeleportOrchestrator orchestrator)
    {
        this.orchestrator = orchestrator ?? throw new ArgumentNullException(nameof(orchestrator));
    }

    public void StageTeleport(AetheryteRouteHint hint, Vector3 startPosition)
    {
        // Try to start immediately; if orchestrator starts the teleport synchronously, do not stage.
        var (started, staged) = this.orchestrator.TryStartTeleport(hint.AetheryteId);
        if (started && !staged)
        {
            // Teleport initiated immediately; no need to keep staged state.
            this.ActiveManualTeleport = null;
            return;
        }

        this.ActiveManualTeleport = new ManualTeleportState(hint, DateTime.MinValue, startPosition);
    }

    public void Clear()
    {
        this.ActiveManualTeleport = null;
    }

    public void Process(Vector3 localPlayerPosition, Func<bool> isMounted, Func<bool> isMountedOrMounting, Func<bool> canMount, Action tryMountUp, double routeTeleportTimeoutSeconds, float completionDistance)
    {
        var active = this.ActiveManualTeleport;
        if (active is null) return;

        if (active.StartedUtc == DateTime.MinValue)
        {
            if (!isMounted())
            {
                if (!isMountedOrMounting() && canMount())
                {
                    tryMountUp();
                }
                return; // still staged
            }

            var (started, staged) = this.orchestrator.TryStartTeleport(active.TeleportHint.AetheryteId);
            if (!started)
            {
                // still not started
                return;
            }

            // started -> set StartedUtc and StartPosition
            this.ActiveManualTeleport = active with { StartedUtc = DateTime.UtcNow, StartPosition = localPlayerPosition };
            // refresh local reference and continue to completion checks in the same tick
            active = this.ActiveManualTeleport!;
            // After starting, we should not immediately clear; wait for next Process call.
            return;
        }

        // Already started: decide completion
        var playerWorld = new Vector2(localPlayerPosition.X, localPlayerPosition.Z);
        var nearPlannedAetheryte = Vector2.Distance(playerWorld, active.TeleportHint.WorldPosition) <= completionDistance;
        var movedFarEnough = Vector3.Distance(localPlayerPosition, active.StartPosition) >= completionDistance;
        if (nearPlannedAetheryte || movedFarEnough || (DateTime.UtcNow - active.StartedUtc).TotalSeconds >= routeTeleportTimeoutSeconds)
        {
            this.ActiveManualTeleport = null;
        }
    }
}
