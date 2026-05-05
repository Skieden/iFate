using iFate;

namespace iFate.Services.Combat;

internal sealed class AdaptiveCombatScoringService
{
    public IReadOnlyList<AdaptiveCombatCandidate> BuildCandidates(AdaptiveCombatScoringContext context)
    {
        var bossModAvailable = context.BossModAvailable;
        var wrathAvailable = context.WrathComboAvailable;
        var rotationAvailable = context.RotationSolverAvailable;
        var candidates = new List<AdaptiveCombatCandidate>(4);

        var bossModScore = 20;
        var bossModReasonParts = new List<string>();
        if (context.Behavior is FateBehaviorType.BossCombat or FateBehaviorType.DefenseObjective)
        {
            bossModScore += 35;
            bossModReasonParts.Add("boss or defense encounter");
        }
        else
        {
            bossModScore += 12;
            bossModReasonParts.Add("stable preset-driven combat");
        }

        if (context.LearnedSwarmPressure)
        {
            bossModScore += 14;
            bossModReasonParts.Add("swarm pressure favors stronger preset targeting");
        }

        if (context.LearnedRequireExistingCombat)
        {
            bossModScore -= 10;
            bossModReasonParts.Add("adaptive learning prefers mobs to commit first");
        }

        if (context.BossModTelemetryCount >= context.ContextualTelemetrySampleThreshold && context.BossModTelemetryRate >= 0.0)
        {
            if (context.BossModTelemetryRate < context.TelemetryDisableThreshold)
            {
                bossModAvailable = false;
                bossModReasonParts.Add($"start telemetry unreliable ({context.BossModTelemetryRate:0.0}% success)");
            }
            else if (context.BossModTelemetryRate < context.TelemetryLowThreshold)
            {
                bossModScore -= context.StartTelemetryLowPenalty;
                bossModReasonParts.Add($"start telemetry low ({context.BossModTelemetryRate:0.0}% success)");
            }
            else if (context.BossModTelemetryRate > context.TelemetryHealthyThreshold)
            {
                bossModScore += context.StartTelemetryHealthyBonus;
                bossModReasonParts.Add($"start telemetry healthy ({context.BossModTelemetryRate:0.0}% success)");
            }
        }

        if (context.BossModStopTelemetryCount >= context.StopTelemetrySampleThreshold && context.BossModStopTelemetryRate >= 0.0)
        {
            if (context.BossModStopTelemetryRate < context.StopTelemetryLowThreshold)
            {
                bossModScore -= context.StopTelemetryLowPenalty;
                bossModReasonParts.Add($"stop success weak ({context.BossModStopTelemetryRate:0.0}% success)");
            }
            else if (context.BossModStopTelemetryRate >= context.StopTelemetryHealthyThreshold)
            {
                bossModScore += context.StopTelemetryHealthyBonus;
                bossModReasonParts.Add($"stop success stable ({context.BossModStopTelemetryRate:0.0}% success)");
            }
        }
        if (context.BossModStopCompleteCount >= context.StopTelemetrySampleThreshold
            && context.BossModStopFailureCount >= context.StopTelemetrySampleThreshold
            && context.BossModStopCompleteRate >= 0.0
            && context.BossModStopFailureRate >= 0.0)
        {
            var delta = context.BossModStopCompleteRate - context.BossModStopFailureRate;
            if (delta >= context.StopOutcomeDeltaThreshold)
            {
                bossModScore += context.StopOutcomeConfidenceAdjustment;
                bossModReasonParts.Add($"stop outcome confidence strong (+{delta:0.0})");
            }
            else if (delta <= -context.StopOutcomeDeltaThreshold)
            {
                bossModScore -= context.StopOutcomeConfidenceAdjustment;
                bossModReasonParts.Add($"stop outcome confidence weak ({delta:0.0})");
            }
        }

        candidates.Add(new AdaptiveCombatCandidate(
            CombatEngineKind.BossModReborn,
            bossModScore,
            string.Join(", ", bossModReasonParts),
            bossModAvailable,
            bossModAvailable && context.BossModReady));

        var wrathScore = 18;
        var wrathReasonParts = new List<string>();
        if (context.Behavior == FateBehaviorType.GenericCombat)
        {
            wrathScore += 20;
            wrathReasonParts.Add("open-world combat favors lease-based control");
        }
        else
        {
            wrathScore += 10;
            wrathReasonParts.Add("lease-based control is reliable once the field is clear");
        }

        if (context.LearnedRequireExistingCombat)
        {
            wrathScore += 20;
            wrathReasonParts.Add("adaptive learning wants only-in-combat activation");
        }

        if (context.LearnedOnlyAttackInCombat)
        {
            wrathScore += 12;
            wrathReasonParts.Add("learned posture prefers conservative pulls");
        }

        if (context.LearnedSwarmPressure)
        {
            wrathScore += 8;
            wrathReasonParts.Add("dense target packs reward simple lease handoff");
        }

        if (context.WrathComboTelemetryCount >= context.ContextualTelemetrySampleThreshold && context.WrathComboTelemetryRate >= 0.0)
        {
            if (context.WrathComboTelemetryRate < context.TelemetryDisableThreshold)
            {
                wrathAvailable = false;
                wrathReasonParts.Add($"start telemetry unreliable ({context.WrathComboTelemetryRate:0.0}% success)");
            }
            else if (context.WrathComboTelemetryRate < context.TelemetryLowThreshold)
            {
                wrathScore -= context.StartTelemetryLowPenalty;
                wrathReasonParts.Add($"start telemetry low ({context.WrathComboTelemetryRate:0.0}% success)");
            }
            else if (context.WrathComboTelemetryRate > context.TelemetryHealthyThreshold)
            {
                wrathScore += context.StartTelemetryHealthyBonus;
                wrathReasonParts.Add($"start telemetry healthy ({context.WrathComboTelemetryRate:0.0}% success)");
            }
        }

        if (context.WrathComboStopTelemetryCount >= context.StopTelemetrySampleThreshold && context.WrathComboStopTelemetryRate >= 0.0)
        {
            if (context.WrathComboStopTelemetryRate < context.StopTelemetryLowThreshold)
            {
                wrathScore -= context.StopTelemetryLowPenalty;
                wrathReasonParts.Add($"stop success weak ({context.WrathComboStopTelemetryRate:0.0}% success)");
            }
            else if (context.WrathComboStopTelemetryRate >= context.StopTelemetryHealthyThreshold)
            {
                wrathScore += context.StopTelemetryHealthyBonus;
                wrathReasonParts.Add($"stop success stable ({context.WrathComboStopTelemetryRate:0.0}% success)");
            }
        }
        if (context.WrathComboStopCompleteCount >= context.StopTelemetrySampleThreshold
            && context.WrathComboStopFailureCount >= context.StopTelemetrySampleThreshold
            && context.WrathComboStopCompleteRate >= 0.0
            && context.WrathComboStopFailureRate >= 0.0)
        {
            var delta = context.WrathComboStopCompleteRate - context.WrathComboStopFailureRate;
            if (delta >= context.StopOutcomeDeltaThreshold)
            {
                wrathScore += context.StopOutcomeConfidenceAdjustment;
                wrathReasonParts.Add($"stop outcome confidence strong (+{delta:0.0})");
            }
            else if (delta <= -context.StopOutcomeDeltaThreshold)
            {
                wrathScore -= context.StopOutcomeConfidenceAdjustment;
                wrathReasonParts.Add($"stop outcome confidence weak ({delta:0.0})");
            }
        }

        candidates.Add(new AdaptiveCombatCandidate(
            CombatEngineKind.WrathCombo,
            wrathScore,
            string.Join(", ", wrathReasonParts),
            wrathAvailable,
            context.WrathComboJobReady && context.WrathComboReady));

        var rotationScore = 16;
        var rotationReasonParts = new List<string>();
        if (context.Behavior == FateBehaviorType.GenericCombat)
        {
            rotationScore += 18;
            rotationReasonParts.Add("general combat favors continuous frame analysis");
        }
        else
        {
            rotationScore += 8;
            rotationReasonParts.Add("frame analysis remains a strong fallback");
        }

        if (context.RotationSolverHasEvidence)
        {
            rotationScore += 12;
            rotationReasonParts.Add("live combat evidence is already present");
        }

        if (context.LearnedRequireExistingCombat)
        {
            rotationScore -= 8;
            rotationReasonParts.Add("adaptive learning wants a later lease-free handoff");
        }

        if (!string.IsNullOrWhiteSpace(context.LearnedPosture) && context.LearnedPosture.Equals("Open fast", StringComparison.OrdinalIgnoreCase))
        {
            rotationScore += 10;
            rotationReasonParts.Add("learned posture rewards early solver activation");
        }

        if (context.RotationSolverTelemetryCount >= context.ContextualTelemetrySampleThreshold && context.RotationSolverTelemetryRate >= 0.0)
        {
            if (context.RotationSolverTelemetryRate < context.TelemetryDisableThreshold)
            {
                rotationAvailable = false;
                rotationReasonParts.Add($"start telemetry unreliable ({context.RotationSolverTelemetryRate:0.0}% success)");
            }
            else if (context.RotationSolverTelemetryRate < context.TelemetryLowThreshold)
            {
                rotationScore -= context.StartTelemetryLowPenalty;
                rotationReasonParts.Add($"start telemetry low ({context.RotationSolverTelemetryRate:0.0}% success)");
            }
            else if (context.RotationSolverTelemetryRate > context.TelemetryHealthyThreshold)
            {
                rotationScore += context.StartTelemetryHealthyBonus;
                rotationReasonParts.Add($"start telemetry healthy ({context.RotationSolverTelemetryRate:0.0}% success)");
            }
        }

        if (context.RotationSolverStopTelemetryCount >= context.StopTelemetrySampleThreshold && context.RotationSolverStopTelemetryRate >= 0.0)
        {
            if (context.RotationSolverStopTelemetryRate < context.StopTelemetryLowThreshold)
            {
                rotationScore -= context.StopTelemetryLowPenalty;
                rotationReasonParts.Add($"stop success weak ({context.RotationSolverStopTelemetryRate:0.0}% success)");
            }
            else if (context.RotationSolverStopTelemetryRate >= context.StopTelemetryHealthyThreshold)
            {
                rotationScore += context.StopTelemetryHealthyBonus;
                rotationReasonParts.Add($"stop success stable ({context.RotationSolverStopTelemetryRate:0.0}% success)");
            }
        }
        if (context.RotationSolverStopCompleteCount >= context.StopTelemetrySampleThreshold
            && context.RotationSolverStopFailureCount >= context.StopTelemetrySampleThreshold
            && context.RotationSolverStopCompleteRate >= 0.0
            && context.RotationSolverStopFailureRate >= 0.0)
        {
            var delta = context.RotationSolverStopCompleteRate - context.RotationSolverStopFailureRate;
            if (delta >= context.StopOutcomeDeltaThreshold)
            {
                rotationScore += context.StopOutcomeConfidenceAdjustment;
                rotationReasonParts.Add($"stop outcome confidence strong (+{delta:0.0})");
            }
            else if (delta <= -context.StopOutcomeDeltaThreshold)
            {
                rotationScore -= context.StopOutcomeConfidenceAdjustment;
                rotationReasonParts.Add($"stop outcome confidence weak ({delta:0.0})");
            }
        }

        candidates.Add(new AdaptiveCombatCandidate(
            CombatEngineKind.RotationSolverReborn,
            rotationScore,
            string.Join(", ", rotationReasonParts),
            rotationAvailable,
            rotationAvailable && context.RotationSolverReady));

        var nativeScore = 22;
        var nativeReasonParts = new List<string>();
        if (context.Behavior == FateBehaviorType.GenericCombat)
        {
            nativeScore += 14;
            nativeReasonParts.Add("built-in target scoring fits open-world combat");
        }
        else
        {
            nativeScore += 8;
            nativeReasonParts.Add("built-in hard-target control is a safe fallback");
        }

        if (context.LearnedSwarmPressure)
        {
            nativeScore += 10;
            nativeReasonParts.Add("dense packs reward internal cluster scoring");
        }

        if (context.LearnedOnlyAttackInCombat)
        {
            nativeScore += 8;
            nativeReasonParts.Add("learned posture prefers conservative internal opens");
        }

        if (!bossModAvailable && !wrathAvailable && !rotationAvailable)
        {
            nativeScore += 18;
            nativeReasonParts.Add("no external combat addon is ready");
        }

        candidates.Add(new AdaptiveCombatCandidate(
            CombatEngineKind.InternalTactical,
            nativeScore,
            context.NativeAvailable
                ? string.Join(", ", nativeReasonParts.Append($"profile {context.NativeProfileLabel}"))
                : "no internal action profile for the current job",
            context.NativeAvailable,
            context.NativeAvailable && context.NativeReady));

        return candidates;
    }
}