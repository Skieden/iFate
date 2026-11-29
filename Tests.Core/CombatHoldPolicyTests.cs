using iFate.Services;
using Xunit;

public sealed class CombatHoldPolicyTests
{
    [Theory]
    [InlineData(0, true)] [InlineData(1, true)] [InlineData(4, true)]
    [InlineData(5, false)] [InlineData(6, false)]
    public void GatherOnlyBelowFiveEngagedMobs(int engaged, bool gather)
        => Assert.Equal(gather, CombatHoldPolicy.ShouldGather(engaged, 5));

    [Fact] public void HoldUsesAttackRangeAndHitboxWithSmallHysteresis()
    {
        Assert.True(CombatHoldPolicy.HoldPosition(4.4f, 3, 2, false));
        Assert.False(CombatHoldPolicy.HoldPosition(4.8f, 3, 2, false));
        Assert.True(CombatHoldPolicy.HoldPosition(4.8f, 3, 2, true));
        Assert.False(CombatHoldPolicy.HoldPosition(5.2f, 3, 2, true));
        Assert.False(CombatHoldPolicy.HoldPosition(float.NaN, 3, 2, true));
    }

    [Fact] public void SingleTargetCastsDoNotTriggerAFalseAreaDodge()
    {
        Assert.False(CombatHoldPolicy.IsAreaAttack(1, false, false));
        Assert.True(CombatHoldPolicy.IsAreaAttack(2, false, false));
        Assert.True(CombatHoldPolicy.IsAreaAttack(1, true, false));
    }

    [Fact] public void DodgeChoosesShortSafeStepInsteadOfCirclingForIdealRange()
    {
        Assert.True(CombatHoldPolicy.EscapeScore(0, 2, 5, false) < CombatHoldPolicy.EscapeScore(0, 8, 0, false));
        Assert.True(CombatHoldPolicy.EscapeScore(0, 8, 0, false) < CombatHoldPolicy.EscapeScore(.1f, 1, 0, false));
        Assert.Equal(float.PositiveInfinity, CombatHoldPolicy.EscapeScore(0, 1, 0, true));
    }
}
