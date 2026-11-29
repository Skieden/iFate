using System.Numerics;
using Dalamud.Game.ClientState.Fates;
using iFate.Services;

namespace iFate.Windows;

internal static class FateDisplayHelpers
{
    internal static float ComputeAverage(int total, int count)
        => FateDisplayMath.ComputeAverage(total, count);

    internal static string ComputePercent(int total, int count)
        => FateDisplayMath.ComputePercent(total, count);

    internal static float ComputeRatio(int total, int count)
        => FateDisplayMath.ComputeRatio(total, count);

    internal static bool IsLikelyBossFate(string name)
        => FateDisplayMath.IsLikelyBossFate(name);

    internal static bool IsFarmPriority(bool hasBonus, float distance, float progressPercent, long timeRemainingSeconds, bool isLikelyBoss)
        => FateDisplayMath.IsFarmPriority(hasBonus, distance, progressPercent, timeRemainingSeconds, isLikelyBoss);

    internal static int ComputePriorityScore(bool hasBonus, float distance, float progressPercent, long timeRemainingSeconds, bool isLikelyBoss, bool isFarmPriority, bool preferFarmPriority, bool partyAware, int partySize)
        => FateDisplayMath.ComputePriorityScore(hasBonus, distance, progressPercent, timeRemainingSeconds, isLikelyBoss, isFarmPriority, preferFarmPriority, partyAware, partySize);

    internal static string GetUrgencyLabel(int priorityScore, long timeRemainingSeconds, float progressPercent, bool hasBonus)
        => FateDisplayMath.GetUrgencyLabel(priorityScore, timeRemainingSeconds, progressPercent, hasBonus);

    internal static Vector4 GetUrgencyColor(string urgencyLabel)
        => FateDisplayMath.GetUrgencyColor(urgencyLabel);

    internal static string GetDirectionLabel(Vector3 from, Vector3 to)
        => FateDisplayMath.GetDirectionLabel(from, to);

    internal static string FormatTimeRemaining(long seconds)
        => FateDisplayMath.FormatTimeRemaining(seconds);

    internal static string NormalizeFateStateLabel(string? rawLabel, float progressPercent, long timeRemainingSeconds)
        => FateDisplayMath.NormalizeFateStateLabel(rawLabel, progressPercent, timeRemainingSeconds);

    internal static string BuildFateKey(IFate fate)
        => FateDisplayMath.BuildFateKey(fate.TerritoryType.RowId, fate.Name.ToString(), fate.Level, fate.Position, fate.FateId);

    internal static string NormalizeLookupText(string text)
        => FateDisplayMath.NormalizeLookupText(text);

    internal static string ExtractSheetText<T>(T row, params string[] fieldNames) where T : struct
        => FateDisplayMath.ExtractSheetText(row, fieldNames);
}
