using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Fates;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly record struct AdaptiveCombatCandidate(
        CombatEngineKind Engine,
        int Score,
        string Reason,
        bool Available,
        bool Ready);

    private string BuildAdaptiveCombatEngineSummary()
    {
        var candidates = this.BuildAdaptiveCombatCandidates(this.activeFateInteraction, liveFate: null);
        var available = candidates
            .Where(candidate => candidate.Available)
            .OrderByDescending(candidate => candidate.Score)
            .Select(candidate => GetCombatEngineDisplayName(candidate.Engine))
            .Distinct()
            .ToArray();

        return available.Length == 0
            ? "iFate Adaptive is selected, but no supported combat addon is currently available."
            : $"iFate Adaptive ranks {string.Join(", ", available)} each time a combat FATE arms, then hands off to the best ready backend for that encounter.";
    }

    private void DrawAdaptiveCombatEngineSettings()
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "iFate Adaptive");

        var bossModAvailable = this.bossModIpc.IsAvailable();
        var wrathComboAvailable = this.wrathComboIpc.IsAvailable();
        var rotationSolverAvailable = this.rotationSolverIpc.IsAvailable();
        var nativeProfile = this.GetCurrentNativeCombatProfile();
        var nativeAvailable = nativeProfile is not null;
        var wrathJobReady = wrathComboAvailable
            && this.wrathComboIpc.TryIsCurrentJobAutoRotationReady(out var ready)
            && ready;

        ImGui.TextColored(
            bossModAvailable ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            $"BossMod Reborn: {(bossModAvailable ? "available" : "unavailable")}");
        ImGui.TextColored(
            wrathComboAvailable ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            $"Wrath Combo: {(wrathComboAvailable ? (wrathJobReady ? "available and current-job ready" : "available but current job is not ready") : "unavailable")}");
        ImGui.TextColored(
            rotationSolverAvailable ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            $"Rotation Solver Reborn: {(rotationSolverAvailable ? "available" : "unavailable")}");
        ImGui.TextColored(
            nativeAvailable ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            nativeAvailable
                ? $"iFate Internal: available for the current job via {nativeProfile!.Label}"
                : "iFate Internal: unavailable for the current job (initial coverage excludes BLU, VPR, and PCT)");

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Adaptive mode uses the best parts of your installed combat addons, then falls back to iFate Internal when a built-in target scorer, hard-target controller, and first-party GCD executor are the safer option for the current job.");

        if (this.activeFateInteraction is { } interaction)
        {
            var liveFate = this.GetLiveFateByKey(interaction.FateKey);
            var rankedCandidates = this.BuildAdaptiveCombatCandidates(interaction, liveFate)
                .OrderByDescending(candidate => candidate.Ready)
                .ThenByDescending(candidate => candidate.Score)
                .ToArray();
            if (rankedCandidates.Length > 0)
            {
                ImGui.Spacing();
                ImGui.TextColored(new Vector4(0.68f, 0.80f, 0.95f, 1f), $"Adaptive ranking for {interaction.FateName}:");
                foreach (var candidate in rankedCandidates)
                {
                    var statusColor = candidate.Ready
                        ? new Vector4(0.44f, 0.86f, 0.58f, 1f)
                        : candidate.Available
                            ? new Vector4(0.95f, 0.78f, 0.34f, 1f)
                            : new Vector4(0.92f, 0.42f, 0.42f, 1f);
                    var status = candidate.Ready
                        ? "ready"
                        : candidate.Available
                            ? "available but gated"
                            : "unavailable";
                    ImGui.TextColored(statusColor, $"{GetCombatEngineDisplayName(candidate.Engine)}: {status} | score {candidate.Score} | {candidate.Reason}");
                }
            }
        }
    }

    private bool TryActivateAdaptiveCombat(FateInteractionState interaction, IFate? liveFate, bool preferNpcInteraction)
    {
        if (liveFate is null)
        {
            return false;
        }

        var candidates = this.BuildAdaptiveCombatCandidates(interaction, liveFate)
            .OrderByDescending(candidate => candidate.Ready)
            .ThenByDescending(candidate => candidate.Score)
            .ToArray();
        foreach (var candidate in candidates)
        {
            if (!candidate.Ready)
            {
                continue;
            }

            var activated = candidate.Engine switch
            {
                CombatEngineKind.BossModReborn => !this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.BossModReborn)
                    ? this.TryActivateBossModCombat(interaction, liveFate, preferNpcInteraction)
                    : false,
                CombatEngineKind.InternalTactical => this.TryActivateNativeCombat(interaction, liveFate, preferNpcInteraction),
                CombatEngineKind.WrathCombo => this.TryActivateWrathComboCombat(interaction, liveFate, preferNpcInteraction),
                CombatEngineKind.RotationSolverReborn => !this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.RotationSolverReborn)
                    ? this.TryActivateRotationSolverCombat(interaction, liveFate, preferNpcInteraction)
                    : false,
                _ => false,
            };
            if (!activated)
            {
                continue;
            }

            this.pluginLog?.Information(
                "Adaptive combat chose {Engine} for {FateName}; reason={Reason}, score={Score}, learnedPosture={Posture}, samples={Samples}",
                GetCombatEngineDisplayName(candidate.Engine),
                interaction.FateName,
                candidate.Reason,
                candidate.Score,
                string.IsNullOrWhiteSpace(interaction.LearnedCombatLabel) ? "calibrating" : interaction.LearnedCombatLabel,
                interaction.LearnedCombatSampleCount);
            return true;
        }

        return false;
    }

    private IReadOnlyList<AdaptiveCombatCandidate> BuildAdaptiveCombatCandidates(FateInteractionState? interaction, IFate? liveFate)
    {
        var localPlayer = this.objectTable.LocalPlayer;
        var radar = interaction is not null && liveFate is not null && localPlayer is not null
            ? this.BuildCombatRadarSnapshot(interaction, liveFate, localPlayer.Position)
            : null;
        var sensedHostileCount = radar?.Contacts.Count ?? 0;
        var sensedPrimaryClusterSize = radar?.PrimaryCluster?.Contacts.Count ?? 0;
        var learnedSwarmPressure = interaction is not null && (interaction.LearningPeakNearbyHostiles >= 4 || sensedPrimaryClusterSize >= 4 || sensedHostileCount >= 5);
        var behavior = interaction?.Behavior ?? FateBehaviorType.GenericCombat;
        var learnedRequireExistingCombat = interaction?.LearnedRequireExistingCombat ?? false;
        var learnedOnlyAttackInCombat = interaction?.LearnedOnlyAttackInCombat ?? false;
        var learnedPosture = interaction?.LearnedCombatLabel ?? string.Empty;

        var bossModAvailable = this.bossModIpc.IsAvailable();
        var wrathAvailable = this.wrathComboIpc.IsAvailable();
        var wrathJobReady = wrathAvailable
            && this.wrathComboIpc.TryIsCurrentJobAutoRotationReady(out var currentJobReady)
            && currentJobReady;
        var rotationAvailable = this.rotationSolverIpc.IsAvailable();
        var rotationHasEvidence = interaction is not null && this.HasRotationSolverCombatEvidence(interaction, liveFate);
        var nativeProfile = this.GetCurrentNativeCombatProfile();
        var nativeAvailable = nativeProfile is not null;

        var candidates = new List<AdaptiveCombatCandidate>(4);

        var bossModScore = 20;
        var bossModReasonParts = new List<string>();
        if (behavior is FateBehaviorType.BossCombat or FateBehaviorType.DefenseObjective)
        {
            bossModScore += 35;
            bossModReasonParts.Add("boss or defense encounter");
        }
        else
        {
            bossModScore += 12;
            bossModReasonParts.Add("stable preset-driven combat");
        }

        if (learnedSwarmPressure)
        {
            bossModScore += 14;
            bossModReasonParts.Add("swarm pressure favors stronger preset targeting");
        }

        if (learnedRequireExistingCombat)
        {
            bossModScore -= 10;
            bossModReasonParts.Add("adaptive learning prefers mobs to commit first");
        }

        candidates.Add(new AdaptiveCombatCandidate(
            CombatEngineKind.BossModReborn,
            bossModScore,
            string.Join(", ", bossModReasonParts),
            bossModAvailable,
            bossModAvailable && interaction is not null && this.ShouldUseBossModCombatEngine(interaction) && !this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.BossModReborn)));

        var wrathScore = 18;
        var wrathReasonParts = new List<string>();
        if (behavior == FateBehaviorType.GenericCombat)
        {
            wrathScore += 20;
            wrathReasonParts.Add("open-world combat favors lease-based control");
        }
        else
        {
            wrathScore += 10;
            wrathReasonParts.Add("lease-based control is reliable once the field is clear");
        }

        if (learnedRequireExistingCombat)
        {
            wrathScore += 20;
            wrathReasonParts.Add("adaptive learning wants only-in-combat activation");
        }

        if (learnedOnlyAttackInCombat)
        {
            wrathScore += 12;
            wrathReasonParts.Add("learned posture prefers conservative pulls");
        }

        if (learnedSwarmPressure)
        {
            wrathScore += 8;
            wrathReasonParts.Add("dense target packs reward simple lease handoff");
        }

        candidates.Add(new AdaptiveCombatCandidate(
            CombatEngineKind.WrathCombo,
            wrathScore,
            string.Join(", ", wrathReasonParts),
            wrathAvailable,
            wrathJobReady && interaction is not null && this.ShouldUseWrathComboCombatEngine(interaction)));

        var rotationScore = 16;
        var rotationReasonParts = new List<string>();
        if (behavior == FateBehaviorType.GenericCombat)
        {
            rotationScore += 18;
            rotationReasonParts.Add("general combat favors continuous frame analysis");
        }
        else
        {
            rotationScore += 8;
            rotationReasonParts.Add("frame analysis remains a strong fallback");
        }

        if (rotationHasEvidence)
        {
            rotationScore += 12;
            rotationReasonParts.Add("live combat evidence is already present");
        }

        if (learnedRequireExistingCombat)
        {
            rotationScore -= 8;
            rotationReasonParts.Add("adaptive learning wants a later lease-free handoff");
        }

        if (!string.IsNullOrWhiteSpace(learnedPosture) && learnedPosture.Equals("Open fast", StringComparison.OrdinalIgnoreCase))
        {
            rotationScore += 10;
            rotationReasonParts.Add("learned posture rewards early solver activation");
        }

        candidates.Add(new AdaptiveCombatCandidate(
            CombatEngineKind.RotationSolverReborn,
            rotationScore,
            string.Join(", ", rotationReasonParts),
            rotationAvailable,
            rotationAvailable && interaction is not null && this.ShouldUseRotationSolverCombatEngine(interaction, liveFate) && !this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.RotationSolverReborn)));

        var nativeScore = 22;
        var nativeReasonParts = new List<string>();
        if (behavior == FateBehaviorType.GenericCombat)
        {
            nativeScore += 14;
            nativeReasonParts.Add("built-in target scoring fits open-world combat");
        }
        else
        {
            nativeScore += 8;
            nativeReasonParts.Add("built-in hard-target control is a safe fallback");
        }

        if (learnedSwarmPressure)
        {
            nativeScore += 10;
            nativeReasonParts.Add("dense packs reward internal cluster scoring");
        }

        if (learnedOnlyAttackInCombat)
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
            nativeAvailable
                ? string.Join(", ", nativeReasonParts.Append($"profile {nativeProfile!.Label}"))
                : "no internal action profile for the current job",
            nativeAvailable,
            nativeAvailable && interaction is not null && this.ShouldUseNativeCombatEngine(interaction)));

        return candidates;
    }
}
