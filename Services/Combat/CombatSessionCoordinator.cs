namespace iFate.Services.Combat;

public sealed class CombatSessionCoordinator
{
    public CombatBackendKind? GetActiveBackend(CombatSessionSnapshot snapshot)
    {
        if (snapshot.RotationSolverActive)
        {
            return CombatBackendKind.RotationSolverReborn;
        }

        if (snapshot.WrathComboActive)
        {
            return CombatBackendKind.WrathCombo;
        }

        if (snapshot.BossModActive)
        {
            return CombatBackendKind.BossModReborn;
        }

        if (snapshot.NativeCombatActive)
        {
            return CombatBackendKind.InternalTactical;
        }

        return null;
    }

    public bool HasAnyActiveBackend(CombatSessionSnapshot snapshot)
        => snapshot.HasAnyActiveBackend;
}
