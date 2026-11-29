namespace iFate.Services.Combat;

public readonly record struct CombatSessionSnapshot(
    bool BossModActive,
    bool WrathComboActive,
    bool RotationSolverActive,
    bool NativeCombatActive)
{
    public bool HasAnyActiveBackend
        => this.BossModActive
            || this.WrathComboActive
            || this.RotationSolverActive
            || this.NativeCombatActive;
}
