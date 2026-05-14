using System.Numerics;

namespace iFate.Services;

/// <summary>
/// Orchestrates mount-first teleport operations. This is kept intentionally simple and synchronous
/// to be easy to unit test. Future improvements may add async waiting and retry loops.
/// </summary>
public sealed class TeleportOrchestrator
{
    private readonly ITeleportController teleportController;

    public TeleportOrchestrator(ITeleportController teleportController)
    {
        this.teleportController = teleportController;
    }

    /// <summary>
    /// Attempt to begin a teleport to the given aetheryte id.
    /// Returns (started, staged). If started==true the teleport was initiated.
    /// If staged==true the operation is staged (waiting for mount) and caller should not clear the queued state.
    /// </summary>
    public (bool started, bool staged) TryStartTeleport(uint aetheryteId)
    {
        // Ensure mounted first
        var mounted = this.teleportController.EnsureMounted();
        if (!mounted)
        {
            // Not mounted yet; staged for later
            return (started: false, staged: true);
        }

        // Mounted — attempt teleport handoff
        var ok = this.teleportController.TeleportTo(aetheryteId);
        return (started: ok, staged: false);
    }
}
