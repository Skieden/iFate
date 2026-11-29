using iFate.Services.Combat;

namespace iFate.Services.Combat.Backends;

internal sealed class RotationSolverCombatStartHandler
{
    private readonly Func<bool> setAutoMode;

    public RotationSolverCombatStartHandler(RotationSolverIpcClient rotationSolverIpc)
        : this(rotationSolverIpc.TrySetAutoMode)
    {
    }

    internal RotationSolverCombatStartHandler(Func<bool> setAutoMode)
    {
        this.setAutoMode = setAutoMode;
    }

    public bool TryStart()
        => this.setAutoMode();
}
