using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class CombatSessionCoordinatorTests
{
    [Fact]
    public void GetActiveBackend_FollowsRuntimePrecedence()
    {
        var coordinator = new CombatSessionCoordinator();
        var snapshot = new CombatSessionSnapshot(
            BossModActive: true,
            WrathComboActive: true,
            RotationSolverActive: true,
            NativeCombatActive: true);

        var activeBackend = coordinator.GetActiveBackend(snapshot);

        Assert.Equal(CombatBackendKind.RotationSolverReborn, activeBackend);
    }

    [Fact]
    public void GetActiveBackend_ReturnsNullWhenIdle()
    {
        var coordinator = new CombatSessionCoordinator();

        var activeBackend = coordinator.GetActiveBackend(new CombatSessionSnapshot(false, false, false, false));

        Assert.Null(activeBackend);
    }

    [Fact]
    public void HasAnyActiveBackend_ReflectsSnapshotState()
    {
        var coordinator = new CombatSessionCoordinator();

        Assert.False(coordinator.HasAnyActiveBackend(new CombatSessionSnapshot(false, false, false, false)));
        Assert.True(coordinator.HasAnyActiveBackend(new CombatSessionSnapshot(false, true, false, false)));
    }
}
