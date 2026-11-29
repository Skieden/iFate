namespace iFate.Services;

public static class TextAdvanceScopePolicy
{
    public static bool ShouldRelease(bool armed, bool visibleDialogue, bool collectionDialogue,
        bool sameFate, bool starterFinished, bool vendorActive)
        => armed && !visibleDialogue && !collectionDialogue && !vendorActive && (!sameFate || starterFinished);
}
