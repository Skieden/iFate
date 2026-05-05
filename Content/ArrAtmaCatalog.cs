namespace iFate.Content;

internal static class ArrAtmaCatalog
{
    public const string CampaignKey = "arr_atma";

    private const string Source = "Quest: Up in Arms";
    private const string Detail = "Random drop from any FATE while your Zenith relic is equipped.";
    private const string Goal = "1 of 12 Atma";
    private const int TargetCount = 1;
    private const string UnitLabel = "Atma";

    public static readonly IReadOnlyList<ArrAtmaEntry> Entries =
    [
        new("Central Shroud", "Atma of the Maiden", "atma_maiden", 7851u),
        new("Southern Thanalan", "Atma of the Scorpion", "atma_scorpion", 7852u),
        new("Upper La Noscea", "Atma of the Water-bearer", "atma_water_bearer", 7853u),
        new("East Shroud", "Atma of the Goat", "atma_goat", 7854u),
        new("Eastern Thanalan", "Atma of the Bull", "atma_bull", 7855u),
        new("Middle La Noscea", "Atma of the Ram", "atma_ram", 7856u),
        new("Western Thanalan", "Atma of the Twins", "atma_twins", 7857u),
        new("Outer La Noscea", "Atma of the Lion", "atma_lion", 7858u),
        new("Lower La Noscea", "Atma of the Fish", "atma_fish", 7859u),
        new("North Shroud", "Atma of the Archer", "atma_archer", 7860u),
        new("Central Thanalan", "Atma of the Scales", "atma_scales", 7861u),
        new("Western La Noscea", "Atma of the Crab", "atma_crab", 7862u),
    ];

    public static IReadOnlyList<FateZoneContentEntry> ToFateEntries()
        => Entries
            .Select(entry => new FateZoneContentEntry(
                entry.ZoneName,
                "Relic",
                $"ARR Zodiac: {entry.Name}",
                Source,
                Detail,
                Goal,
                CampaignKey,
                entry.ProgressKey,
                TargetCount,
                UnitLabel))
            .ToArray();

    public static bool TryGetItemId(string? progressKey, out uint itemId)
    {
        var entry = Entries.FirstOrDefault(entry => string.Equals(entry.ProgressKey, progressKey, StringComparison.Ordinal));
        itemId = entry?.ItemId ?? 0u;
        return itemId != 0u;
    }
}

internal sealed record ArrAtmaEntry(
    string ZoneName,
    string Name,
    string ProgressKey,
    uint ItemId);
