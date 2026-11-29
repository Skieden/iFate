using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Fates;
using iFate.Services.Combat;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private string BuildAdaptiveCombatEngineSummary()
    {
        var candidates = this.BuildAdaptiveCombatCandidates(this.activeFateInteraction, liveFate: null);
        var available = candidates
            .Where(candidate => candidate.Available)
            .OrderByDescending(candidate => candidate.Score)
            .Select(candidate => this.GetCombatEngineDisplayName(candidate.Engine))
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
        var wrathComboAvailable = false;
        var rotationSolverAvailable = this.rotationSolverIpc.IsAvailable();
        var nativeProfile = this.GetCurrentNativeCombatProfile();
        var nativeAvailable = bossModAvailable || wrathComboAvailable || rotationSolverAvailable;
        var wrathJobReady = wrathComboAvailable
            && this.wrathComboIpc.TryIsCurrentJobAutoRotationReady(out var ready)
            && ready;

        ImGui.TextColored(
            bossModAvailable ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            $"BossMod: {(bossModAvailable ? "available" : "unavailable")}");
        ImGui.TextColored(
            wrathComboAvailable ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            $"Wrath Combo: {(wrathComboAvailable ? (wrathJobReady ? "available and current-job ready" : "available but current job is not ready") : "unavailable")}");
        ImGui.TextColored(
            rotationSolverAvailable ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            $"Rotation Solver Reborn: {(rotationSolverAvailable ? "available" : "unavailable")}");
        ImGui.TextColored(
            nativeAvailable ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            nativeAvailable
                ? "Internal rotation delegation is ready."
                : "Internal delegates skill execution to the providers above; basic profiles are disabled.");

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Adaptive selects a full rotation provider for the current job. Starter-attack fallback is disabled; configure a job rotation in RSR or BossMod.");

        if (this.activeFateInteraction is { } interaction)
        {
            var liveFate = this.GetLiveFateByKey(interaction.FateKey);
            var rankedCandidates = this.combatCoordinator.OrderAdaptiveCandidates(this.BuildAdaptiveCombatCandidates(interaction, liveFate));
            if (rankedCandidates.Count > 0)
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
                    ImGui.TextColored(statusColor, $"{this.GetCombatEngineDisplayName(candidate.Engine)}: {status} | score {candidate.Score} | {candidate.Reason}");
                }
            }
        }
    }

    private bool TryActivateAdaptiveCombat(FateInteractionState interaction, IFate? liveFate, bool preferNpcInteraction, bool force = false)
    {
        if (liveFate is null)
        {
            return false;
        }

        var candidates = this.combatCoordinator.OrderAdaptiveCandidates(this.BuildAdaptiveCombatCandidates(interaction, liveFate));
        foreach (var candidate in candidates)
        {
            if (!candidate.Ready)
            {
                continue;
            }

            var activated = this.TryActivatePlannedBackend(
                interaction,
                liveFate,
                preferNpcInteraction,
                this.combatCoordinator.BuildBackendInvocationPlan(candidate.Engine, allowOverride: force));
            if (!activated)
            {
                continue;
            }

            this.pluginLog?.Information(
                "Adaptive combat chose {Engine} for {FateName}; reason={Reason}, score={Score}, learnedPosture={Posture}, samples={Samples}",
                this.GetCombatEngineDisplayName(candidate.Engine),
                interaction.FateName,
                candidate.Reason,
                candidate.Score,
                string.IsNullOrWhiteSpace(interaction.LearnedCombatLabel) ? "calibrating" : interaction.LearnedCombatLabel,
                interaction.LearnedCombatSampleCount);
            return true;
        }

        this.SetRouteActionStatus("No full job rotation provider is ready. Configure RSR or a BossMod rotation preset.",new Vector4(.95f,.82f,.42f,1));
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
        var behavior = interaction?.PriorityForlornId is > 0 ? FateBehaviorType.GenericCombat : interaction?.Behavior ?? FateBehaviorType.GenericCombat;
        var territoryTypeRowId = interaction?.TerritoryTypeRowId ?? 0;
        var fateKey = interaction?.FateKey ?? string.Empty;
        var jobId = this.objectTable.LocalPlayer?.ClassJob.RowId ?? 0;
        var learnedRequireExistingCombat = interaction?.LearnedRequireExistingCombat ?? false;
        var learnedOnlyAttackInCombat = interaction?.LearnedOnlyAttackInCombat ?? false;
        var learnedPosture = interaction?.LearnedCombatLabel ?? string.Empty;

        var bossModAvailable = this.bossModIpc.IsAvailable();
        var wrathAvailable = false;
        var wrathJobReady = wrathAvailable
            && this.wrathComboIpc.TryIsCurrentJobAutoRotationReady(out var currentJobReady)
            && currentJobReady;
        var rotationAvailable = this.rotationSolverIpc.IsAvailable();
        var rotationHasEvidence = interaction is not null && this.HasRotationSolverCombatEvidence(interaction, liveFate);
        var nativeProfile = this.GetCurrentNativeCombatProfile();
        var nativeAvailable = false;

        var context = new AdaptiveCombatScoringContext(
            behavior,
            territoryTypeRowId,
            jobId,
            fateKey,
            learnedSwarmPressure,
            learnedRequireExistingCombat,
            learnedOnlyAttackInCombat,
            learnedPosture,
            bossModAvailable,
            wrathAvailable,
            wrathJobReady,
            rotationAvailable,
            rotationHasEvidence,
            nativeAvailable,
            nativeProfile?.Label ?? string.Empty,
            interaction is not null && this.ShouldUseBossModCombatEngine(interaction) && !this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.BossModReborn),
            interaction is not null && this.ShouldUseWrathComboCombatEngine(interaction),
            interaction is not null && this.ShouldUseRotationSolverCombatEngine(interaction, liveFate) && !this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.RotationSolverReborn),
            interaction is not null && this.ShouldUseNativeCombatEngine(interaction),
            this.configuration.AdaptiveCombatStopOutcomeDeltaThreshold,
            this.configuration.AdaptiveCombatStopOutcomeConfidenceAdjustment);

        return this.adaptiveCombatScoring.BuildCandidates(context)
            .Where(candidate => candidate.Engine is CombatEngineKind.BossModReborn or CombatEngineKind.RotationSolverReborn)
            .Select(candidate => this.configuration.CombatEngine == CombatEngineKind.InternalTactical
                ? candidate with { Score = candidate.Engine switch { CombatEngineKind.RotationSolverReborn => 1000, CombatEngineKind.WrathCombo => 900, _ => 800 } }
                : candidate).ToArray();
    }

}
