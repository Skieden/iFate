namespace iFate.Services;
public enum FarmingReviveAction { Wait, AcceptRaise, ReturnHome, Timeout }
public static class FarmingRevivePolicy
{
    public static FarmingReviveAction Decide(bool party, double elapsedSeconds, double sinceCommandSeconds)
    {
        if (elapsedSeconds >= 120) return FarmingReviveAction.Timeout;
        if (elapsedSeconds < 2 || sinceCommandSeconds < 1.5) return FarmingReviveAction.Wait;
        return party && elapsedSeconds < 30 ? FarmingReviveAction.AcceptRaise : FarmingReviveAction.ReturnHome;
    }
}
