using System.Numerics;

namespace GatherBuddy.Utilities;

public static class VectorExtensions
{
	public static Vector2 ToVector2(this Vector3 vector3)
	{
		return new Vector2(vector3.X, vector3.Z);
	}

	public static Vector3 ToVector3(this Vector2 vector2, float y)
	{
		return new Vector3(vector2.X, y, vector2.Y);
	}
}
