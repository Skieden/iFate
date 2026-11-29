using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class CombatActivationBlockFormattingServiceTests
{
    [Fact]
    public void TryBuildMessage_ReturnsExpectedDialogMessage()
    {
        var service = new CombatActivationBlockFormattingService();

        var hasMessage = service.TryBuildMessage(
            CombatActivationBlockReason.DialogOpen,
            engineName: "Wrath Combo",
            fateName: "Test Fate",
            backendNotSelectedMessage: "ignored",
            out var message);

        Assert.True(hasMessage);
        Assert.Equal("Wrath Combo is waiting for Test Fate; a FATE dialog is still open.", message);
    }

    [Fact]
    public void TryBuildMessage_ReturnsFalseForRetryWindow()
    {
        var service = new CombatActivationBlockFormattingService();

        var hasMessage = service.TryBuildMessage(
            CombatActivationBlockReason.RetryWindow,
            engineName: "BossMod Reborn",
            fateName: "Test Fate",
            backendNotSelectedMessage: "ignored",
            out var message);

        Assert.False(hasMessage);
        Assert.Equal(string.Empty, message);
    }

    [Fact]
    public void TryBuildMessage_UsesOptionalLevelSyncMessage()
    {
        var service = new CombatActivationBlockFormattingService();

        var hasMessage = service.TryBuildMessage(
            CombatActivationBlockReason.WaitingForLevelSync,
            engineName: "Rotation Solver Reborn",
            fateName: "Test Fate",
            backendNotSelectedMessage: "ignored",
            out var message,
            waitingForLevelSyncMessage: "Rotation Solver Reborn is waiting for level sync at Test Fate.");

        Assert.True(hasMessage);
        Assert.Equal("Rotation Solver Reborn is waiting for level sync at Test Fate.", message);
    }
}
