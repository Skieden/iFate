namespace iFate.Services;
public static class FateTargetIdentityPolicy
{
    public static bool Matches(uint observedFate, uint expectedFate, bool learnedMobType)
        => expectedFate != 0 && (observedFate != 0 ? observedFate == expectedFate : learnedMobType);
}
