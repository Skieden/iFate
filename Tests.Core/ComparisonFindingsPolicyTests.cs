using iFate.Services;
using Xunit;

public sealed class ComparisonFindingsPolicyTests
{
    [Theory]
    [InlineData(true, true, 0f, 601, true)]
    [InlineData(true, true, 1f, 601, false)]
    [InlineData(true, true, 0f, 600, false)]
    [InlineData(false, true, 0f, 900, false)]
    [InlineData(true, false, 0f, 900, false)]
    public void OnlyUntouchedFreshBonusFatesAreDeferred(bool enabled, bool bonus, float progress, long seconds, bool expected)
        => Assert.Equal(expected, FarmingComparisonPolicies.DeferBonus(enabled, bonus, progress, seconds, 10));

    [Theory]
    [InlineData(99f, 0, true)] [InlineData(49f, 50, true)] [InlineData(50f, 50, false)] [InlineData(99f, 50, false)]
    public void PullCutoffDoesNotAffectEntryFilters(float progress, int cutoff, bool expected)
        => Assert.Equal(expected, FarmingComparisonPolicies.AllowPull(progress, cutoff));

    [Fact]
    public void PartyLocationGuardTreatsUnknownAsDifferentButSoloAsUnrestricted()
    {
        Assert.False(FarmingComparisonPolicies.PartyElsewhere(816, [816]));
        Assert.False(FarmingComparisonPolicies.PartyElsewhere(816, [816, 816]));
        Assert.True(FarmingComparisonPolicies.PartyElsewhere(816, [816, 0]));
        Assert.True(FarmingComparisonPolicies.PartyElsewhere(816, [816, 817]));
    }

    [Fact]
    public void ArchiveRestorePreservesStockTargetAndRejectsDuplicateActiveItem()
    {
        List<FarmingTradeOrder> active = [new() { ItemId = 123, TargetQuantity = 0 }];
        List<FarmingTradeOrder> archive = [];
        Assert.True(FarmingComparisonPolicies.ArchiveOrder(active, archive, 0)); Assert.Empty(active);
        active.Add(new() { ItemId = 123, TargetQuantity = 12 });
        Assert.False(FarmingComparisonPolicies.RestoreOrder(active, archive, 0)); Assert.Single(archive);
        active.Clear(); Assert.True(FarmingComparisonPolicies.RestoreOrder(active, archive, 0));
        Assert.Equal(0, active[0].TargetQuantity); Assert.Empty(archive);
    }

    [Theory]
    [InlineData((byte)10, (byte)0, 0u, 1, true)]
    [InlineData((byte)19, (byte)9, 0u, 1, true)]
    [InlineData((byte)20, (byte)10, 0u, 1, false)]
    [InlineData((byte)10, (byte)1, 0u, 1, false)]
    [InlineData((byte)10, (byte)0, 1u, 1, false)]
    [InlineData((byte)10, (byte)0, 0u, 0, false)]
    public void OnionRequiresAnOwnedItemAndAnUnexpandedRankCap(byte rank, byte stars, uint xp, int stock, bool expected)
        => Assert.Equal(expected, InventoryMaintenancePolicy.CanFeedOnion(rank, stars, xp, stock));

    [Fact]
    public void OnionReceiptRequiresBothCapIncreaseAndExactItemConsumption()
    {
        var intent = new InventoryMaintenanceIntent { Kind = InventoryMaintenanceKind.Onion, Submitted = true,
            Rank = 10, Stars = 0, Bags = new() { ["8166:0"] = 2, ["123:0"] = 1 } };
        Assert.True(InventoryMaintenancePolicy.OnionReceipt(intent, 10, 1, 0, new Dictionary<string, int> { ["8166:0"] = 1, ["123:0"] = 1 }));
        Assert.False(InventoryMaintenancePolicy.OnionReceipt(intent, 10, 0, 0, new Dictionary<string, int> { ["8166:0"] = 1, ["123:0"] = 1 }));
        Assert.False(InventoryMaintenancePolicy.OnionReceipt(intent, 10, 1, 0, intent.Bags));
        Assert.False(InventoryMaintenancePolicy.OnionReceipt(intent, 10, 1, 0, new Dictionary<string, int> { ["8166:0"] = 1, ["123:0"] = 2 }));
    }

    [Fact]
    public void ExtractionRequiresSameEquipmentBondResetAndExactlyOneMateria()
    {
        var intent = new InventoryMaintenanceIntent { Kind = InventoryMaintenanceKind.Materia, Submitted = true,
            Bond = 10000, EquipmentIdentity = "gear", Bags = new() { ["100:0"] = 3 } };
        Dictionary<string, int> receipt = new() { ["100:0"] = 3, ["200:0"] = 1 };
        Assert.True(InventoryMaintenancePolicy.MateriaReceipt(intent, "gear", 0, receipt, id => id == 200));
        Assert.False(InventoryMaintenancePolicy.MateriaReceipt(intent, "different gear", 0, receipt, _ => true));
        Assert.False(InventoryMaintenancePolicy.MateriaReceipt(intent, "gear", 10000, receipt, _ => true));
        Assert.False(InventoryMaintenancePolicy.MateriaReceipt(intent, "gear", 0, receipt, _ => false));
        receipt["200:0"] = 2;
        Assert.False(InventoryMaintenancePolicy.MateriaReceipt(intent, "gear", 0, receipt, _ => true));
    }
}
