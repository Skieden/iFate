using System.Text.RegularExpressions;

namespace iFate.Services;

public static partial class GoldFateCompletionDetector
{
    public static bool IsGoldCompletionMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        return ExplicitGoldRatingRegex().IsMatch(message)
            || FateThenGoldRegex().IsMatch(message)
            || GoldThenFateRegex().IsMatch(message);
    }

    [GeneratedRegex(@"\b(?:gold\s+(?:rating|medal)|(?:rating|medal)\s*[:\-]?\s*gold)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExplicitGoldRatingRegex();

    [GeneratedRegex(@"\b(?:full\s+credit|complete(?:d|tion)?)\b.{0,80}\bgold\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FateThenGoldRegex();

    [GeneratedRegex(@"\bgold\b.{0,80}\b(?:full\s+credit|complete(?:d|tion)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GoldThenFateRegex();
}
