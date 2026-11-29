using System.Numerics;
using iFate.Content;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    internal sealed record FateViewModel(
        string Key,
        uint TerritoryTypeRowId,
        string Name,
        string ZoneName,
        FateBehaviorType Behavior,
        string FateTypeLabel,
        string LevelText,
        float ProgressRatio,
        string ProgressLabel,
        string TimeRemainingLabel,
        string DistanceLabel,
        string StateLabel,
        float Distance,
        bool HasBonus,
        bool IsLikelyBoss,
        bool IsFarmPriority,
        int PriorityScore,
        string UrgencyLabel,
        Vector4 UrgencyColor,
        long TimeRemainingSeconds,
        float ProgressPercent,
        Vector3 Position,
        bool IsNearest,
        int MinLevel)
    {
        public bool IsWaitingForStart { get; init; }
        public byte NativeState { get; init; } = 4;
        public bool CanRoute { get; init; } = true;
    }

    internal sealed record PendingFateChainState(
        string FateKey,
        string FateName,
        uint TerritoryTypeRowId,
        Vector3 Position,
        DateTime CompletedUtc);

    internal sealed record PostFateMountState(
        string FateKey,
        string FateName,
        DateTime ArmedUtc,
        DateTime LastAttemptUtc);

    private sealed record CampaignProgress(int Current, int Target, string ProgressLabel)
    {
        public float Ratio => Target <= 0 ? 0f : Math.Clamp((float)Current / Target, 0f, 1f);
    }
}
