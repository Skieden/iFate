namespace iFate.Services;

public static class NpcFateIdentityPolicy
{
    public static bool Allows(uint objectFate, uint selectedFate, bool verifiedObjective)
        => selectedFate != 0 && (objectFate == selectedFate || objectFate == 0 && verifiedObjective);
}
