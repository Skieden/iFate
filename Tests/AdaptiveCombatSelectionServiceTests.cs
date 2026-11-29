using iFate;
using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class AdaptiveCombatSelectionServiceTests
{
    [Fact]
    public void OrderCandidates_PrioritizesReadyEntriesThenScore()
    {
        var service = new AdaptiveCombatSelectionService();
        var ordered = service.OrderCandidates(
        [
            new AdaptiveCombatCandidate(CombatEngineKind.BossModReborn, 90, "highest score but not ready", Available: true, Ready: false),
            new AdaptiveCombatCandidate(CombatEngineKind.InternalTactical, 20, "ready low score", Available: true, Ready: true),
            new AdaptiveCombatCandidate(CombatEngineKind.WrathCombo, 60, "ready higher score", Available: true, Ready: true),
            new AdaptiveCombatCandidate(CombatEngineKind.RotationSolverReborn, 50, "not ready", Available: true, Ready: false),
        ]);

        Assert.Collection(
            ordered,
            candidate => Assert.Equal(CombatEngineKind.WrathCombo, candidate.Engine),
            candidate => Assert.Equal(CombatEngineKind.InternalTactical, candidate.Engine),
            candidate => Assert.Equal(CombatEngineKind.BossModReborn, candidate.Engine),
            candidate => Assert.Equal(CombatEngineKind.RotationSolverReborn, candidate.Engine));
    }
}
