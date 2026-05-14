using System.Numerics;

namespace iFate
{
    public static class VectorExtensions
    {
        public static Vector2 ToVector2(this Vector3 v) => new Vector2(v.X, v.Z);
    }
}
