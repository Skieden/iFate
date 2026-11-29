using iFate.Services;
using Xunit;
public sealed class FarmingPurchaseBoundsTests
{
    [Fact] public void NonStackableAndUniqueItemsUseOnePerCallback()
    {
        Assert.Equal(1,FarmingTradePolicy.LimitToInventory(99,1,10,0,false));
        Assert.Equal(1,FarmingTradePolicy.LimitToInventory(99,999,10,0,true));
    }
    [Fact] public void FullBagsCanOnlyFillExistingStacks()
    {
        Assert.Equal(5,FarmingTradePolicy.LimitToInventory(99,999,0,5,false));
        Assert.Equal(0,FarmingTradePolicy.LimitToInventory(99,999,0,0,false));
    }
    [Fact] public void BatchHonorsRequestedQuantityAndStackSize()
    {
        Assert.Equal(10,FarmingTradePolicy.LimitToInventory(100,10,20,0,false));
        Assert.Equal(3,FarmingTradePolicy.LimitToInventory(3,999,20,0,false));
    }
    [Fact] public void ShopCountIncludesFinalValidEntryWithoutArbitraryTwoHundredLimit()
    {
        Assert.True(FarmingTradePolicy.TryShopEntryCount(244,1554,out var count)); Assert.Equal(244,count);
        Assert.False(FarmingTradePolicy.TryShopEntryCount(245,1554,out _));
        Assert.False(FarmingTradePolicy.TryShopEntryCount(uint.MaxValue,1554,out _));
    }
}
