using iFate.Services;
using Xunit;

public sealed class GemstonePurchaseConfirmationTests
{
    [Fact] public void OwnVerifiedExchangeDoesNotRequireItemNameInPrompt()
        => Assert.True(FarmingTradePolicy.CanConfirmOwnedGemstonePurchase(43961, 15, 1500, 1500, 1500,
            true, true, true, true, TimeSpan.FromSeconds(2)));
    [Theory]
    [InlineData(false, true, true, true)] [InlineData(true, false, true, true)]
    [InlineData(true, true, false, true)] [InlineData(true, true, true, false)]
    public void UnownedHiddenWrongCurrencyAndWrongItemCannotBeConfirmed(bool expected, bool visible, bool shop, bool item)
        => Assert.False(FarmingTradePolicy.CanConfirmOwnedGemstonePurchase(43961, 15, 1500, 1500, 1500,
            expected, visible, shop, item, TimeSpan.FromSeconds(2)));
    [Theory]
    [InlineData(-1, 1500u, 1500u)] [InlineData(13, 1500u, 1500u)]
    [InlineData(2, 1000u, 1000u)] [InlineData(2, 1500u, 1400u)]
    public void StaleUnaffordableAndAlreadyChangedTransactionsAreRejected(int age, uint before, uint now)
        => Assert.False(FarmingTradePolicy.CanConfirmOwnedGemstonePurchase(43961, 15, 1500, before, now,
            true, true, true, true, TimeSpan.FromSeconds(age)));
}
