using iFate.Services.Combat.Backends;
using Xunit;

namespace iFate.Tests;

public sealed class NativeCombatStartHandlerTests
{
    [Fact]
    public void TryStart_ReturnsFailure_WhenProfileLabelIsMissing()
    {
        var handler = new NativeCombatStartHandler(() => "   ");

        var result = handler.TryStart();

        Assert.False(result.Started);
        Assert.Equal(string.Empty, result.ProfileLabel);
        Assert.Contains("no supported action profile", result.FailureMessage);
    }

    [Fact]
    public void TryStart_ReturnsTrimmedProfileLabel_WhenAvailable()
    {
        var handler = new NativeCombatStartHandler(() => "  DRK  ");

        var result = handler.TryStart();

        Assert.True(result.Started);
        Assert.Equal("DRK", result.ProfileLabel);
    }
}
