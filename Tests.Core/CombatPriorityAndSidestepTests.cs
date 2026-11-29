using System.Numerics;
using iFate.Services;
using Xunit;

public sealed class CombatPriorityAndSidestepTests
{
    [Theory]
    [InlineData(6737, 100, 100, false, true)]
    [InlineData(6738, 100, 100, true, true)]
    [InlineData(6737, 0, 100, true, true)]
    [InlineData(6738, 0, 100, false, false)]
    [InlineData(6737, 101, 100, true, false)]
    [InlineData(12349, 100, 100, true, false)]
    [InlineData(6738, 0, 0, true, false)]
    public void ForlornIdentityUsesSelectedFateBeforeBoundsAndNeverStealsAnotherFate(uint name, uint objectFate, uint selectedFate, bool inside, bool expected)
        => Assert.Equal(expected, CombatPriorityPolicy.IsSelectedFateForlorn(name, objectFate, selectedFate, inside));

    [Fact] public void ForlornPrioritySurvivesGatherPathExclusionAndReleasesAfterDeath()
    {
        (ulong Id, uint NameId)[] observed = [(1, 12349), (2, 6737), (3, 6738)];
        var eligible = observed.Where(o => CombatPriorityPolicy.EligibleDespitePathFailure(o.NameId, pathExcluded: true)).ToArray();
        Assert.Equal(2, eligible.Length);
        Assert.Equal(2ul, CombatPriorityPolicy.ForlornTarget(eligible, 1));
        Assert.Equal(3ul, CombatPriorityPolicy.ForlornTarget(eligible, 3));
        Assert.Equal(0ul, CombatPriorityPolicy.ForlornTarget([(1, 12349)], 2));
        Assert.True(CombatPriorityPolicy.EligibleDespitePathFailure(12349, false));
    }
    [Theory] [InlineData(0, 1)] [InlineData(.5f, 2)] [InlineData(1, 3)]
    public void DodgeClearanceIsRandomWithinRequestedInterval(float unit, float expected)
        => Assert.Equal(expected, SidestepPolicy.Clearance(unit));
    [Fact] public void LateralDodgeClearsAllOverlappingAttacks()
    {
        DodgeArea[] areas = [new(Vector2.Zero, Vector2.Zero, 3), new(new(1, 0), new(1, 0), 3)];
        var points = SidestepPolicy.Candidates(Vector2.Zero, Vector2.UnitY, areas, 2);
        Assert.NotEmpty(points);
        Assert.All(points, p => { Assert.Equal(0, p.Y); Assert.All(areas, a => Assert.True(a.EdgeDistance(p) >= 2)); });
    }
    [Fact] public void CapsuleDodgeMovesPerpendicularToAttack()
    {
        DodgeArea[] areas = [new(Vector2.Zero, new(0, 10), 2)];
        var points = SidestepPolicy.Candidates(new(0, 5), Vector2.UnitY, areas, 1);
        Assert.Equal(2, points.Count);
        Assert.All(points, p => { Assert.Equal(5, p.Y); Assert.True(areas[0].EdgeDistance(p) >= 1); });
    }
    [Fact] public void DodgeDoesNotOvershootTheRandomClearanceByTheSearchStep()
    {
        var area = new DodgeArea(Vector2.Zero, Vector2.Zero, 3);
        var points = SidestepPolicy.Candidates(Vector2.Zero, Vector2.UnitY, [area], 2.99f);
        Assert.All(points, p => Assert.InRange(area.EdgeDistance(p), 2.99f, 3f));
    }
    [Fact] public void ForlornOutranksOrdinaryMobsAndRetainsCurrentForlorn()
    {
        (ulong, uint)[] targets = [(1, 12349), (2, 6737), (3, 6738)];
        Assert.Equal(2ul, CombatPriorityPolicy.ForlornTarget(targets, 1));
        Assert.Equal(3ul, CombatPriorityPolicy.ForlornTarget(targets, 3));
        Assert.Equal(0ul, CombatPriorityPolicy.ForlornTarget([(1, 12349)], 1));
    }
}
