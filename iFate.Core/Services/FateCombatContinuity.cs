using System.Numerics;
namespace iFate.Services;
public static class FateCombatContinuity
{
    public static Vector3 InteriorDestination(Vector3 point, Vector3 center, float radius)
    {
        var inner=Math.Max(.5f,radius-Math.Min(6f,radius*.2f));
        var offset=new Vector2(point.X-center.X,point.Z-center.Z);
        if(offset.LengthSquared()<=inner*inner) return point;
        var clamped=Vector2.Normalize(offset)*inner;
        return new(center.X+clamped.X,point.Y,center.Z+clamped.Y);
    }
    public static bool ShouldRestoreTarget(bool sameTarget,bool currentAliveAndTargetable,double sinceAttempt)
        => !sameTarget && (!currentAliveAndTargetable || sinceAttempt>=1.25);
    public static bool NeedsApproach(bool casting,bool inRange) => !casting && !inRange;
}
