using System.Numerics;
namespace iFate.Services;
public static class ZoneMapProjection
{
    public static Vector2 MapToUv(Vector2 coordinates, float sizeFactor)
        => (coordinates - Vector2.One) * (sizeFactor / 100f / 41f);

    public static Vector2 WorldToUv(Vector3 world, float sizeFactor, float offsetX, float offsetY)
        => (new Vector2(world.X + offsetX, world.Z + offsetY) * (sizeFactor / 100f) + new Vector2(1024)) / 2048f;
}
