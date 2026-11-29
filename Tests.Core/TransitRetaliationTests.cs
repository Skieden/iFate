using iFate.Services;
using Xunit;

public sealed class TransitRetaliationTests
{
    [Fact] public void SurvivingAttackerStaysSelectedAfterItSwitchesTargetsUntilItDies()
    {
        var controller = new RetaliationController();
        Assert.Equal(10ul, controller.Select([10, 20], [10], 20));
        Assert.Equal(10ul, controller.Select([10, 20], [], 20));
        Assert.Equal(0ul, controller.Select([20], [], 20));
    }
    [Fact] public void MultipleAttackersAreClearedWithoutSelectingUninvolvedMobs()
    {
        var controller = new RetaliationController();
        Assert.Equal(20ul, controller.Select([10, 20, 30], [10, 20], 20));
        Assert.Equal(10ul, controller.Select([10, 30], [], 30));
        Assert.Equal(0ul, controller.Select([30], [], 30));
    }
}
