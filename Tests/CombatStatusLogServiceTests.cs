using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class CombatStatusLogServiceTests
{
    [Fact]
    public void TryLog_ReturnsFalseInsideThrottleWindow()
    {
        var service = new CombatStatusLogService();
        var last = DateTime.UtcNow;
        var infoCalled = false;
        var warnCalled = false;

        var result = service.TryLog(
            logInformation: _ => infoCalled = true,
            logWarning: _ => warnCalled = true,
            last,
            throttleSeconds: 5d,
            message: "throttled",
            warning: false);

        Assert.False(result);
        Assert.False(infoCalled);
        Assert.False(warnCalled);
    }

    [Fact]
    public void TryLog_ReturnsTrueOutsideThrottleWindow()
    {
        var service = new CombatStatusLogService();
        var last = DateTime.UtcNow.AddSeconds(-10d);
        var infoCalled = false;
        var warnCalled = false;

        var result = service.TryLog(
            logInformation: _ => infoCalled = true,
            logWarning: _ => warnCalled = true,
            last,
            throttleSeconds: 5d,
            message: "logged",
            warning: true);

        Assert.True(result);
        Assert.False(infoCalled);
        Assert.True(warnCalled);
    }
}
