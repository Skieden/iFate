using System.Numerics;
namespace iFate.Services;

public readonly record struct DodgeArea(Vector2 Start, Vector2 End, float Radius)
{
    public float EdgeDistance(Vector2 point)
    {
        var segment = this.End - this.Start;
        var length = segment.LengthSquared();
        var t = length > .0001f ? Math.Clamp(Vector2.Dot(point - this.Start, segment) / length, 0, 1) : 0;
        return Vector2.Distance(point, this.Start + segment * t) - this.Radius;
    }
}

public static class SidestepPolicy
{
    public static float Clearance(float randomUnit) => 1 + Math.Clamp(randomUnit, 0, 1) * 2;
    public static IReadOnlyList<Vector2> Candidates(Vector2 player, Vector2 forward, IReadOnlyList<DodgeArea> areas, float clearance)
    {
        if (areas.Count == 0) return [];
        forward = forward.LengthSquared() > .001f ? Vector2.Normalize(forward) : Vector2.UnitY;
        var lateral = new Vector2(-forward.Y, forward.X);
        var limit = areas.Max(a => Vector2.Distance(player, a.Start) + Vector2.Distance(a.Start, a.End) + a.Radius + clearance) + 1;
        var candidates = new List<Vector2>();
        foreach (var side in new[] { lateral, -lateral })
        {
            for (var distance = .25f; distance <= limit; distance += .25f)
            {
                var point = player + side * distance;
                if (areas.Any(a => a.EdgeDistance(point) < clearance)) continue;
                var lower = distance - .25f;
                var upper = distance;
                for (var refine = 0; refine < 12; refine++)
                {
                    var middle = (lower + upper) * .5f;
                    if (areas.All(a => a.EdgeDistance(player + side * middle) >= clearance)) upper = middle;
                    else lower = middle;
                }
                candidates.Add(player + side * upper);
                break;
            }
        }
        return candidates.OrderBy(p => Vector2.DistanceSquared(player, p)).ToArray();
    }
}
