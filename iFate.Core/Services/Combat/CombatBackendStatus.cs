namespace iFate.Services.Combat;

public sealed record CombatBackendStatus(
    CombatBackendKind Kind,
    string DisplayName,
    bool Available,
    CombatBackendCapability Capabilities,
    CombatBackendInstallation? Installation,
    string Summary,
    IReadOnlyList<string> Notes);
