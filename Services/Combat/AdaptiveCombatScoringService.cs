using iFate;

namespace iFate.Services.Combat;

internal sealed class AdaptiveCombatScoringService
{
    public IReadOnlyList<AdaptiveCombatCandidate> BuildCandidates(AdaptiveCombatScoringContext context)
    {
        var bossModAvailable = context.BossModAvailable;
        var wrathAvailable = context.WrathComboAvailable;
        var rotationAvailable = context.RotationSolverAvailable;
        List<AdaptiveCombatCandidate> candidates = [];

        var bossModScore = 20;
        List<string> bossModReasonParts = [];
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

        candidates.Add(new AdaptiveCombatCandidate(
            CombatEngineKind.BossModReborn,
            bossModScore,
            string.Join(", ", bossModReasonParts),
            bossModAvailable,
            bossModAvailable && context.BossModReady));

        var wrathScore = 18;
        List<string> wrathReasonParts = [];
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

        candidates.Add(new AdaptiveCombatCandidate(
            CombatEngineKind.WrathCombo,
            wrathScore,
            string.Join(", ", wrathReasonParts),
            wrathAvailable,
            wrathAvailable && context.WrathComboReady));

        var rotationScore = 16;
        List<string> rotationReasonParts = [];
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

        candidates.Add(new AdaptiveCombatCandidate(
            CombatEngineKind.RotationSolverReborn,
            rotationScore,
            string.Join(", ", rotationReasonParts),
            rotationAvailable,
            rotationAvailable && context.RotationSolverReady));

        var nativeScore = 22;
        List<string> nativeReasonParts = [];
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
