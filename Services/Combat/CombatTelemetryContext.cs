namespace iFate.Services.Combat;

internal sealed record CombatTelemetryContext(
    string BackendKey,
    uint TerritoryTypeRowId,
    uint JobId,
    FateBehaviorType Behavior,
    string FateKey,
    string Stage);

internal sealed record CombatTelemetryStats(
    int Total,
    int Success,
    double SuccessRate);