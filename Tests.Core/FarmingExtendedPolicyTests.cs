using iFate.Services;
using Xunit;

namespace iFate.Tests.Core;

public sealed class FarmingExtendedPolicyTests
{
    [Theory]
    [InlineData(FarmingSpendMode.ShoppingList, 100, 0, 0, 4)]
    [InlineData(FarmingSpendMode.SpendAll, 100, 0, 0, 4)]
    [InlineData(FarmingSpendMode.SpendBudget, 100, 30, 0, 2)]
    [InlineData(FarmingSpendMode.SpendBudget, 100, 50, 0, 0)]
    [InlineData(FarmingSpendMode.BuyQuantity, 100, 0, 2, 1)]
    [InlineData(FarmingSpendMode.BuyQuantity, 100, 0, 3, 0)]
    public void SpendingHonoursReserveAndRemainingTripLimits(FarmingSpendMode mode, uint wallet, uint spent, int bought, int expected)
    {
        var settings = new FarmingRunSettings { SpendMode = mode, KeepGemstoneReserve = 60, SpendBudget = 50, BuyQuantity = 3 };
        Assert.Equal(expected, FarmingTradePolicy.PurchaseQuantity(wallet, 10, 1000, settings, spent, bought));
    }

    [Fact]
    public void AutomaticDropGoalsIgnoreLegacyPrimaryTargetsButHonourUniversalLimits()
    {
        var now = DateTime.UtcNow;
        var run = new FarmingRun(now, 1, 90);
        var settings = new FarmingRunSettings { AutomaticGoal = "relicatma", GemstoneBalanceTarget = 1, ItemGoalId = 1, ItemGoalQuantity = 1 };
        Assert.Null(run.ReachedGoal(settings, now, 90, 1500, 100));
        settings.MinuteLimit = 10;
        Assert.NotNull(run.ReachedGoal(settings, now.AddMinutes(10), 90, 1500, 100));
    }

    [Fact]
    public void GoalCataloguesHaveUsableUniqueEntries()
    {
        Assert.Equal(FarmingCatalog.Relics.Length, FarmingCatalog.Relics.Select(g => g.Id).Distinct().Count());
        foreach (var goal in FarmingCatalog.Relics)
        {
            Assert.NotEmpty(goal.Drops);
            foreach (var drop in goal.Drops) { Assert.NotEqual(0u, drop.ItemId); Assert.True(drop.PerWeapon > 0); Assert.NotEmpty(drop.Zones); Assert.DoesNotContain(0u, drop.Zones); }
            if (goal.Gate == "QuestAccepted") Assert.NotEqual(0u, goal.QuestId);
        }
        Assert.Equal(FarmingCatalog.Yokai.Length, FarmingCatalog.Yokai.Select(g => g.MinionId).Distinct().Count());
        Assert.Equal(FarmingCatalog.Vendors.Length, FarmingCatalog.Vendors.Select(g => g.BaseId).Distinct().Count());
    }
}
