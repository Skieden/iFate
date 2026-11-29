using System.Numerics;
using iFate.Services;
using Xunit;
public sealed class FateCombatContinuityTests
{
    [Fact] public void LostOrDeadTargetRestoresImmediatelyWithoutSwitchingValidTarget()
    {
        Assert.True(FateCombatContinuity.ShouldRestoreTarget(false,false,0));
        Assert.False(FateCombatContinuity.ShouldRestoreTarget(true,true,100));
        Assert.False(FateCombatContinuity.ShouldRestoreTarget(false,true,.2));
    }
    [Fact] public void ApproachDoesNotDependOnHavingAReadyAction()
    {
        Assert.True(FateCombatContinuity.NeedsApproach(false,false));
        Assert.False(FateCombatContinuity.NeedsApproach(true,false));
        Assert.False(FateCombatContinuity.NeedsApproach(false,true));
    }
    [Fact] public void ChaseDestinationHasInteriorBufferEvenWhenEnemyIsOutside()
    {
        var result=FateCombatContinuity.InteriorDestination(new Vector3(150,4,0),Vector3.Zero,100);
        Assert.Equal(new Vector3(94,4,0),result);
        Assert.Equal(Vector3.Zero,FateCombatContinuity.InteriorDestination(Vector3.Zero,Vector3.Zero,100));
    }
    [Fact] public void SmallFateRetainsUsableInterior()
    {
        var result=FateCombatContinuity.InteriorDestination(new Vector3(20,0,0),Vector3.Zero,5);
        Assert.Equal(4,result.X);
    }
}
