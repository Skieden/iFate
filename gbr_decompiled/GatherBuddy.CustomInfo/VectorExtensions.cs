using System.Numerics;
using GatherBuddy.Helpers;

namespace GatherBuddy.CustomInfo;

public static class VectorExtensions
{
	public static float DistanceToPlayer(this Vector3 vector)
	{
		return Vector3.Distance(vector, Player.Position);
	}
}
