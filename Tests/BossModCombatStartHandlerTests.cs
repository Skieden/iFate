using iFate.Services.Combat.Backends;
using Xunit;

namespace iFate.Tests;

public sealed class BossModCombatStartHandlerTests
{
    [Fact]
    public void PartialStartRestoresThePreviouslyActivePreset()
    {
        var preset = "original";
        var handler = new BossModCombatStartHandler(() => (true, preset), () => (true, "original-rotation"),
            value => { preset = value; return true; }, value => value == "original-rotation");
        Assert.False(handler.TryStart("test", "replacement", "unavailable-rotation").Started);
        Assert.Equal("original", preset);
    }
    [Fact]
    public void TryStart_ReturnsStartedAndRouteMessage_WhenPresetApplySucceeds()
    {
        var handler = new BossModCombatStartHandler(
            getActivePreset: () => (true, "old"),
            getRotationPreset: () => (true, "old-rotation"),
            setActivePreset: _ => true,
            setRotationPreset: _ => true);

        var result = handler.TryStart("FATE-X", "new", "new-rotation");

        Assert.True(result.Started);
        Assert.Equal("new", result.DesiredPresetName);
        Assert.Equal("new-rotation", result.DesiredRotationPresetName);
        Assert.Contains("FATE-X", result.RouteStatusMessage);
    }

    [Fact]
    public void TryStart_ReturnsFailure_WhenRotationPresetApplyFails()
    {
        var handler = new BossModCombatStartHandler(
            getActivePreset: () => (true, "new"),
            getRotationPreset: () => (true, "old-rotation"),
            setActivePreset: _ => true,
            setRotationPreset: _ => false);

        var result = handler.TryStart("FATE-Y", "new", "new-rotation");

        Assert.False(result.Started);
        Assert.Contains("ready=False", result.FailureMessage);
    }
}
