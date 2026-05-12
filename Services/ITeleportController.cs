namespace iFate.Services;

public interface ITeleportController
{
    /// <summary>
    /// Ensure the player is mounted (initiates mount if available). Returns true if already mounted.
    /// If it returns false, the caller should wait and retry later; the controller attempts to request a mount when possible.
    /// </summary>
    bool EnsureMounted();

    /// <summary>
    /// Attempt to teleport to the specified aetheryte id. Returns true if teleport was initiated.
    /// </summary>
    bool TeleportTo(uint aetheryteId);
}
