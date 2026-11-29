namespace iFate.Services.Combat;

public sealed record CombatBackendInstallation(
    string InternalName,
    string DisplayName,
    string EffectiveVersion,
    string InstalledFromUrl,
    string ManifestPath,
    bool IsThirdParty);
