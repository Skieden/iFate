using System.Numerics;

namespace iFate.Services;

public static class FateDisplayMath
{
    public static bool IsBossObjectiveIcon(uint iconId) => iconId == 60722;
    private static readonly HashSet<string> BossFateNameOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        "A Beast among Men",
        "Calm a Chameleon",
        "Draconian Measures",
    };

    private static readonly string[] BossNameHints =
    [
        "boss", "king", "queen", "lord", "lady", "chief", "alpha", "prime", "proto", "behemoth", "wyrm", "dragon", "emperor", "empress"
    ];

    public static float ComputeAverage(int total, int count)
        => count <= 0 ? 0f : (float)total / count;

    public static string ComputePercent(int total, int count)
        => count <= 0 ? "0%" : $"{(total * 100f / count):0}%";

    public static float ComputeRatio(int total, int count)
        => count <= 0 ? 0f : (float)total / count;

    public static bool IsLikelyBossFate(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        if (BossFateNameOverrides.Contains(name.Trim()))
        {
            return true;
        }

        var normalized = name.ToLowerInvariant();
        return BossNameHints.Any(normalized.Contains);
    }

    public static bool IsFarmPriority(bool hasBonus, float distance, float progressPercent, long timeRemainingSeconds, bool isLikelyBoss)
    {
        if (hasBonus)
        {
            return true;
        }

        if (isLikelyBoss && timeRemainingSeconds > 180)
        {
            return true;
        }

        return distance <= 1400f && progressPercent <= 85f && timeRemainingSeconds >= 150;
    }

    public static int ComputePriorityScore(bool hasBonus, float distance, float progressPercent, long timeRemainingSeconds, bool isLikelyBoss, bool isFarmPriority, bool preferFarmPriority, bool partyAware, int partySize)
    {
        var score = 0;

        if (hasBonus)
        {
            score += 40;
        }

        if (isLikelyBoss)
        {
            score += 18;
        }

        if (isFarmPriority)
        {
            score += preferFarmPriority ? 22 : 10;
        }

        if (timeRemainingSeconds <= 90)
        {
            score += 26;
        }
        else if (timeRemainingSeconds <= 240)
        {
            score += 16;
        }
        else if (timeRemainingSeconds <= 480)
        {
            score += 8;
        }

        if (distance <= 300f)
        {
            score += 24;
        }
        else if (distance <= 900f)
        {
            score += 16;
        }
        else if (distance <= 1800f)
        {
            score += 8;
        }

        if (progressPercent is >= 10f and <= 80f)
        {
            score += 12;
        }
        else if (progressPercent >= 95f)
        {
            score -= 10;
        }

        return score;
    }

    public static string GetUrgencyLabel(int priorityScore, long timeRemainingSeconds, float progressPercent, bool hasBonus)
    {
        if (timeRemainingSeconds <= 90 || progressPercent >= 90f)
        {
            return "Last call";
        }

        if (hasBonus || priorityScore >= 80)
        {
            return "Hot";
        }

        if (priorityScore >= 55)
        {
            return "Active";
        }

        if (priorityScore >= 32)
        {
            return "Watch";
        }

        return "Low";
    }

    public static Vector4 GetUrgencyColor(string urgencyLabel)
        => urgencyLabel switch
        {
            "Last call" => new Vector4(0.98f, 0.45f, 0.38f, 1f),
            "Hot" => new Vector4(0.95f, 0.82f, 0.42f, 1f),
            "Active" => new Vector4(0.56f, 0.84f, 0.56f, 1f),
            "Watch" => new Vector4(0.60f, 0.74f, 0.94f, 1f),
            _ => new Vector4(0.70f, 0.70f, 0.76f, 1f),
        };

    public static string GetDirectionLabel(Vector3 from, Vector3 to)
    {
        var dx = to.X - from.X;
        var dz = to.Z - from.Z;

        if (MathF.Abs(dx) < 0.01f && MathF.Abs(dz) < 0.01f)
        {
            return "here";
        }

        var angle = MathF.Atan2(dx, -dz);
        var normalized = angle < 0f ? angle + (MathF.PI * 2f) : angle;
        var sector = (int)MathF.Round(normalized / (MathF.PI / 4f)) % 8;

        return sector switch
        {
            0 => "north",
            1 => "north-east",
            2 => "east",
            3 => "south-east",
            4 => "south",
            5 => "south-west",
            6 => "west",
            _ => "north-west",
        };
    }

    public static string FormatTimeRemaining(long seconds)
    {
        if (seconds <= 0)
        {
            return "Done";
        }

        var minutes = seconds / 60;
        var remainder = seconds % 60;
        return minutes > 0 ? $"{minutes}m {remainder:00}s" : $"{remainder}s";
    }

    public static string NormalizeFateStateLabel(string? rawLabel, float progressPercent, long timeRemainingSeconds)
    {
        var trimmedLabel = rawLabel?.Trim();
        if (!string.IsNullOrWhiteSpace(trimmedLabel)
            && trimmedLabel.Any(character => !char.IsDigit(character) && character != '-'))
        {
            return trimmedLabel;
        }

        if (timeRemainingSeconds <= 0 || progressPercent >= 100f)
        {
            return "Ended";
        }

        if (progressPercent <= 0f)
        {
            return "Preparation";
        }

        if (progressPercent >= 95f)
        {
            return "WaitingForEnd";
        }

        return "Running";
    }

    public static string BuildFateKey(uint territoryTypeRowId, string name, byte level, Vector3 position, uint fateId = 0)
        => fateId != 0
            ? $"{territoryTypeRowId}:fate:{fateId}"
            : FormattableString.Invariant($"{territoryTypeRowId}:{name}:{level}:{position.X:0}:{position.Z:0}");

    public static string NormalizeLookupText(string text)
        => string.IsNullOrEmpty(text)
            ? string.Empty
            : text.Trim().ToLowerInvariant().Replace(" ", string.Empty).Replace("-", string.Empty);

    public static string ExtractSheetText<T>(T row, params string[] fieldNames) where T : struct
    {
        foreach (var fieldName in fieldNames)
        {
            try
            {
                var prop = typeof(T).GetProperty(fieldName);
                var value = prop?.GetValue(row)?.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }
            catch
            {
            }
        }

        return string.Empty;
    }
}
