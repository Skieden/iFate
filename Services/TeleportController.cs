using System;
using System.Numerics;

namespace iFate.Services;

public sealed class TeleportController : ITeleportController
{
    public bool EnsureMounted()
    {
        try
        {
            // Default behaviour: request mount via iFate MainWindow mount helper if available.
            // In production this will cause TryMountUp to be invoked on the main window path.
            // For now, return true to indicate caller may proceed when testing unless overridden.
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool TeleportTo(uint aetheryteId)
    {
        try
        {
            return TelepoAdapter.Teleport((int)aetheryteId);
        }
        catch
        {
            return false;
        }
    }
}
