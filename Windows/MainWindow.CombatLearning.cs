using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using BattleNpcSubKind = FFXIVClientStructs.FFXIV.Client.Game.Object.BattleNpcSubKind;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const float CombatLearningObservationRadius = 28f;
    internal const int CombatLearningSwarmHostileThreshold = 4;
    private const int CombatLearningMinimumSamplesForAdaptation = 4;
    private const int CombatLearningAttemptHistoryLimit = 24;
    private const int CombatLearningMobProfileLimit = 8;
    private const double CombatLearningPullInferenceSeconds = 3.5d;
    private const double CombatLearningStatusIntervalSeconds = 5d;
    private const double CombatLearningMostlyUndamagedThreshold = 0.95d;
    private const double CombatLearningPullWindowReadyRatio = 0.6d;
    private const float CombatLearningFateBoundsPadding = 3f;

    internal void ObserveActiveFateCombatLearning(FateInteractionState interaction, IFate? liveFate, Vector3 playerPosition)
    {
        if (!this.configuration.EnableAdaptiveCombatLearning || liveFate is null)
        {
            return;
        }

        var now = DateTime.UtcNow;
        interaction.LastCombatLearningObservationUtc = now;

        var nearbyTargets = this.GetNearbyFateBattleTargets(liveFate, playerPosition);
        interaction.LearningPeakNearbyHostiles = Math.Max(interaction.LearningPeakNearbyHostiles, nearbyTargets.Count);
        if (nearbyTargets.Count >= CombatLearningSwarmHostileThreshold)
        {
            interaction.LearningSawSwarmPressure = true;
        }

        var observationTarget = this.ResolveCombatLearningObservationTarget(nearbyTargets, playerPosition);
        if (observationTarget is not null)
        {
            var mobName = observationTarget.Name.ToString();
            var maxHp = (double)observationTarget.MaxHp;
            var currentHp = (double)observationTarget.CurrentHp;
            if (maxHp >= interaction.LearningPrimaryMobMaxHp || string.IsNullOrWhiteSpace(interaction.LearningPrimaryMobName))
            {
                interaction.LearningPrimaryMobName = mobName;
                interaction.LearningPrimaryMobMaxHp = maxHp;
            }

            if (maxHp > 0d && currentHp < maxHp)
            {
                interaction.LearningSawDamagedTarget = true;
            }
        }

        if (!interaction.LearningSawPotentialPullWindow
            && !this.condition[ConditionFlag.InCombat]
            && interaction.WorldInteractionAttempts == 0
            && interaction.UiActionCount == 0
            && nearbyTargets.Count > 0
            && this.HasLikelyPullWindow(nearbyTargets)
            && (now - interaction.ArmedUtc).TotalSeconds >= CombatLearningPullInferenceSeconds)
        {
            interaction.LearningSawPotentialPullWindow = true;
        }

        if (this.condition[ConditionFlag.InCombat] && interaction.LearningCombatStartedUtc == DateTime.MinValue)
        {
            interaction.LearningCombatStartedUtc = now;
            interaction.LearningTimeToCombatSeconds = Math.Max(0d, (now - interaction.ArmedUtc).TotalSeconds);
            interaction.LearningEnteredCombatBeforeInteraction = interaction.WorldInteractionAttempts == 0 && interaction.UiActionCount == 0;
            interaction.LearningSawAggroOnApproach = interaction.LearningEnteredCombatBeforeInteraction;

            if (observationTarget is not null)
            {
                var maxHp = (double)observationTarget.MaxHp;
                var currentHp = (double)observationTarget.CurrentHp;
                if (maxHp > 0d && currentHp < maxHp)
                {
                    interaction.LearningSawDamagedTarget = true;
                }
            }
        }
    }

    private CombatLearningDecision BuildCombatLearningDecision(string fateKey, string fateName, uint territoryTypeRowId)
    {
        if (!this.configuration.EnableAdaptiveCombatLearning)
        {
            return new CombatLearningDecision(false, false, "Adaptive learning off", "Adaptive combat learning is disabled.", false, false, 0, string.Empty);
        }

        var learning = this.combatLearningStore.GetMutableRecords().FirstOrDefault(record => string.Equals(record.FateKey, fateKey, StringComparison.Ordinal));
        if (learning is null)
        {
            return new CombatLearningDecision(true, false, "Calibrating", $"No combat samples recorded for {fateName} yet.", false, false, 0, string.Empty);
        }

        if (string.IsNullOrWhiteSpace(learning.FateName))
        {
            learning.FateName = fateName;
        }

        if (learning.TerritoryTypeRowId == 0)
        {
            learning.TerritoryTypeRowId = territoryTypeRowId;
        }

        var currentJobId = this.TryGetCurrentJobId();
        var adaptiveAttempts = learning.History
            .Where(this.HasAdaptiveCombatLearningObservation)
            .OrderByDescending(entry => entry.TimestampUtc)
            .ToList();
        if (adaptiveAttempts.Count == 0)
        {
            return this.BuildLegacyCombatLearningDecision(learning, fateName);
        }

        var currentJobAttempts = currentJobId == 0
            ? adaptiveAttempts
            : adaptiveAttempts
                .Where(entry => entry.JobId == currentJobId)
                .ToList();
        var dominantMobName = this.ResolveDominantCombatLearningMobName(currentJobAttempts);
        var bestModuleSummary = this.BuildBestCombatLearningSummary(learning, currentJobId);

        if (currentJobId != 0 && currentJobAttempts.Count < CombatLearningMinimumSamplesForAdaptation)
        {
            var detail = currentJobAttempts.Count == 0
                ? $"No combat samples recorded for the current job at {fateName} yet.{bestModuleSummary}"
                : $"Learning {fateName} on the current job from {currentJobAttempts.Count} combat sample(s). Adaptive handoff will wait for {CombatLearningMinimumSamplesForAdaptation} samples on this job.{bestModuleSummary}";
            if (adaptiveAttempts.Count > currentJobAttempts.Count)
            {
                detail += $" {adaptiveAttempts.Count} sample(s) exist overall, but other jobs are no longer mixed into this posture.";
            }

            if (!string.IsNullOrWhiteSpace(dominantMobName))
            {
                detail += $" Frequent target: {dominantMobName}.";
            }

            return new CombatLearningDecision(
                true,
                currentJobAttempts.Count > 0,
                "Calibrating",
                detail.Trim(),
                false,
                false,
                currentJobAttempts.Count,
                dominantMobName);
        }

        var decisionAttempts = currentJobAttempts.Count > 0
            ? currentJobAttempts
            : adaptiveAttempts;
        var sampleCount = decisionAttempts.Count;
        dominantMobName = this.ResolveDominantCombatLearningMobName(decisionAttempts);
        var aggroRate = decisionAttempts.Count(entry => entry.AggroOnApproach) / (double)sampleCount;
        var pullRate = decisionAttempts.Count(entry => entry.PullRequired) / (double)sampleCount;
        var swarmRate = decisionAttempts.Count(entry => entry.SwarmPressure) / (double)sampleCount;
        var avgPeakNearby = decisionAttempts.Average(entry => entry.PeakNearbyHostiles);
        var timeToCombatSamples = decisionAttempts
            .Where(entry => entry.TimeToCombatSeconds >= 0d)
            .ToList();
        var avgTimeToCombat = timeToCombatSamples.Count == 0
            ? -1d
            : timeToCombatSamples.Average(entry => entry.TimeToCombatSeconds);

        if (swarmRate >= 0.45d || avgPeakNearby >= 3.25d)
        {
            var detail = $"Mobs tend to pile in dense packs (avg peak {avgPeakNearby:0.0}). Hold lease-free engines until combat starts and keep pulls conservative.{bestModuleSummary}";
            if (!string.IsNullOrWhiteSpace(dominantMobName))
            {
                detail += $" Frequent target: {dominantMobName}.";
            }

            return new CombatLearningDecision(true, true, "Swarm control", detail.Trim(), true, true, sampleCount, dominantMobName);
        }

        if (aggroRate >= 0.55d)
        {
            var timeSummary = avgTimeToCombat > 0d ? $" in about {avgTimeToCombat:0.0}s" : string.Empty;
            var detail = $"Mobs usually aggro on approach{timeSummary}. Delay BossMod and Rotation Solver handoff until combat starts.{bestModuleSummary}";
            if (!string.IsNullOrWhiteSpace(dominantMobName))
            {
                detail += $" Frequent target: {dominantMobName}.";
            }

            return new CombatLearningDecision(true, true, "Let them commit", detail.Trim(), true, true, sampleCount, dominantMobName);
        }

        if (pullRate >= 0.55d)
        {
            var detail = $"Mobs usually wait for a pull. Handoff can start as soon as arrival automation clears.{bestModuleSummary}";
            if (!string.IsNullOrWhiteSpace(dominantMobName))
            {
                detail += $" Frequent target: {dominantMobName}.";
            }

            return new CombatLearningDecision(true, true, "Open fast", detail.Trim(), false, false, sampleCount, dominantMobName);
        }

        {
            var detail = $"Encounter reactions are mixed, so iFate is keeping the default handoff policy.{bestModuleSummary}";
            if (!string.IsNullOrWhiteSpace(dominantMobName))
            {
                detail += $" Frequent target: {dominantMobName}.";
            }

            return new CombatLearningDecision(true, true, "Balanced", detail.Trim(), false, false, sampleCount, dominantMobName);
        }
    }

    internal void RefreshCombatLearningDecision(FateInteractionState interaction)
    {
        var decision = this.BuildCombatLearningDecision(interaction.FateKey, interaction.FateName, interaction.TerritoryTypeRowId);
        interaction.LearnedCombatLabel = decision.Label;
        interaction.LearnedCombatDetail = decision.Detail;
        interaction.LearnedOnlyAttackInCombat = decision.RecommendOnlyAttackInCombat;
        interaction.LearnedRequireExistingCombat = decision.RequireExistingCombatForLeaseFreeEngines;
        interaction.LearnedCombatSampleCount = decision.SampleCount;
        interaction.LearnedDominantMobName = decision.DominantMobName;
    }

    private string BuildFateCombatLearningSummary(string fateKey, string fateName, uint territoryTypeRowId)
    {
        var decision = this.BuildCombatLearningDecision(fateKey, fateName, territoryTypeRowId);
        return $"Adaptive combat: {decision.Label}. {decision.Detail}";
    }

    private bool ShouldHoldLeaseFreeCombatActivation(FateInteractionState interaction, CombatEngineKind engine)
    {
        // Learning informs encounter intent; it must never gate initial engagement.
        return false;
    }

    private bool LogCombatLearningHold(FateInteractionState interaction, string engineName)
    {
        if ((DateTime.UtcNow - interaction.LastCombatLearningGateStatusUtc).TotalSeconds < CombatLearningStatusIntervalSeconds)
        {
            return false;
        }

        interaction.LastCombatLearningGateStatusUtc = DateTime.UtcNow;
        var detail = string.IsNullOrWhiteSpace(interaction.LearnedCombatDetail)
            ? $"Adaptive combat learning is waiting for mobs to commit before {engineName} handoff at {interaction.FateName}."
            : $"Adaptive combat learning is holding {engineName} for {interaction.FateName}. {interaction.LearnedCombatDetail}";
        this.SetRouteActionStatus($"Waiting for combat to start at {interaction.FateName} before {engineName} handoff.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        this.pluginLog?.Information(detail);
        return true;
    }

    private void RecordSuccessfulCombatLearning(FateInteractionState interaction, FateCompletionRecord completion, double durationSeconds)
        => this.FinalizeCombatLearningAttempt(interaction, completed: true, completion.CompletedUtc, durationSeconds);

    internal void FinalizeCombatLearningAttempt(FateInteractionState interaction, bool completed, DateTime timestampUtc, double durationSeconds = -1d)
    {
        if (!this.configuration.EnableAdaptiveCombatLearning
            || interaction.CombatLearningAttemptRecorded
            || !this.ShouldPersistCombatLearningAttempt(interaction))
        {
            return;
        }

        var learning = this.GetOrCreateFateLearningRecord(interaction.FateKey, interaction.FateName, interaction.TerritoryTypeRowId);
        var observedDurationSeconds = durationSeconds > 0d
            ? durationSeconds
            : Math.Max(0d, (timestampUtc - interaction.ArmedUtc).TotalSeconds);
        learning.History.Add(new FateAttemptLog
        {
            TimestampUtc = timestampUtc,
            ModuleId = interaction.ActiveModuleId,
            DurationSeconds = observedDurationSeconds,
            JobId = this.TryGetCurrentJobId(),
            Completed = completed,
            HasAdaptiveObservation = true,
            AggroOnApproach = interaction.LearningSawAggroOnApproach,
            PullRequired = interaction.LearningSawPotentialPullWindow && !interaction.LearningSawAggroOnApproach,
            SwarmPressure = interaction.LearningSawSwarmPressure,
            PeakNearbyHostiles = interaction.LearningPeakNearbyHostiles,
            TimeToCombatSeconds = interaction.LearningTimeToCombatSeconds,
            PrimaryMobName = interaction.LearningPrimaryMobName,
            DamagedOnEngage = interaction.LearningSawDamagedTarget,
        });

        if (learning.History.Count > CombatLearningAttemptHistoryLimit)
        {
            learning.History.RemoveAt(0);
        }

        if (completed)
        {
            learning.SuccessCount++;
        }

        var previousCombatSamples = learning.CombatSampleCount;
        learning.CombatSampleCount++;
        learning.LastCombatObservationUtc = timestampUtc;
        learning.AggroOnApproachCount += interaction.LearningSawAggroOnApproach ? 1 : 0;
        learning.PullRequiredCount += interaction.LearningSawPotentialPullWindow && !interaction.LearningSawAggroOnApproach ? 1 : 0;
        learning.SwarmPressureCount += interaction.LearningSawSwarmPressure ? 1 : 0;
        learning.AveragePeakNearbyHostiles = UpdateRollingAverage(learning.AveragePeakNearbyHostiles, previousCombatSamples, interaction.LearningPeakNearbyHostiles);

        if (interaction.LearningTimeToCombatSeconds >= 0d)
        {
            learning.AverageTimeToCombatSeconds = UpdateRollingAverage(
                learning.AverageTimeToCombatSeconds,
                learning.TimeToCombatSampleCount,
                interaction.LearningTimeToCombatSeconds);
            learning.TimeToCombatSampleCount++;
        }

        if (!string.IsNullOrWhiteSpace(interaction.LearningPrimaryMobName))
        {
            var mobProfile = learning.MobProfiles.FirstOrDefault(profile => string.Equals(profile.MobName, interaction.LearningPrimaryMobName, StringComparison.OrdinalIgnoreCase));
            if (mobProfile is null)
            {
                mobProfile = new FateMobLearningProfile
                {
                    MobName = interaction.LearningPrimaryMobName,
                };
                learning.MobProfiles.Add(mobProfile);
            }

            mobProfile.ObservationCount++;
            mobProfile.AggroOnApproachCount += interaction.LearningSawAggroOnApproach ? 1 : 0;
            mobProfile.SwarmSightings += interaction.LearningSawSwarmPressure ? 1 : 0;
            mobProfile.DamagedOnEngageCount += interaction.LearningSawDamagedTarget ? 1 : 0;
            mobProfile.HighestObservedHp = Math.Max(mobProfile.HighestObservedHp, interaction.LearningPrimaryMobMaxHp);
            mobProfile.LastSeenUtc = timestampUtc;

            if (learning.MobProfiles.Count > CombatLearningMobProfileLimit)
            {
                learning.MobProfiles = learning.MobProfiles
                    .OrderByDescending(profile => profile.ObservationCount)
                    .ThenByDescending(profile => profile.LastSeenUtc)
                    .Take(CombatLearningMobProfileLimit)
                    .ToList();
            }
        }

        this.RefreshCombatLearningBestModule(learning);
        interaction.CombatLearningAttemptRecorded = true;

        this.pluginLog?.Information(
            "Learning system recorded a {Outcome} sample for {FateName}: duration={Duration:0.0}s via {Module}; peakHostiles={PeakHostiles}, primaryMob={Mob}, completedRuns={CompletedRuns}, totalSamples={Samples}",
            completed ? "completed" : "released",
            interaction.FateName,
            observedDurationSeconds,
            interaction.ActiveModuleId,
            interaction.LearningPeakNearbyHostiles,
            string.IsNullOrWhiteSpace(interaction.LearningPrimaryMobName) ? "<unknown>" : interaction.LearningPrimaryMobName,
            learning.SuccessCount,
            learning.CombatSampleCount);
        this.combatLearningStore.Save();
    }

    private bool ShouldPersistCombatLearningAttempt(FateInteractionState interaction)
        => interaction.LearningCombatStartedUtc != DateTime.MinValue
            || interaction.LearningPeakNearbyHostiles > 0
            || interaction.LearningSawAggroOnApproach
            || interaction.LearningSawPotentialPullWindow
            || interaction.LearningSawSwarmPressure
            || interaction.LearningSawDamagedTarget
            || !string.IsNullOrWhiteSpace(interaction.LearningPrimaryMobName);

    private void RefreshCombatLearningBestModule(FateLearningRecord learning)
    {
        var best = learning.History
            .Where(IsSuccessfulLearningAttemptLog)
            .OrderBy(entry => entry.DurationSeconds)
            .FirstOrDefault();
        if (best is null || string.IsNullOrWhiteSpace(best.ModuleId) || best.DurationSeconds <= 0d)
        {
            learning.BestCompletionSeconds = -1d;
            learning.BestModuleId = string.Empty;
            return;
        }

        learning.BestCompletionSeconds = best.DurationSeconds;
        learning.BestModuleId = best.ModuleId;
        learning.LastOptimizedUtc = best.TimestampUtc;
    }

    private CombatLearningDecision BuildLegacyCombatLearningDecision(FateLearningRecord learning, string fateName)
    {
        var sampleCount = Math.Max(learning.CombatSampleCount, learning.SuccessCount);
        var dominantMob = learning.MobProfiles
            .OrderByDescending(profile => profile.ObservationCount)
            .ThenByDescending(profile => profile.HighestObservedHp)
            .FirstOrDefault();
        var dominantMobName = dominantMob?.MobName ?? string.Empty;
        var bestModuleSummary = !string.IsNullOrWhiteSpace(learning.BestModuleId) && learning.BestCompletionSeconds > 0d
            ? $" Best module so far: {learning.BestModuleId} in {learning.BestCompletionSeconds:0.0}s."
            : string.Empty;

        if (sampleCount < CombatLearningMinimumSamplesForAdaptation)
        {
            var detail = sampleCount <= 0
                ? $"No combat samples recorded for {fateName} yet."
                : $"Learning {fateName} from {sampleCount} legacy combat sample(s).{bestModuleSummary}";
            return new CombatLearningDecision(true, sampleCount > 0, "Calibrating", detail.Trim(), false, false, sampleCount, dominantMobName);
        }

        var combatSamples = Math.Max(1, learning.CombatSampleCount);
        var aggroRate = (double)learning.AggroOnApproachCount / combatSamples;
        var pullRate = (double)learning.PullRequiredCount / combatSamples;
        var swarmRate = (double)learning.SwarmPressureCount / combatSamples;
        var avgPeakNearby = learning.AveragePeakNearbyHostiles;
        var avgTimeToCombat = learning.AverageTimeToCombatSeconds;

        if (swarmRate >= 0.45d || avgPeakNearby >= 3.25d)
        {
            var detail = $"Mobs tend to pile in dense packs (avg peak {avgPeakNearby:0.0}). Hold lease-free engines until combat starts and keep pulls conservative.{bestModuleSummary}";
            if (!string.IsNullOrWhiteSpace(dominantMobName))
            {
                detail += $" Frequent target: {dominantMobName}.";
            }

            return new CombatLearningDecision(true, true, "Swarm control", detail.Trim(), true, true, sampleCount, dominantMobName);
        }

        if (aggroRate >= 0.55d)
        {
            var timeSummary = avgTimeToCombat > 0d ? $" in about {avgTimeToCombat:0.0}s" : string.Empty;
            var detail = $"Mobs usually aggro on approach{timeSummary}. Delay BossMod and Rotation Solver handoff until combat starts.{bestModuleSummary}";
            if (!string.IsNullOrWhiteSpace(dominantMobName))
            {
                detail += $" Frequent target: {dominantMobName}.";
            }

            return new CombatLearningDecision(true, true, "Let them commit", detail.Trim(), true, true, sampleCount, dominantMobName);
        }

        if (pullRate >= 0.55d)
        {
            var detail = $"Mobs usually wait for a pull. Handoff can start as soon as arrival automation clears.{bestModuleSummary}";
            if (!string.IsNullOrWhiteSpace(dominantMobName))
            {
                detail += $" Frequent target: {dominantMobName}.";
            }

            return new CombatLearningDecision(true, true, "Open fast", detail.Trim(), false, false, sampleCount, dominantMobName);
        }

        {
            var detail = $"Encounter reactions are mixed, so iFate is keeping the default handoff policy.{bestModuleSummary}";
            if (!string.IsNullOrWhiteSpace(dominantMobName))
            {
                detail += $" Frequent target: {dominantMobName}.";
            }

            return new CombatLearningDecision(true, true, "Balanced", detail.Trim(), false, false, sampleCount, dominantMobName);
        }
    }

    private string BuildBestCombatLearningSummary(FateLearningRecord learning, uint currentJobId)
    {
        if (currentJobId != 0)
        {
            var bestForCurrentJob = learning.History
                .Where(entry => entry.JobId == currentJobId && IsSuccessfulLearningAttemptLog(entry))
                .OrderBy(entry => entry.DurationSeconds)
                .FirstOrDefault();
            if (bestForCurrentJob is not null && !string.IsNullOrWhiteSpace(bestForCurrentJob.ModuleId) && bestForCurrentJob.DurationSeconds > 0d)
            {
                return $" Best module for this job so far: {bestForCurrentJob.ModuleId} in {bestForCurrentJob.DurationSeconds:0.0}s.";
            }
        }

        return !string.IsNullOrWhiteSpace(learning.BestModuleId) && learning.BestCompletionSeconds > 0d
            ? $" Best module so far: {learning.BestModuleId} in {learning.BestCompletionSeconds:0.0}s."
            : string.Empty;
    }

    private string ResolveDominantCombatLearningMobName(IReadOnlyList<FateAttemptLog> attempts)
        => attempts
            .Where(entry => !string.IsNullOrWhiteSpace(entry.PrimaryMobName))
            .GroupBy(entry => entry.PrimaryMobName, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .ThenByDescending(group => group.Max(entry => entry.TimestampUtc))
            .Select(group => group.First().PrimaryMobName)
            .FirstOrDefault() ?? string.Empty;

    private bool HasAdaptiveCombatLearningObservation(FateAttemptLog attempt)
        => attempt.HasAdaptiveObservation;

    private static bool IsSuccessfulLearningAttemptLog(FateAttemptLog attempt)
        => attempt.DurationSeconds > 0d && (attempt.Completed || !attempt.HasAdaptiveObservation);

    private uint TryGetCurrentJobId()
    {
        try
        {
            return this.objectTable.LocalPlayer?.ClassJob.RowId ?? 0;
        }
        catch (InvalidOperationException)
        {
            // During plugin unload/reload, disposal can run off the main thread.
            return 0;
        }
    }

    private bool HasLikelyPullWindow(IReadOnlyList<IBattleChara> nearbyTargets)
    {
        if (nearbyTargets.Count == 0)
        {
            return false;
        }

        var readyTargets = nearbyTargets.Count(IsMostlyUndamaged);
        var requiredReadyTargets = Math.Max(1, (int)Math.Ceiling(nearbyTargets.Count * CombatLearningPullWindowReadyRatio));
        return readyTargets >= requiredReadyTargets;
    }

    private IBattleChara? ResolveCombatLearningObservationTarget(IReadOnlyList<IBattleChara> nearbyTargets, Vector3 playerPosition)
    {
        if (nearbyTargets.Count == 0)
        {
            return null;
        }

        var localPlayerId = this.objectTable.LocalPlayer?.GameObjectId ?? 0;
        return nearbyTargets
            .OrderByDescending(candidate => localPlayerId != 0 && (candidate.TargetObjectId == localPlayerId || candidate.CastTargetObjectId == localPlayerId))
            .ThenByDescending(candidate => candidate.MaxHp)
            .ThenBy(candidate => Vector3.Distance(playerPosition, candidate.Position))
            .FirstOrDefault();
    }

    internal void ReleaseActiveFateInteractionReference(FateInteractionState interaction)
    {
        if (ReferenceEquals(this.fateContext.ActiveInteraction, interaction))
        {
            this.fateContext.Clear();
        }
    }

    private FateLearningRecord GetOrCreateFateLearningRecord(string fateKey, string fateName, uint territoryTypeRowId)
    {
        var learning = this.combatLearningStore.GetMutableRecords().FirstOrDefault(record => string.Equals(record.FateKey, fateKey, StringComparison.Ordinal));
        if (learning is not null)
        {
            if (string.IsNullOrWhiteSpace(learning.FateName))
            {
                learning.FateName = fateName;
            }

            if (learning.TerritoryTypeRowId == 0)
            {
                learning.TerritoryTypeRowId = territoryTypeRowId;
            }

            return learning;
        }

        learning = new FateLearningRecord
        {
            FateKey = fateKey,
            FateName = fateName,
            TerritoryTypeRowId = territoryTypeRowId,
        };
        this.combatLearningStore.GetMutableRecords().Add(learning);
        return learning;
    }

    internal IReadOnlyList<IBattleChara> GetNearbyFateBattleTargets(IFate liveFate, Vector3 playerPosition)
        => this.GetNearbyFateBattleTargets(this.ResolveActiveFateTargetProfile(liveFate), liveFate, playerPosition);

    internal IReadOnlyList<IBattleChara> GetNearbyFateBattleTargets(FateInteractionState? interaction, IFate liveFate, Vector3 playerPosition)
    {
        this.RefreshFateBattleTargetProfile(interaction, liveFate);

        return this.objectTable
            .OfType<IBattleChara>()
            .Where(candidate => candidate.Address != IntPtr.Zero
                && candidate.IsTargetable
                && candidate.CurrentHp > 0
                && IsFateBattleNpcObject(candidate, liveFate, interaction)
                && Vector3.Distance(playerPosition, candidate.Position) <= CombatLearningObservationRadius)
            .ToList();
    }

    private IBattleChara? GetCurrentFateBattleTarget(IFate liveFate)
        => this.GetCurrentFateBattleTarget(this.ResolveActiveFateTargetProfile(liveFate), liveFate);

    private IBattleChara? GetCurrentFateBattleTarget(FateInteractionState? interaction, IFate liveFate)
        => this.targetManager.Target is IBattleChara battleTarget
            && battleTarget.Address != IntPtr.Zero
            && battleTarget.IsTargetable
            && battleTarget.CurrentHp > 0
            && IsFateBattleNpcObject(battleTarget, liveFate, interaction)
                ? battleTarget
                : null;

    private static bool IsWithinLiveFateCombatBounds(Vector3 point, IFate liveFate)
        => Vector2.Distance(point.ToVector2(), liveFate.Position.ToVector2()) <= liveFate.Radius + CombatLearningFateBoundsPadding;

    private static bool IsBattleNpcObject(IGameObject candidate)
        => candidate.ObjectKind == ObjectKind.BattleNpc
            && candidate.SubKind is (byte)BattleNpcSubKind.Combatant or (byte)BattleNpcSubKind.BNpcPart;

    private static bool IsHostileBattleNpcObject(IBattleChara candidate)
        => candidate.StatusFlags.HasFlag(StatusFlags.Hostile);

    private bool IsFateBattleNpcObject(IBattleChara candidate, IFate liveFate)
        => this.IsFateBattleNpcObject(candidate, liveFate, this.ResolveActiveFateTargetProfile(liveFate));

    private bool IsFateBattleNpcObject(IBattleChara candidate, IFate liveFate, FateInteractionState? interaction)
    {
        if (this.IsFateInteractionNpc(candidate, liveFate) || !IsBattleNpcObject(candidate) || !IsHostileBattleNpcObject(candidate) || this.IsKnownFriendlyBattleNpc(candidate)) return false;
        return FateTargetIdentityPolicy.Matches(ClientInterop.GetGameObjectFateId(candidate.Address), liveFate.FateId,
            false);
    }

    private bool IsExactFateBattleNpcObject(IBattleChara candidate, IFate liveFate)
        => !this.IsFateInteractionNpc(candidate, liveFate) && IsBattleNpcObject(candidate) && IsHostileBattleNpcObject(candidate) && !this.IsKnownFriendlyBattleNpc(candidate)
            && FateTargetIdentityPolicy.Matches(ClientInterop.GetGameObjectFateId(candidate.Address), liveFate.FateId, false);

    private FateInteractionState? ResolveActiveFateTargetProfile(IFate liveFate)
    {
        var interaction = this.activeFateInteraction ?? this.fateContext.ActiveInteraction;
        if (interaction is null)
        {
            return null;
        }

        return string.Equals(interaction.FateKey, FateDisplayHelpers.BuildFateKey(liveFate), StringComparison.Ordinal)
            ? interaction
            : null;
    }

    private void RefreshFateBattleTargetProfile(FateInteractionState? interaction, IFate liveFate)
    {
        if (interaction is null || liveFate.FateId == 0)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - interaction.LastFateBattleTargetProfileRefreshUtc).TotalMilliseconds < 500d)
        {
            return;
        }

        interaction.LastFateBattleTargetProfileRefreshUtc = now;
        var observed = 0;
        foreach (var candidate in this.objectTable.OfType<IBattleChara>())
        {
            if (candidate.Address == IntPtr.Zero
                || !candidate.IsTargetable
                || candidate.CurrentHp <= 0
                || !IsWithinLiveFateCombatBounds(candidate.Position, liveFate)
                || !this.IsExactFateBattleNpcObject(candidate, liveFate))
            {
                continue;
            }

            observed++;
            var dataId = candidate.BaseId;
            if (dataId == 0 || !interaction.FateBattleTargetDataIds.Add(dataId))
            {
                continue;
            }

            var name = candidate.Name.ToString();
            interaction.FateBattleTargetNamesByDataId[dataId] = string.IsNullOrWhiteSpace(name)
                ? $"DataId {dataId}"
                : name;
        }

        interaction.LastFateBattleTargetProfileCandidateCount = observed;
        interaction.FateBattleTargetProfileSummary = interaction.FateBattleTargetDataIds.Count == 0
            ? observed == 0
                ? "No FATE-tagged battle targets observed yet."
                : $"{observed} FATE-tagged battle target(s) observed without stable DataId."
            : $"Targeting {interaction.FateBattleTargetDataIds.Count} FATE mob type(s): {string.Join(", ", interaction.FateBattleTargetNamesByDataId.Values.Take(4))}";
    }

    private static bool IsMostlyUndamaged(IBattleChara candidate)
    {
        var maxHp = (double)candidate.MaxHp;
        if (maxHp <= 0d)
        {
            return false;
        }

        var currentHp = (double)candidate.CurrentHp;
        return (currentHp / maxHp) >= CombatLearningMostlyUndamagedThreshold;
    }

    private static double UpdateRollingAverage(double currentAverage, int sampleCount, double nextValue)
    {
        if (sampleCount <= 0 || currentAverage < 0d)
        {
            return nextValue;
        }

        return ((currentAverage * sampleCount) + nextValue) / (sampleCount + 1);
    }

    private sealed record CombatLearningDecision(
        bool Enabled,
        bool HasSamples,
        string Label,
        string Detail,
        bool RequireExistingCombatForLeaseFreeEngines,
        bool RecommendOnlyAttackInCombat,
        int SampleCount,
        string DominantMobName);
}

