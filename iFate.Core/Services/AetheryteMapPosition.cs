using System.Numerics;

namespace iFate.Services;

public static class AetheryteMapPosition
{
    // Inverse of the 2048px map texture projection; AetherstreamX/Y are not zone coordinates.
    public static bool TryFromMarker(int x, int y, ushort sizeFactor, short offsetX, short offsetY, out Vector2 position)
    {
        position = default;
        if (sizeFactor == 0) return false;
        position = (new Vector2(x, y) - new Vector2(1024)) * (100f / sizeFactor) - new Vector2(offsetX, offsetY);
        return float.IsFinite(position.X) && float.IsFinite(position.Y);
    }
}
