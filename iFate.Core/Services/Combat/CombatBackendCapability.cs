namespace iFate.Services.Combat;

[Flags]
public enum CombatBackendCapability
{
    None = 0,
    PresetSelection = 1 << 0,
    RotationPresetSelection = 1 << 1,
    ActiveModuleQuery = 1 << 2,
    LeaseControl = 1 << 3,
    AutoRotationControl = 1 << 4,
    JobReadiness = 1 << 5,
    ModeSwitching = 1 << 6,
    NativeRotation = 1 << 7,
    SharedMobility = 1 << 8,
    HazardAvoidance = 1 << 9,
    SurvivalActions = 1 << 10,
}
