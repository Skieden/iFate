using System;
using System.Numerics;
using iFate.Services;

namespace iFate.Windows;

internal sealed class FateInteractionState
{
    public required string FateKey { get; init; }

    public required string FateName { get; init; }

    public required uint TerritoryTypeRowId { get; init; }

    public required Vector3 Destination { get; init; }

    public required string[] Keywords { get; init; }

    public required DateTime ArmedUtc { get; init; }

    public FateBehaviorType Behavior { get; set; }

    public string ActiveModuleId { get; set; } = string.Empty;

    public DateTime LastActionUtc { get; set; }

    public DateTime LastDebugLogUtc { get; set; }

    public DateTime LastLiveFateUtc { get; set; }

    public bool? LastDebugLive { get; set; }

    public bool? LastDebugPreferNpc { get; set; }

    public bool? LastDebugSynced { get; set; }

    public bool? LastDebugInCombat { get; set; }

    public DateTime LastLevelSyncAttemptUtc { get; set; }

    public int LevelSyncAttempts { get; set; }

    public bool LevelSyncCompleted { get; set; }

    public int WorldInteractionAttempts { get; set; }

    public int UiActionCount { get; set; }

    public DateTime DialogOpenSinceUtc { get; set; }

    public DateTime LastNpcFateActionTargetUtc { get; set; }

    public DateTime LastNpcFateActionMoveAttemptUtc { get; set; }

    public DateTime LastNpcFateActionStatusUtc { get; set; }

    public bool NpcFateActionMoveActive { get; set; }

    public IntPtr NpcFateActionTargetAddress { get; set; }

    public string NpcFateActionTargetName { get; set; } = string.Empty;

    public Vector3 NpcFateActionTargetPosition { get; set; }

    public bool BossModCombatActive { get; set; }

    public bool SuppressBossModForCurrentEncounter { get; set; }

    public DateTime LastBossModHandoffAttemptUtc { get; set; }

    public DateTime LastBossModStatusUtc { get; set; }

    public DateTime LastBossModLiveFateUtc { get; set; }

    public DateTime BossModActivatedUtc { get; set; }

    public bool BossModOriginalPresetKnown { get; set; }

    public string BossModOriginalPresetName { get; set; } = string.Empty;

    public bool BossModOriginalAiPresetKnown { get; set; }

    public string BossModOriginalAiPresetName { get; set; } = string.Empty;

    public string BossModDesiredPresetName { get; set; } = string.Empty;

    public string BossModDesiredAiPresetName { get; set; } = string.Empty;

    public bool WrathComboCombatActive { get; set; }

    public DateTime LastWrathComboHandoffAttemptUtc { get; set; }

    public DateTime LastWrathComboStatusUtc { get; set; }

    public DateTime LastWrathComboLiveFateUtc { get; set; }

    public DateTime WrathComboActivatedUtc { get; set; }

    public Guid? WrathComboLease { get; set; }

    public bool RotationSolverCombatActive { get; set; }

    public DateTime LastRotationSolverHandoffAttemptUtc { get; set; }

    public DateTime LastRotationSolverStatusUtc { get; set; }

    public DateTime LastRotationSolverLiveFateUtc { get; set; }

    public DateTime RotationSolverActivatedUtc { get; set; }

    public DateTime LastCombatMobilityMoveAttemptUtc { get; set; }

    public DateTime LastCombatMobilityStatusUtc { get; set; }

    public DateTime LastCombatMobilityRetargetUtc { get; set; }

    public bool CombatMobilityMoveActive { get; set; }

    public IntPtr CombatMobilityTargetAddress { get; set; }

    public string CombatMobilityTargetName { get; set; } = string.Empty;

    public Vector3 CombatMobilityDestination { get; set; }

    public string CombatMobilityDirective { get; set; } = string.Empty;

    public string CombatRadarSummary { get; set; } = string.Empty;

    public DateTime LastCombatSurvivalActionAttemptUtc { get; set; }

    public bool NativeCombatActive { get; set; }

    public DateTime LastNativeCombatHandoffAttemptUtc { get; set; }

    public DateTime LastNativeCombatStatusUtc { get; set; }

    public DateTime LastNativeCombatLiveFateUtc { get; set; }

    public DateTime NativeCombatActivatedUtc { get; set; }

    public DateTime LastNativeCombatRetargetUtc { get; set; }

    public DateTime LastNativeCombatActionAttemptUtc { get; set; }

    public DateTime LastNativeCombatMoveAttemptUtc { get; set; }

    public DateTime LastCombatEngageAttemptUtc { get; set; }

    public IntPtr LastCombatEngageTargetAddress { get; set; }

    public DateTime LastCombatTargetSwitchUtc { get; set; }

    public Vector3 LastCombatEngagePlayerPosition { get; set; }

    public DateTime LastCombatEngageProgressUtc { get; set; }

    public DateTime LastCombatEngageMoveAttemptUtc { get; set; }

    public bool CombatEngageMoveActive { get; set; }

    public Vector3 LastCombatEngageMoveDestination { get; set; }

    public bool NativeCombatMoveActive { get; set; }

    public Vector3 NativeCombatMoveDestination { get; set; }

    public IntPtr NativeCombatTargetAddress { get; set; }

    public string NativeCombatTargetName { get; set; } = string.Empty;

    public string NativeCombatLastActionLabel { get; set; } = string.Empty;

    public uint NativeCombatLastActionId { get; set; }

    public int NativeCombatLastNearbyClusterSize { get; set; }

    public float NativeCombatLastTargetScore { get; set; }

    public DateTime LastCombatLearningObservationUtc { get; set; }

    public DateTime LastCombatLearningGateStatusUtc { get; set; }

    public bool CombatLearningAttemptRecorded { get; set; }

    public DateTime LearningCombatStartedUtc { get; set; }

    public double LearningTimeToCombatSeconds { get; set; } = -1d;

    public int LearningPeakNearbyHostiles { get; set; }

    public bool LearningSawAggroOnApproach { get; set; }

    public bool LearningSawPotentialPullWindow { get; set; }

    public bool LearningSawSwarmPressure { get; set; }

    public bool LearningSawDamagedTarget { get; set; }

    public bool LearningEnteredCombatBeforeInteraction { get; set; }

    public string LearningPrimaryMobName { get; set; } = string.Empty;

    public double LearningPrimaryMobMaxHp { get; set; }

    public string LearnedCombatLabel { get; set; } = string.Empty;

    public string LearnedCombatDetail { get; set; } = string.Empty;

    public bool LearnedOnlyAttackInCombat { get; set; }

    public bool LearnedRequireExistingCombat { get; set; }

    public int LearnedCombatSampleCount { get; set; }

    public string LearnedDominantMobName { get; set; } = string.Empty;
}