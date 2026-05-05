using iFate.Services.Combat.Backends;
using Xunit;

namespace iFate.Tests;

public sealed class BossModCombatStartHandlerTests
{
    [Fact]
    public void TryStart_ReturnsStartedAndRouteMessage_WhenPresetApplySucceeds()
    {
        var handler = new BossModCombatStartHandler(
            getActivePreset: () => (true, "old"),
            getAiPreset: () => (true, "old-ai"),
            setActivePreset: _ => true,
            setAiPreset: _ => true);

        var result = handler.TryStart("FATE-X", "new", "new-ai");

        Assert.True(result.Started);
        Assert.Equal("new", result.DesiredPresetName);
        Assert.Equal("new-ai", result.DesiredAiPresetName);
        Assert.Contains("FATE-X", result.RouteStatusMessage);
    }

    [Fact]
    public void TryStart_ReturnsFailure_WhenAiPresetApplyFails()
    {
        var handler = new BossModCombatStartHandler(
            getActivePreset: () => (true, "new"),
            getAiPreset: () => (true, "old-ai"),
            setActivePreset: _ => true,
            setAiPreset: _ => false);

        var result = handler.TryStart("FATE-Y", "new", "new-ai");

        Assert.False(result.Started);
        Assert.Contains("ready=False", result.FailureMessage);
    }
}