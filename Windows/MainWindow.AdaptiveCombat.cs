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

        if (ImGui.CollapsingHeader("Adaptive telemetry tuning"))
        {
            var telemetryTuningChanged = false;
            var contextualSamples = this.configuration.AdaptiveCombatContextualTelemetrySampleThreshold;
            if (ImGui.SliderInt("Contextual start sample threshold", ref contextualSamples, 1, 30))
            {
                this.configuration.AdaptiveCombatContextualTelemetrySampleThreshold = contextualSamples;
                telemetryTuningChanged = true;
            }

            var disableThreshold = (float)this.configuration.AdaptiveCombatTelemetryDisableThreshold;
            if (ImGui.SliderFloat("Start disable threshold (%)", ref disableThreshold, 0f, 100f, "%.1f"))
            {
                this.configuration.AdaptiveCombatTelemetryDisableThreshold = disableThreshold;
                telemetryTuningChanged = true;
            }

            var lowThreshold = (float)this.configuration.AdaptiveCombatTelemetryLowThreshold;
            if (ImGui.SliderFloat("Start low threshold (%)", ref lowThreshold, 0f, 100f, "%.1f"))
            {
                this.configuration.AdaptiveCombatTelemetryLowThreshold = lowThreshold;
                telemetryTuningChanged = true;
            }

            var healthyThreshold = (float)this.configuration.AdaptiveCombatTelemetryHealthyThreshold;
            if (ImGui.SliderFloat("Start healthy threshold (%)", ref healthyThreshold, 0f, 100f, "%.1f"))
            {
                this.configuration.AdaptiveCombatTelemetryHealthyThreshold = healthyThreshold;
                telemetryTuningChanged = true;
            }

            var startLowPenalty = this.configuration.AdaptiveCombatStartTelemetryLowPenalty;
            if (ImGui.SliderInt("Start low penalty (score)", ref startLowPenalty, 0, 20))
            {
                this.configuration.AdaptiveCombatStartTelemetryLowPenalty = startLowPenalty;
                telemetryTuningChanged = true;
            }

            var startHealthyBonus = this.configuration.AdaptiveCombatStartTelemetryHealthyBonus;
            if (ImGui.SliderInt("Start healthy bonus (score)", ref startHealthyBonus, 0, 20))
            {
                this.configuration.AdaptiveCombatStartTelemetryHealthyBonus = startHealthyBonus;
                telemetryTuningChanged = true;
            }

            ImGui.Separator();

            var stopSamples = this.configuration.AdaptiveCombatStopTelemetrySampleThreshold;
            if (ImGui.SliderInt("Stop sample threshold", ref stopSamples, 1, 30))
            {
                this.configuration.AdaptiveCombatStopTelemetrySampleThreshold = stopSamples;
                telemetryTuningChanged = true;
            }

            var stopLowThreshold = (float)this.configuration.AdaptiveCombatStopTelemetryLowThreshold;
            if (ImGui.SliderFloat("Stop low threshold (%)", ref stopLowThreshold, 0f, 100f, "%.1f"))
            {
                this.configuration.AdaptiveCombatStopTelemetryLowThreshold = stopLowThreshold;
                telemetryTuningChanged = true;
            }

            var stopHealthyThreshold = (float)this.configuration.AdaptiveCombatStopTelemetryHealthyThreshold;
            if (ImGui.SliderFloat("Stop healthy threshold (%)", ref stopHealthyThreshold, 0f, 100f, "%.1f"))
            {
                this.configuration.AdaptiveCombatStopTelemetryHealthyThreshold = stopHealthyThreshold;
                telemetryTuningChanged = true;
            }

            var stopLowPenalty = this.configuration.AdaptiveCombatStopTelemetryLowPenalty;
            if (ImGui.SliderInt("Stop low penalty (score)", ref stopLowPenalty, 0, 20))
            {
                this.configuration.AdaptiveCombatStopTelemetryLowPenalty = stopLowPenalty;
                telemetryTuningChanged = true;
            }

            var stopHealthyBonus = this.configuration.AdaptiveCombatStopTelemetryHealthyBonus;
            if (ImGui.SliderInt("Stop healthy bonus (score)", ref stopHealthyBonus, 0, 20))
            {
                this.configuration.AdaptiveCombatStopTelemetryHealthyBonus = stopHealthyBonus;
                telemetryTuningChanged = true;
            }

            var outcomeDelta = (float)this.configuration.AdaptiveCombatStopOutcomeDeltaThreshold;
            if (ImGui.SliderFloat("Stop outcome delta threshold", ref outcomeDelta, 0f, 100f, "%.1f"))
            {
                this.configuration.AdaptiveCombatStopOutcomeDeltaThreshold = outcomeDelta;
                telemetryTuningChanged = true;
            }

            var outcomeAdjust = this.configuration.AdaptiveCombatStopOutcomeConfidenceAdjustment;
            if (ImGui.SliderInt("Stop outcome confidence adjust", ref outcomeAdjust, 0, 20))
            {
                this.configuration.AdaptiveCombatStopOutcomeConfidenceAdjustment = outcomeAdjust;
                telemetryTuningChanged = true;
            }

            if (ImGui.Button("Reset adaptive telemetry tuning defaults"))
            {
                this.ResetAdaptiveTelemetryTuningDefaults();
                this.configuration.Save();
            }

            ImGui.SameLine();
            if (ImGui.Button("Save adaptive telemetry tuning"))
            {
                this.configuration.Save();
            }

            if (telemetryTuningChanged)
            {
                ImGui.TextColored(new Vector4(0.95f, 0.78f, 0.34f, 1f), "Telemetry tuning changed. Click Save to persist.");
            }

            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), this.BuildAdaptiveTelemetryTuningSummary());
        }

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
        var territoryTypeRowId = interaction?.TerritoryTypeRowId ?? 0;
        var fateKey = interaction?.FateKey ?? string.Empty;
        var jobId = this.objectTable.LocalPlayer?.ClassJob.RowId ?? 0;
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

        // Aggregate IPC telemetry stats for external combat backends.
        double bossTelemetryRate = -1.0; int bossTelemetryCount = 0;
        double bossStopTelemetryRate = -1.0; int bossStopTelemetryCount = 0;
        double bossStopCompleteRate = -1.0; int bossStopCompleteCount = 0;
        double bossStopFailureRate = -1.0; int bossStopFailureCount = 0;
        double wrathTelemetryRate = -1.0; int wrathTelemetryCount = 0;
        double wrathStopTelemetryRate = -1.0; int wrathStopTelemetryCount = 0;
        double wrathStopCompleteRate = -1.0; int wrathStopCompleteCount = 0;
        double wrathStopFailureRate = -1.0; int wrathStopFailureCount = 0;
        double rotationTelemetryRate = -1.0; int rotationTelemetryCount = 0;
        double rotationStopTelemetryRate = -1.0; int rotationStopTelemetryCount = 0;
        double rotationStopCompleteRate = -1.0; int rotationStopCompleteCount = 0;
        double rotationStopFailureRate = -1.0; int rotationStopFailureCount = 0;
        try
        {
            if (this.combatTelemetry is { } telemetry)
            {
                var bossStats = telemetry.GetContextualStats(new CombatTelemetryContext("BossMod", territoryTypeRowId, jobId, behavior, fateKey, "Start"));
                var bossStopStats = telemetry.GetContextualStats(new CombatTelemetryContext("BossMod", territoryTypeRowId, jobId, behavior, fateKey, "Stop"));
                var bossStopCompleteStats = telemetry.GetContextualStopOutcomeStats(new CombatTelemetryContext("BossMod", territoryTypeRowId, jobId, behavior, fateKey, "Stop"), "fate-complete");
                var bossStopFailureStats = telemetry.GetContextualStopOutcomeStats(new CombatTelemetryContext("BossMod", territoryTypeRowId, jobId, behavior, fateKey, "Stop"), "failure-recovery");
                var wrathStats = telemetry.GetContextualStats(new CombatTelemetryContext("WrathCombo", territoryTypeRowId, jobId, behavior, fateKey, "Start"));
                var wrathStopStats = telemetry.GetContextualStats(new CombatTelemetryContext("WrathCombo", territoryTypeRowId, jobId, behavior, fateKey, "Stop"));
                var wrathStopCompleteStats = telemetry.GetContextualStopOutcomeStats(new CombatTelemetryContext("WrathCombo", territoryTypeRowId, jobId, behavior, fateKey, "Stop"), "fate-complete");
                var wrathStopFailureStats = telemetry.GetContextualStopOutcomeStats(new CombatTelemetryContext("WrathCombo", territoryTypeRowId, jobId, behavior, fateKey, "Stop"), "failure-recovery");
                var rotationStats = telemetry.GetContextualStats(new CombatTelemetryContext("RotationSolver", territoryTypeRowId, jobId, behavior, fateKey, "Start"));
                var rotationStopStats = telemetry.GetContextualStats(new CombatTelemetryContext("RotationSolver", territoryTypeRowId, jobId, behavior, fateKey, "Stop"));
                var rotationStopCompleteStats = telemetry.GetContextualStopOutcomeStats(new CombatTelemetryContext("RotationSolver", territoryTypeRowId, jobId, behavior, fateKey, "Stop"), "fate-complete");
                var rotationStopFailureStats = telemetry.GetContextualStopOutcomeStats(new CombatTelemetryContext("RotationSolver", territoryTypeRowId, jobId, behavior, fateKey, "Stop"), "failure-recovery");
                bossTelemetryCount = bossStats.Total;
                bossTelemetryRate = bossStats.SuccessRate;
                bossStopTelemetryCount = bossStopStats.Total;
                bossStopTelemetryRate = bossStopStats.SuccessRate;
                bossStopCompleteCount = bossStopCompleteStats.Total;
                bossStopCompleteRate = bossStopCompleteStats.SuccessRate;
                bossStopFailureCount = bossStopFailureStats.Total;
                bossStopFailureRate = bossStopFailureStats.SuccessRate;
                wrathTelemetryCount = wrathStats.Total;
                wrathTelemetryRate = wrathStats.SuccessRate;
                wrathStopTelemetryCount = wrathStopStats.Total;
                wrathStopTelemetryRate = wrathStopStats.SuccessRate;
                wrathStopCompleteCount = wrathStopCompleteStats.Total;
                wrathStopCompleteRate = wrathStopCompleteStats.SuccessRate;
                wrathStopFailureCount = wrathStopFailureStats.Total;
                wrathStopFailureRate = wrathStopFailureStats.SuccessRate;
                rotationTelemetryCount = rotationStats.Total;
                rotationTelemetryRate = rotationStats.SuccessRate;
                rotationStopTelemetryCount = rotationStopStats.Total;
                rotationStopTelemetryRate = rotationStopStats.SuccessRate;
                rotationStopCompleteCount = rotationStopCompleteStats.Total;
                rotationStopCompleteRate = rotationStopCompleteStats.SuccessRate;
                rotationStopFailureCount = rotationStopFailureStats.Total;
                rotationStopFailureRate = rotationStopFailureStats.SuccessRate;
            }
        }
        catch { }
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
            bossTelemetryCount,
            bossTelemetryRate,
            bossStopTelemetryCount,
            bossStopTelemetryRate,
            bossStopCompleteCount,
            bossStopCompleteRate,
            bossStopFailureCount,
            bossStopFailureRate,
            wrathTelemetryCount,
            wrathTelemetryRate,
            wrathStopTelemetryCount,
            wrathStopTelemetryRate,
            wrathStopCompleteCount,
            wrathStopCompleteRate,
            wrathStopFailureCount,
            wrathStopFailureRate,
            rotationTelemetryCount,
            rotationTelemetryRate,
            rotationStopTelemetryCount,
            rotationStopTelemetryRate,
            rotationStopCompleteCount,
            rotationStopCompleteRate,
            rotationStopFailureCount,
            rotationStopFailureRate,
            this.configuration.AdaptiveCombatContextualTelemetrySampleThreshold,
            this.configuration.AdaptiveCombatTelemetryDisableThreshold,
            this.configuration.AdaptiveCombatTelemetryLowThreshold,
            this.configuration.AdaptiveCombatTelemetryHealthyThreshold,
            this.configuration.AdaptiveCombatStopTelemetrySampleThreshold,
            this.configuration.AdaptiveCombatStopTelemetryLowThreshold,
            this.configuration.AdaptiveCombatStopTelemetryHealthyThreshold,
            this.configuration.AdaptiveCombatStopOutcomeDeltaThreshold,
            this.configuration.AdaptiveCombatStartTelemetryLowPenalty,
            this.configuration.AdaptiveCombatStartTelemetryHealthyBonus,
            this.configuration.AdaptiveCombatStopTelemetryLowPenalty,
            this.configuration.AdaptiveCombatStopTelemetryHealthyBonus,
            this.configuration.AdaptiveCombatStopOutcomeConfidenceAdjustment);

        return this.adaptiveCombatScoring.BuildCandidates(context);
    }

    private void ResetAdaptiveTelemetryTuningDefaults()
    {
        this.configuration.AdaptiveCombatContextualTelemetrySampleThreshold = 5;
        this.configuration.AdaptiveCombatTelemetryDisableThreshold = 50.0;
        this.configuration.AdaptiveCombatTelemetryLowThreshold = 60.0;
        this.configuration.AdaptiveCombatTelemetryHealthyThreshold = 85.0;
        this.configuration.AdaptiveCombatStopTelemetrySampleThreshold = 3;
        this.configuration.AdaptiveCombatStopTelemetryLowThreshold = 50.0;
        this.configuration.AdaptiveCombatStopTelemetryHealthyThreshold = 80.0;
        this.configuration.AdaptiveCombatStopOutcomeDeltaThreshold = 20.0;
        this.configuration.AdaptiveCombatStartTelemetryLowPenalty = 8;
        this.configuration.AdaptiveCombatStartTelemetryHealthyBonus = 6;
        this.configuration.AdaptiveCombatStopTelemetryLowPenalty = 5;
        this.configuration.AdaptiveCombatStopTelemetryHealthyBonus = 3;
        this.configuration.AdaptiveCombatStopOutcomeConfidenceAdjustment = 3;
    }

    private string BuildAdaptiveTelemetryTuningSummary()
        => $"Effective profile: start samples>={this.configuration.AdaptiveCombatContextualTelemetrySampleThreshold}, disable<{this.configuration.AdaptiveCombatTelemetryDisableThreshold:0.#}%, low<{this.configuration.AdaptiveCombatTelemetryLowThreshold:0.#}%, healthy>{this.configuration.AdaptiveCombatTelemetryHealthyThreshold:0.#}% | stop samples>={this.configuration.AdaptiveCombatStopTelemetrySampleThreshold}, low<{this.configuration.AdaptiveCombatStopTelemetryLowThreshold:0.#}%, healthy>={this.configuration.AdaptiveCombatStopTelemetryHealthyThreshold:0.#}%, outcome delta>={this.configuration.AdaptiveCombatStopOutcomeDeltaThreshold:0.#}, outcome adjust={this.configuration.AdaptiveCombatStopOutcomeConfidenceAdjustment}";
}
