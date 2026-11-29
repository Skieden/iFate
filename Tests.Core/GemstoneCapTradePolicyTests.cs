using iFate.Services;
using Xunit;

public sealed class GemstoneCapTradePolicyTests
{
    [Theory]
    [InlineData(1499u, false, false, true, GemstoneCapAction.ContinueFates)]
    [InlineData(1500u, false, true, true, GemstoneCapAction.WaitForCombat)]
    [InlineData(1500u, false, false, false, GemstoneCapAction.BlockForSelection)]
    [InlineData(1500u, false, false, true, GemstoneCapAction.VisitVendor)]
    [InlineData(300u, true, false, true, GemstoneCapAction.ContinueTrip)]
    [InlineData(0u, true, false, false, GemstoneCapAction.ContinueTrip)]
    public void CapTripHoldsFarmingAndSurvivesSpendingBelowCap(uint wallet, bool trip, bool combat, bool order, GemstoneCapAction expected)
        => Assert.Equal(expected, GemstoneCapTradePolicy.Decide(wallet, trip, combat, order));
    [Theory]
    [InlineData(10, 12, 2, 1500u, 1300u, 200u, true)]
    [InlineData(10, 10, 2, 1500u, 1300u, 200u, false)]
    [InlineData(10, 12, 2, 1500u, 1500u, 200u, false)]
    [InlineData(10, 12, 2, 100u, 0u, 200u, false)]
    [InlineData(10, 12, 0, 1500u, 1300u, 200u, false)]
    public void PurchaseRequiresBothInventoryAndCurrencyConfirmation(int before, int after, int quantity, uint walletBefore, uint walletAfter, uint cost, bool expected)
        => Assert.Equal(expected, GemstoneCapTradePolicy.PurchaseConfirmed(before, after, quantity, walletBefore, walletAfter, cost));
}
