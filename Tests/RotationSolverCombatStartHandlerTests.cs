using iFate.Services.Combat.Backends;
using Xunit;

namespace iFate.Tests;

public sealed class RotationSolverCombatStartHandlerTests
{
    [Fact]
    public void TryStart_ReturnsTrue_WhenAutoModeAccepted()
    {
        var handler = new RotationSolverCombatStartHandler(() => true);

        var result = handler.TryStart();

        Assert.True(result);
    }

    [Fact]
    public void TryStart_ReturnsFalse_WhenAutoModeRejected()
    {
        var handler = new RotationSolverCombatStartHandler(() => false);

        var result = handler.TryStart();

        Assert.False(result);
    }
}
