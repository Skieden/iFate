using iFate;
using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class AdaptiveCombatScoringServiceTests
{
    [Fact]
    public void BuildCandidates_DisablesBackendWhenTelemetryIsUnreliable()
    {
        var service = new AdaptiveCombatScoringService();
        var context = new AdaptiveCombatScoringContext(
            Behavior: FateBehaviorType.GenericCombat,
            TerritoryTypeRowId: 130u,
            JobId: 19u,
            FateKey: "130|fate-a",
            LearnedSwarmPressure: false,
            LearnedRequireExistingCombat: false,
            LearnedOnlyAttackInCombat: false,
            LearnedPosture: string.Empty,
            BossModAvailable: true,
            WrathComboAvailable: true,
            WrathComboJobReady: true,
            RotationSolverAvailable: true,
            RotationSolverHasEvidence: false,
            NativeAvailable: true,
            NativeProfileLabel: "WAR",
            BossModReady: true,
            WrathComboReady: true,
            RotationSolverReady: true,
            NativeReady: true,
            BossModTelemetryCount: 5,
            BossModTelemetryRate: 40.0,
            BossModStopTelemetryCount: 0,
            BossModStopTelemetryRate: -1.0,
            BossModStopCompleteCount: 0,
            BossModStopCompleteRate: -1.0,
            BossModStopFailureCount: 0,
            BossModStopFailureRate: -1.0,
            WrathComboTelemetryCount: 0,
            WrathComboTelemetryRate: -1.0,
            WrathComboStopTelemetryCount: 0,
            WrathComboStopTelemetryRate: -1.0,
            WrathComboStopCompleteCount: 0,
            WrathComboStopCompleteRate: -1.0,
            WrathComboStopFailureCount: 0,
            WrathComboStopFailureRate: -1.0,
            RotationSolverTelemetryCount: 0,
            RotationSolverTelemetryRate: -1.0,
            RotationSolverStopTelemetryCount: 0,
            RotationSolverStopTelemetryRate: -1.0,
            RotationSolverStopCompleteCount: 0,
            RotationSolverStopCompleteRate: -1.0,
            RotationSolverStopFailureCount: 0,
            RotationSolverStopFailureRate: -1.0,
            ContextualTelemetrySampleThreshold: 5,
            TelemetryDisableThreshold: 50.0,
            TelemetryLowThreshold: 60.0,
            TelemetryHealthyThreshold: 85.0,
            StopTelemetrySampleThreshold: 3,
            StopTelemetryLowThreshold: 50.0,
            StopTelemetryHealthyThreshold: 80.0,
            StopOutcomeDeltaThreshold: 20.0,
            StartTelemetryLowPenalty: 8,
            StartTelemetryHealthyBonus: 6,
            StopTelemetryLowPenalty: 5,
            StopTelemetryHealthyBonus: 3,
            StopOutcomeConfidenceAdjustment: 3);

        var candidates = service.BuildCandidates(context);
        var bossMod = Assert.Single(candidates, candidate => candidate.Engine == CombatEngineKind.BossModReborn);

        Assert.False(bossMod.Available);
        Assert.Contains("start telemetry unreliable", bossMod.Reason);
    }

    [Fact]
    public void BuildCandidates_BoostsNativeWhenExternalBackendsAreUnavailable()
    {
        var service = new AdaptiveCombatScoringService();
        var context = new AdaptiveCombatScoringContext(
            Behavior: FateBehaviorType.GenericCombat,
            TerritoryTypeRowId: 131u,
            JobId: 21u,
            FateKey: "131|fate-b",
            LearnedSwarmPressure: false,
            LearnedRequireExistingCombat: false,
            LearnedOnlyAttackInCombat: false,
            LearnedPosture: string.Empty,
            BossModAvailable: false,
            WrathComboAvailable: false,
            WrathComboJobReady: false,
            RotationSolverAvailable: false,
            RotationSolverHasEvidence: false,
            NativeAvailable: true,
            NativeProfileLabel: "PLD",
            BossModReady: false,
            WrathComboReady: false,
            RotationSolverReady: false,
            NativeReady: true,
            BossModTelemetryCount: 0,
            BossModTelemetryRate: -1.0,
            BossModStopTelemetryCount: 0,
            BossModStopTelemetryRate: -1.0,
            BossModStopCompleteCount: 0,
            BossModStopCompleteRate: -1.0,
            BossModStopFailureCount: 0,
            BossModStopFailureRate: -1.0,
            WrathComboTelemetryCount: 0,
            WrathComboTelemetryRate: -1.0,
            WrathComboStopTelemetryCount: 0,
            WrathComboStopTelemetryRate: -1.0,
            WrathComboStopCompleteCount: 0,
            WrathComboStopCompleteRate: -1.0,
            WrathComboStopFailureCount: 0,
            WrathComboStopFailureRate: -1.0,
            RotationSolverTelemetryCount: 0,
            RotationSolverTelemetryRate: -1.0,
            RotationSolverStopTelemetryCount: 0,
            RotationSolverStopTelemetryRate: -1.0,
            RotationSolverStopCompleteCount: 0,
            RotationSolverStopCompleteRate: -1.0,
            RotationSolverStopFailureCount: 0,
            RotationSolverStopFailureRate: -1.0,
            ContextualTelemetrySampleThreshold: 5,
            TelemetryDisableThreshold: 50.0,
            TelemetryLowThreshold: 60.0,
            TelemetryHealthyThreshold: 85.0,
            StopTelemetrySampleThreshold: 3,
            StopTelemetryLowThreshold: 50.0,
            StopTelemetryHealthyThreshold: 80.0,
            StopOutcomeDeltaThreshold: 20.0,
            StartTelemetryLowPenalty: 8,
            StartTelemetryHealthyBonus: 6,
            StopTelemetryLowPenalty: 5,
            StopTelemetryHealthyBonus: 3,
            StopOutcomeConfidenceAdjustment: 3);

        var candidates = service.BuildCandidates(context);
        var native = Assert.Single(candidates, candidate => candidate.Engine == CombatEngineKind.InternalTactical);

        Assert.True(native.Available);
        Assert.True(native.Ready);
        Assert.Contains("no external combat addon is ready", native.Reason);
        Assert.Contains("profile PLD", native.Reason);
    }

    [Fact]
    public void BuildCandidates_DoesNotApplyContextualPenaltyBelowSampleThreshold()
    {
        var service = new AdaptiveCombatScoringService();
        var context = new AdaptiveCombatScoringContext(
            Behavior: FateBehaviorType.GenericCombat,
            TerritoryTypeRowId: 132u,
            JobId: 34u,
            FateKey: "132|fate-c",
            LearnedSwarmPressure: false,
            LearnedRequireExistingCombat: false,
            LearnedOnlyAttackInCombat: false,
            LearnedPosture: string.Empty,
            BossModAvailable: true,
            WrathComboAvailable: true,
            WrathComboJobReady: true,
            RotationSolverAvailable: true,
            RotationSolverHasEvidence: false,
            NativeAvailable: true,
            NativeProfileLabel: "SAM",
            BossModReady: true,
            WrathComboReady: true,
            RotationSolverReady: true,
            NativeReady: true,
            BossModTelemetryCount: 4,
            BossModTelemetryRate: 10.0,
            BossModStopTelemetryCount: 0,
            BossModStopTelemetryRate: -1.0,
            BossModStopCompleteCount: 0,
            BossModStopCompleteRate: -1.0,
            BossModStopFailureCount: 0,
            BossModStopFailureRate: -1.0,
            WrathComboTelemetryCount: 0,
            WrathComboTelemetryRate: -1.0,
            WrathComboStopTelemetryCount: 0,
            WrathComboStopTelemetryRate: -1.0,
            WrathComboStopCompleteCount: 0,
            WrathComboStopCompleteRate: -1.0,
            WrathComboStopFailureCount: 0,
            WrathComboStopFailureRate: -1.0,
            RotationSolverTelemetryCount: 0,
            RotationSolverTelemetryRate: -1.0,
            RotationSolverStopTelemetryCount: 0,
            RotationSolverStopTelemetryRate: -1.0,
            RotationSolverStopCompleteCount: 0,
            RotationSolverStopCompleteRate: -1.0,
            RotationSolverStopFailureCount: 0,
            RotationSolverStopFailureRate: -1.0,
            ContextualTelemetrySampleThreshold: 5,
            TelemetryDisableThreshold: 50.0,
            TelemetryLowThreshold: 60.0,
            TelemetryHealthyThreshold: 85.0,
            StopTelemetrySampleThreshold: 3,
            StopTelemetryLowThreshold: 50.0,
            StopTelemetryHealthyThreshold: 80.0,
            StopOutcomeDeltaThreshold: 20.0,
            StartTelemetryLowPenalty: 8,
            StartTelemetryHealthyBonus: 6,
            StopTelemetryLowPenalty: 5,
            StopTelemetryHealthyBonus: 3,
            StopOutcomeConfidenceAdjustment: 3);

        var candidates = service.BuildCandidates(context);
        var bossMod = Assert.Single(candidates, candidate => candidate.Engine == CombatEngineKind.BossModReborn);

        Assert.True(bossMod.Available);
        Assert.DoesNotContain("start telemetry unreliable", bossMod.Reason);
    }

    [Fact]
    public void BuildCandidates_AppliesStopOutcomeSignal_WhenSamplesAreEnough()
    {
        var service = new AdaptiveCombatScoringService();
        var context = new AdaptiveCombatScoringContext(
            Behavior: FateBehaviorType.GenericCombat,
            TerritoryTypeRowId: 133u,
            JobId: 24u,
            FateKey: "133|fate-d",
            LearnedSwarmPressure: false,
            LearnedRequireExistingCombat: false,
            LearnedOnlyAttackInCombat: false,
            LearnedPosture: string.Empty,
            BossModAvailable: true,
            WrathComboAvailable: true,
            WrathComboJobReady: true,
            RotationSolverAvailable: true,
            RotationSolverHasEvidence: false,
            NativeAvailable: true,
            NativeProfileLabel: "NIN",
            BossModReady: true,
            WrathComboReady: true,
            RotationSolverReady: true,
            NativeReady: true,
            BossModTelemetryCount: 0,
            BossModTelemetryRate: -1.0,
            BossModStopTelemetryCount: 3,
            BossModStopTelemetryRate: 45.0,
            BossModStopCompleteCount: 0,
            BossModStopCompleteRate: -1.0,
            BossModStopFailureCount: 0,
            BossModStopFailureRate: -1.0,
            WrathComboTelemetryCount: 0,
            WrathComboTelemetryRate: -1.0,
            WrathComboStopTelemetryCount: 0,
            WrathComboStopTelemetryRate: -1.0,
            WrathComboStopCompleteCount: 0,
            WrathComboStopCompleteRate: -1.0,
            WrathComboStopFailureCount: 0,
            WrathComboStopFailureRate: -1.0,
            RotationSolverTelemetryCount: 0,
            RotationSolverTelemetryRate: -1.0,
            RotationSolverStopTelemetryCount: 0,
            RotationSolverStopTelemetryRate: -1.0,
            RotationSolverStopCompleteCount: 0,
            RotationSolverStopCompleteRate: -1.0,
            RotationSolverStopFailureCount: 0,
            RotationSolverStopFailureRate: -1.0,
            ContextualTelemetrySampleThreshold: 5,
            TelemetryDisableThreshold: 50.0,
            TelemetryLowThreshold: 60.0,
            TelemetryHealthyThreshold: 85.0,
            StopTelemetrySampleThreshold: 3,
            StopTelemetryLowThreshold: 50.0,
            StopTelemetryHealthyThreshold: 80.0,
            StopOutcomeDeltaThreshold: 20.0,
            StartTelemetryLowPenalty: 8,
            StartTelemetryHealthyBonus: 6,
            StopTelemetryLowPenalty: 5,
            StopTelemetryHealthyBonus: 3,
            StopOutcomeConfidenceAdjustment: 3);

        var candidates = service.BuildCandidates(context);
        var bossMod = Assert.Single(candidates, candidate => candidate.Engine == CombatEngineKind.BossModReborn);

        Assert.Contains("stop success weak", bossMod.Reason);
    }

    [Fact]
    public void BuildCandidates_AppliesOutcomeConfidenceSignal_WhenOutcomeSamplesAreEnough()
    {
        var service = new AdaptiveCombatScoringService();
        var context = new AdaptiveCombatScoringContext(
            Behavior: FateBehaviorType.GenericCombat,
            TerritoryTypeRowId: 134u,
            JobId: 25u,
            FateKey: "134|fate-e",
            LearnedSwarmPressure: false,
            LearnedRequireExistingCombat: false,
            LearnedOnlyAttackInCombat: false,
            LearnedPosture: string.Empty,
            BossModAvailable: true,
            WrathComboAvailable: true,
            WrathComboJobReady: true,
            RotationSolverAvailable: true,
            RotationSolverHasEvidence: false,
            NativeAvailable: true,
            NativeProfileLabel: "RPR",
            BossModReady: true,
            WrathComboReady: true,
            RotationSolverReady: true,
            NativeReady: true,
            BossModTelemetryCount: 0,
            BossModTelemetryRate: -1.0,
            BossModStopTelemetryCount: 0,
            BossModStopTelemetryRate: -1.0,
            BossModStopCompleteCount: 3,
            BossModStopCompleteRate: 100.0,
            BossModStopFailureCount: 3,
            BossModStopFailureRate: 0.0,
            WrathComboTelemetryCount: 0,
            WrathComboTelemetryRate: -1.0,
            WrathComboStopTelemetryCount: 0,
            WrathComboStopTelemetryRate: -1.0,
            WrathComboStopCompleteCount: 0,
            WrathComboStopCompleteRate: -1.0,
            WrathComboStopFailureCount: 0,
            WrathComboStopFailureRate: -1.0,
            RotationSolverTelemetryCount: 0,
            RotationSolverTelemetryRate: -1.0,
            RotationSolverStopTelemetryCount: 0,
            RotationSolverStopTelemetryRate: -1.0,
            RotationSolverStopCompleteCount: 0,
            RotationSolverStopCompleteRate: -1.0,
            RotationSolverStopFailureCount: 0,
            RotationSolverStopFailureRate: -1.0,
            ContextualTelemetrySampleThreshold: 5,
            TelemetryDisableThreshold: 50.0,
            TelemetryLowThreshold: 60.0,
            TelemetryHealthyThreshold: 85.0,
            StopTelemetrySampleThreshold: 3,
            StopTelemetryLowThreshold: 50.0,
            StopTelemetryHealthyThreshold: 80.0,
            StopOutcomeDeltaThreshold: 20.0,
            StartTelemetryLowPenalty: 8,
            StartTelemetryHealthyBonus: 6,
            StopTelemetryLowPenalty: 5,
            StopTelemetryHealthyBonus: 3,
            StopOutcomeConfidenceAdjustment: 3);

        var candidates = service.BuildCandidates(context);
        var bossMod = Assert.Single(candidates, candidate => candidate.Engine == CombatEngineKind.BossModReborn);

        Assert.Contains("stop outcome confidence strong", bossMod.Reason);
    }

    [Fact]
    public void BuildCandidates_UsesConfigurableThresholdsAndWeights()
    {
        var service = new AdaptiveCombatScoringService();
        var baseContext = new AdaptiveCombatScoringContext(
            Behavior: FateBehaviorType.GenericCombat,
            TerritoryTypeRowId: 135u,
            JobId: 26u,
            FateKey: "135|fate-f",
            LearnedSwarmPressure: false,
            LearnedRequireExistingCombat: false,
            LearnedOnlyAttackInCombat: false,
            LearnedPosture: string.Empty,
            BossModAvailable: true,
            WrathComboAvailable: true,
            WrathComboJobReady: true,
            RotationSolverAvailable: true,
            RotationSolverHasEvidence: false,
            NativeAvailable: true,
            NativeProfileLabel: "DRG",
            BossModReady: true,
            WrathComboReady: true,
            RotationSolverReady: true,
            NativeReady: true,
            BossModTelemetryCount: 4,
            BossModTelemetryRate: 55.0,
            BossModStopTelemetryCount: 0,
            BossModStopTelemetryRate: -1.0,
            BossModStopCompleteCount: 0,
            BossModStopCompleteRate: -1.0,
            BossModStopFailureCount: 0,
            BossModStopFailureRate: -1.0,
            WrathComboTelemetryCount: 0,
            WrathComboTelemetryRate: -1.0,
            WrathComboStopTelemetryCount: 0,
            WrathComboStopTelemetryRate: -1.0,
            WrathComboStopCompleteCount: 0,
            WrathComboStopCompleteRate: -1.0,
            WrathComboStopFailureCount: 0,
            WrathComboStopFailureRate: -1.0,
            RotationSolverTelemetryCount: 0,
            RotationSolverTelemetryRate: -1.0,
            RotationSolverStopTelemetryCount: 0,
            RotationSolverStopTelemetryRate: -1.0,
            RotationSolverStopCompleteCount: 0,
            RotationSolverStopCompleteRate: -1.0,
            RotationSolverStopFailureCount: 0,
            RotationSolverStopFailureRate: -1.0,
            ContextualTelemetrySampleThreshold: 5,
            TelemetryDisableThreshold: 50.0,
            TelemetryLowThreshold: 60.0,
            TelemetryHealthyThreshold: 85.0,
            StopTelemetrySampleThreshold: 3,
            StopTelemetryLowThreshold: 50.0,
            StopTelemetryHealthyThreshold: 80.0,
            StopOutcomeDeltaThreshold: 20.0,
            StartTelemetryLowPenalty: 8,
            StartTelemetryHealthyBonus: 6,
            StopTelemetryLowPenalty: 5,
            StopTelemetryHealthyBonus: 3,
            StopOutcomeConfidenceAdjustment: 3);

        var customContext = baseContext with
        {
            ContextualTelemetrySampleThreshold = 4,
            StartTelemetryLowPenalty = 12,
        };

        var baselineBossMod = Assert.Single(service.BuildCandidates(baseContext), c => c.Engine == CombatEngineKind.BossModReborn);
        var customBossMod = Assert.Single(service.BuildCandidates(customContext), c => c.Engine == CombatEngineKind.BossModReborn);

        Assert.True(customBossMod.Score < baselineBossMod.Score);
    }
}