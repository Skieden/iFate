namespace iFate.Services;

public enum GemstoneCapAction { ContinueFates, WaitForCombat, BlockForSelection, VisitVendor, ContinueTrip }
public static class GemstoneCapTradePolicy
{
    public const uint Cap = 1500;
    public static GemstoneCapAction Decide(uint wallet, bool tripActive, bool combat, bool validOrder)
        => tripActive ? GemstoneCapAction.ContinueTrip : wallet < Cap ? GemstoneCapAction.ContinueFates
            : combat ? GemstoneCapAction.WaitForCombat : !validOrder ? GemstoneCapAction.BlockForSelection : GemstoneCapAction.VisitVendor;
    public static bool PurchaseConfirmed(int beforeItems, int afterItems, int quantity, uint beforeWallet, uint afterWallet, uint cost)
        => quantity > 0 && cost > 0 && cost <= beforeWallet && (long)afterItems >= (long)beforeItems + quantity
            && afterWallet <= beforeWallet - cost;
}
