using System;
using System.Collections.Generic;

namespace iFate
{
    [Serializable]
    public sealed class FateLearningRecord
    {
        public string FateKey { get; set; } = string.Empty;
        public string FateName { get; set; } = string.Empty;
        public uint TerritoryTypeRowId { get; set; }
        public string BestModuleId { get; set; } = string.Empty;
        public double BestCompletionSeconds { get; set; } = -1;
        public DateTime LastOptimizedUtc { get; set; }
        public int SuccessCount { get; set; }
        public int CombatSampleCount { get; set; }
        public int TimeToCombatSampleCount { get; set; }
        public int AggroOnApproachCount { get; set; }
        public int PullRequiredCount { get; set; }
        public int SwarmPressureCount { get; set; }
        public double AveragePeakNearbyHostiles { get; set; }
        public double AverageTimeToCombatSeconds { get; set; } = -1;
        public DateTime LastCombatObservationUtc { get; set; }
        public List<FateAttemptLog> History { get; set; } = new();
        public List<FateMobLearningProfile> MobProfiles { get; set; } = new();
    }

    [Serializable]
    public sealed class FateAttemptLog
    {
        public DateTime TimestampUtc { get; set; }
        public string ModuleId { get; set; } = string.Empty;
        public double DurationSeconds { get; set; }
        public uint JobId { get; set; }
        public bool Completed { get; set; }
        public bool HasAdaptiveObservation { get; set; }
        public bool AggroOnApproach { get; set; }
        public bool PullRequired { get; set; }
        public bool SwarmPressure { get; set; }
        public int PeakNearbyHostiles { get; set; }
        public double TimeToCombatSeconds { get; set; } = -1;
        public string PrimaryMobName { get; set; } = string.Empty;
        public bool DamagedOnEngage { get; set; }
    }

    [Serializable]
    public sealed class FateMobLearningProfile
    {
        public string MobName { get; set; } = string.Empty;
        public int ObservationCount { get; set; }
        public int AggroOnApproachCount { get; set; }
        public int SwarmSightings { get; set; }
        public int DamagedOnEngageCount { get; set; }
        public double HighestObservedHp { get; set; }
        public DateTime LastSeenUtc { get; set; }
    }
}
