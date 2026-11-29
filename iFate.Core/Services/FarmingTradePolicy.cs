namespace iFate.Services;

public static class FarmingTradePolicy
{
    public static bool CanConfirmOwnedGemstonePurchase(uint pendingItem, int quantity, uint totalCost,
        uint walletBefore, uint walletNow, bool promptExpected, bool visibleConfirmation,
        bool verifiedGemstoneShop, bool matchingItemAndCost, TimeSpan age)
        => pendingItem != 0 && quantity is > 0 and <= 99 && totalCost > 0 && totalCost <= walletBefore
            && walletNow == walletBefore && promptExpected && visibleConfirmation
            && verifiedGemstoneShop && matchingItemAndCost && age >= TimeSpan.Zero && age <= TimeSpan.FromSeconds(12);
    public static int PurchaseQuantity(uint balance, uint unitCost, int remainingTarget, FarmingRunSettings settings, uint spent, int purchased)
    {
        var reserve = (uint)Math.Clamp(settings.KeepGemstoneReserve, 0, 1500);
        var available = balance > reserve ? balance - reserve : 0;
        if (settings.SpendMode == FarmingSpendMode.SpendBudget)
        { var budget = (uint)Math.Max(0, settings.SpendBudget); available = Math.Min(available, budget > spent ? budget - spent : 0); }
        var target = settings.SpendMode == FarmingSpendMode.BuyQuantity
            ? Math.Min(remainingTarget, Math.Max(0, settings.BuyQuantity - purchased)) : remainingTarget;
        return PurchaseQuantity(available, unitCost, target);
    }
    public static int PurchaseQuantity(uint balance, uint unitCost, int remainingTarget)
        => unitCost == 0 || remainingTarget <= 0 ? 0
            : (int)Math.Min(99u, Math.Min(balance / unitCost, (uint)remainingTarget));
    public static int LimitToInventory(int requested, uint stackSize, int emptySlots, long partialStackSpace, bool unique)
    {
        var stack = Math.Max(1L, stackSize);
        var capacity = Math.Max(0, emptySlots) * stack + Math.Max(0, partialStackSpace);
        return (int)Math.Min(Math.Max(0,requested), Math.Min(unique ? 1 : stack, capacity));
    }
    public static bool TryShopEntryCount(uint reported, int valueCount, out int count)
    {
        count=0;
        if (valueCount < 1311 || reported > int.MaxValue || reported > (uint)(valueCount-1310)) return false;
        count=(int)reported; return true;
    }
}
