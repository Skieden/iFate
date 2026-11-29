using System.Collections.ObjectModel;

namespace iFate.Content;

internal static class FateContentCatalog
{
    private static readonly IReadOnlyDictionary<string, uint> InventoryItemIds = new Dictionary<string, uint>(StringComparer.Ordinal)
    {
        ["tortured_memory"] = 31573u,
        ["sorrowful_memory"] = 31574u,
        ["harrowing_memory"] = 31575u,
        ["bitter_memory"] = 31576u,
        ["loathsome_memory"] = 32956u,
        ["haunting_memory"] = 32957u,
        ["vexatious_memory"] = 32958u,
        ["bleak_memory"] = 33763u,
        ["lurid_memory"] = 33764u,
        ["phantom_azurite"] = 47744u,
        ["phantom_verdigris"] = 47745u,
        ["phantom_malachite"] = 47746u,
        ["phantom_realgar"] = 47747u,
        ["phantom_caput_mortuum"] = 47748u,
        ["phantom_orpiment"] = 47749u,
    };

    private static readonly IReadOnlyList<FateZoneContentEntry> Entries = new ReadOnlyCollection<FateZoneContentEntry>(
    [
        ..ArrAtmaCatalog.ToFateEntries(),

        new("Coerthas Western Highlands", "Relic", "Resistance: Tortured Memory", "Quest: For Want of a Memory", "Farm FATEs here for Tortured Memories of the Dying.", "20 needed", "resistance_for_want", "tortured_memory", 20, "Memories"),
        new("The Sea of Clouds", "Relic", "Resistance: Tortured Memory", "Quest: For Want of a Memory", "Farm FATEs here for Tortured Memories of the Dying.", "20 needed", "resistance_for_want", "tortured_memory", 20, "Memories"),
        new("The Dravanian Forelands", "Relic", "Resistance: Sorrowful Memory", "Quest: For Want of a Memory", "Farm FATEs here for Sorrowful Memories of the Dying.", "20 needed", "resistance_for_want", "sorrowful_memory", 20, "Memories"),
        new("The Churning Mists", "Relic", "Resistance: Sorrowful Memory", "Quest: For Want of a Memory", "Farm FATEs here for Sorrowful Memories of the Dying.", "20 needed", "resistance_for_want", "sorrowful_memory", 20, "Memories"),
        new("The Dravanian Hinterlands", "Relic", "Resistance: Harrowing Memory", "Quest: For Want of a Memory", "Farm FATEs here for Harrowing Memories of the Dying.", "20 needed", "resistance_for_want", "harrowing_memory", 20, "Memories"),
        new("Azys Lla", "Relic", "Resistance: Harrowing Memory", "Quest: For Want of a Memory", "Farm FATEs here for Harrowing Memories of the Dying.", "20 needed", "resistance_for_want", "harrowing_memory", 20, "Memories"),

        new("The Fringes", "Relic", "Resistance: Haunting Memory", "Quest: The Resistance Remembers", "Any Gyr Abania FATE can drop Haunting Memories of the Dying.", "18 needed", "resistance_remembers", "haunting_memory", 18, "Memories"),
        new("The Peaks", "Relic", "Resistance: Haunting Memory", "Quest: The Resistance Remembers", "Any Gyr Abania FATE can drop Haunting Memories of the Dying.", "18 needed", "resistance_remembers", "haunting_memory", 18, "Memories"),
        new("The Lochs", "Relic", "Resistance: Haunting Memory", "Quest: The Resistance Remembers", "Any Gyr Abania FATE can drop Haunting Memories of the Dying.", "18 needed", "resistance_remembers", "haunting_memory", 18, "Memories"),
        new("The Ruby Sea", "Relic", "Resistance: Vexatious Memory", "Quest: The Resistance Remembers", "Any Othard FATE can drop Vexatious Memories of the Dying.", "18 needed", "resistance_remembers", "vexatious_memory", 18, "Memories"),
        new("Yanxia", "Relic", "Resistance: Vexatious Memory", "Quest: The Resistance Remembers", "Any Othard FATE can drop Vexatious Memories of the Dying.", "18 needed", "resistance_remembers", "vexatious_memory", 18, "Memories"),
        new("The Azim Steppe", "Relic", "Resistance: Vexatious Memory", "Quest: The Resistance Remembers", "Any Othard FATE can drop Vexatious Memories of the Dying.", "18 needed", "resistance_remembers", "vexatious_memory", 18, "Memories"),

        new("The Bozjan Southern Front", "Relic", "Resistance: Tortured Memory (Bozja)", "Quest: For Want of a Memory", "Southern Entrenchment skirmishes, critical engagements, and 4th Legion enemies can drop Tortured Memories of the Dying while the quest is active.", "20 needed", "resistance_for_want", "tortured_memory", 20, "Memories"),
        new("The Bozjan Southern Front", "Relic", "Resistance: Sorrowful Memory (Bozja)", "Quest: For Want of a Memory", "Old Bozja skirmishes, critical engagements, and 4th Legion enemies can drop Sorrowful Memories of the Dying while the quest is active.", "20 needed", "resistance_for_want", "sorrowful_memory", 20, "Memories"),
        new("The Bozjan Southern Front", "Relic", "Resistance: Harrowing Memory (Bozja)", "Quest: For Want of a Memory", "The Alermuc Climb skirmishes, critical engagements, and 4th Legion enemies can drop Harrowing Memories of the Dying while the quest is active.", "20 needed", "resistance_for_want", "harrowing_memory", 20, "Memories"),
        new("The Bozjan Southern Front", "Relic", "Resistance: Bitter Memory", "Quest: The Will to Resist", "Skirmishes, critical engagements, and 4th Legion enemies across the Bozjan Southern Front can drop Bitter Memories of the Dying while the quest is active.", "6 needed", "resistance_will", "bitter_memory", 6, "Memories"),
        new("The Bozjan Southern Front", "Relic", "Resistance: Loathsome Memory", "Quest: A New Path of Resistance", "Bozjan Southern Front critical engagements and Castrum Lacus Litore can award Loathsome Memories of the Dying while the quest is active.", "15 needed", "resistance_new_path", "loathsome_memory", 15, "Memories"),

        new("Zadnor", "Relic", "Resistance: Bleak Memory", "Quest: A Fond Memory", "Northern Plateau skirmishes and critical engagements in Zadnor can award Bleak Memories of the Dying while the quest is active.", "30 needed", "resistance_fond_memory", "bleak_memory", 30, "Memories"),
        new("Zadnor", "Relic", "Resistance: Lurid Memory", "Quest: A Fond Memory", "Northern Plateau skirmishes and critical engagements in Zadnor can award Lurid Memories of the Dying while the quest is active.", "30 needed", "resistance_fond_memory", "lurid_memory", 30, "Memories"),

        new("Lakeland", "Shared FATE", "Shadowbringers zone rank", "Bicolor Gemstones", "Rank 2 at 6 total gold clears; Rank 3 at 66 total (60 more).", "66 total for max rank", "shared_fate_shb", "shb_lakeland", 66, "Gold FATEs"),
        new("Amh Araeng", "Shared FATE", "Shadowbringers zone rank", "Bicolor Gemstones", "Rank 2 at 6 total gold clears; Rank 3 at 66 total (60 more).", "66 total for max rank", "shared_fate_shb", "shb_amh_araeng", 66, "Gold FATEs"),
        new("Il Mheg", "Shared FATE", "Shadowbringers zone rank", "Bicolor Gemstones", "Rank 2 at 6 total gold clears; Rank 3 at 66 total (60 more).", "66 total for max rank", "shared_fate_shb", "shb_il_mheg", 66, "Gold FATEs"),
        new("Kholusia", "Shared FATE", "Shadowbringers zone rank", "Bicolor Gemstones", "Rank 2 at 6 total gold clears; Rank 3 at 66 total (60 more).", "66 total for max rank", "shared_fate_shb", "shb_kholusia", 66, "Gold FATEs"),
        new("The Rak'tika Greatwood", "Shared FATE", "Shadowbringers zone rank", "Bicolor Gemstones", "Rank 2 at 6 total gold clears; Rank 3 at 66 total (60 more).", "66 total for max rank", "shared_fate_shb", "shb_raktika", 66, "Gold FATEs"),
        new("The Tempest", "Shared FATE", "Shadowbringers zone rank", "Bicolor Gemstones", "Rank 2 at 6 total gold clears; Rank 3 at 66 total (60 more).", "66 total for max rank", "shared_fate_shb", "shb_tempest", 66, "Gold FATEs"),

        new("Labyrinthos", "Shared FATE", "Endwalker zone rank", "Bicolor Gemstones", "Rank 2 at 6 total gold clears; Rank 3 at 66 total (60 more).", "66 total for max rank", "shared_fate_ew", "ew_labyrinthos", 66, "Gold FATEs"),
        new("Thavnair", "Shared FATE", "Endwalker zone rank", "Bicolor Gemstones", "Rank 2 at 6 total gold clears; Rank 3 at 66 total (60 more).", "66 total for max rank", "shared_fate_ew", "ew_thavnair", 66, "Gold FATEs"),
        new("Garlemald", "Shared FATE", "Endwalker zone rank", "Bicolor Gemstones", "Rank 2 at 6 total gold clears; Rank 3 at 66 total (60 more).", "66 total for max rank", "shared_fate_ew", "ew_garlemald", 66, "Gold FATEs"),
        new("Mare Lamentorum", "Shared FATE", "Endwalker zone rank", "Bicolor Gemstones", "Rank 2 at 6 total gold clears; Rank 3 at 66 total (60 more).", "66 total for max rank", "shared_fate_ew", "ew_mare", 66, "Gold FATEs"),
        new("Elpis", "Shared FATE", "Endwalker zone rank", "Bicolor Gemstones", "Rank 2 at 6 total gold clears; Rank 3 at 66 total (60 more).", "66 total for max rank", "shared_fate_ew", "ew_elpis", 66, "Gold FATEs"),
        new("Ultima Thule", "Shared FATE", "Endwalker zone rank", "Bicolor Gemstones", "Rank 2 at 6 total gold clears; Rank 3 at 66 total (60 more).", "66 total for max rank", "shared_fate_ew", "ew_ultima_thule", 66, "Gold FATEs"),


        new("Urqopacha", "Relic", "Phantom Weapons: Azurite Demiatma", "Quest: Arcane Artistry", "Dawntrail FATE option for the Penumbrae step. Farm Urqopacha FATEs for Azurite Demiatma, or use Occult Crescent alternatives.", "3 needed", "phantom_penumbrae", "phantom_azurite", 3, "Demiatma"),
        new("Kozama'uka", "Relic", "Phantom Weapons: Verdigris Demiatma", "Quest: Arcane Artistry", "Dawntrail FATE option for the Penumbrae step. Farm Kozama'uka FATEs for Verdigris Demiatma, or use Occult Crescent alternatives.", "3 needed", "phantom_penumbrae", "phantom_verdigris", 3, "Demiatma"),
        new("Yak T'el", "Relic", "Phantom Weapons: Malachite Demiatma", "Quest: Arcane Artistry", "Dawntrail FATE option for the Penumbrae step. Farm Yak T'el FATEs for Malachite Demiatma, or use Occult Crescent alternatives.", "3 needed", "phantom_penumbrae", "phantom_malachite", 3, "Demiatma"),
        new("Shaaloani", "Relic", "Phantom Weapons: Realgar Demiatma", "Quest: Arcane Artistry", "Dawntrail FATE option for the Penumbrae step. Farm Shaaloani FATEs for Realgar Demiatma, or use Occult Crescent alternatives.", "3 needed", "phantom_penumbrae", "phantom_realgar", 3, "Demiatma"),
        new("Heritage Found", "Relic", "Phantom Weapons: Caput Mortuum Demiatma", "Quest: Arcane Artistry", "Dawntrail FATE option for the Penumbrae step. Farm Heritage Found FATEs for Caput Mortuum Demiatma, or use Occult Crescent alternatives.", "3 needed", "phantom_penumbrae", "phantom_caput_mortuum", 3, "Demiatma"),
        new("Living Memory", "Relic", "Phantom Weapons: Orpiment Demiatma", "Quest: Arcane Artistry", "Dawntrail FATE option for the Penumbrae step. Farm Living Memory FATEs for Orpiment Demiatma, or use Occult Crescent alternatives.", "3 needed", "phantom_penumbrae", "phantom_orpiment", 3, "Demiatma"),

        new("The Occult Crescent: South Horn", "Relic", "Phantom Weapons: Azurite Demiatma", "Quest: Arcane Artistry", "Occult Crescent route. FATEs and critical encounters in the correct South Horn lanes can award Azurite Demiatma.", "3 needed", "phantom_penumbrae", "phantom_azurite", 3, "Demiatma"),
        new("The Occult Crescent: South Horn", "Relic", "Phantom Weapons: Verdigris Demiatma", "Quest: Arcane Artistry", "Occult Crescent route. FATEs and critical encounters in the correct South Horn lanes can award Verdigris Demiatma.", "3 needed", "phantom_penumbrae", "phantom_verdigris", 3, "Demiatma"),
        new("The Occult Crescent: South Horn", "Relic", "Phantom Weapons: Malachite Demiatma", "Quest: Arcane Artistry", "Occult Crescent route. FATEs and critical encounters in the correct South Horn lanes can award Malachite Demiatma.", "3 needed", "phantom_penumbrae", "phantom_malachite", 3, "Demiatma"),
        new("The Occult Crescent: South Horn", "Relic", "Phantom Weapons: Realgar Demiatma", "Quest: Arcane Artistry", "Occult Crescent route. FATEs and critical encounters in the correct South Horn lanes can award Realgar Demiatma.", "3 needed", "phantom_penumbrae", "phantom_realgar", 3, "Demiatma"),
        new("The Occult Crescent: South Horn", "Relic", "Phantom Weapons: Caput Mortuum Demiatma", "Quest: Arcane Artistry", "Occult Crescent route. FATEs and critical encounters in the correct South Horn lanes can award Caput Mortuum Demiatma.", "3 needed", "phantom_penumbrae", "phantom_caput_mortuum", 3, "Demiatma"),
        new("The Occult Crescent: South Horn", "Relic", "Phantom Weapons: Orpiment Demiatma", "Quest: Arcane Artistry", "Occult Crescent route. FATEs and critical encounters in the correct South Horn lanes can award Orpiment Demiatma.", "3 needed", "phantom_penumbrae", "phantom_orpiment", 3, "Demiatma"),        new("Urqopacha", "Shared FATE", "Dawntrail zone rank", "Bicolor Gemstones", "Ranks 2/3/4 at 6/26/66 total gold clears (6/20/40 per rank).", "66 total for max rank", "shared_fate_dt", "dt_urqopacha", 66, "Gold FATEs"),
        new("Kozama'uka", "Shared FATE", "Dawntrail zone rank", "Bicolor Gemstones", "Ranks 2/3/4 at 6/26/66 total gold clears (6/20/40 per rank).", "66 total for max rank", "shared_fate_dt", "dt_kozamauka", 66, "Gold FATEs"),
        new("Yak T'el", "Shared FATE", "Dawntrail zone rank", "Bicolor Gemstones", "Ranks 2/3/4 at 6/26/66 total gold clears (6/20/40 per rank).", "66 total for max rank", "shared_fate_dt", "dt_yaktel", 66, "Gold FATEs"),
        new("Shaaloani", "Shared FATE", "Dawntrail zone rank", "Bicolor Gemstones", "Ranks 2/3/4 at 6/26/66 total gold clears (6/20/40 per rank).", "66 total for max rank", "shared_fate_dt", "dt_shaaloani", 66, "Gold FATEs"),
        new("Heritage Found", "Shared FATE", "Dawntrail zone rank", "Bicolor Gemstones", "Ranks 2/3/4 at 6/26/66 total gold clears (6/20/40 per rank).", "66 total for max rank", "shared_fate_dt", "dt_heritage_found", 66, "Gold FATEs"),
        new("Living Memory", "Shared FATE", "Dawntrail zone rank", "Bicolor Gemstones", "Ranks 2/3/4 at 6/26/66 total gold clears (6/20/40 per rank).", "66 total for max rank", "shared_fate_dt", "dt_living_memory", 66, "Gold FATEs")
    ]);

    private static readonly IReadOnlyList<FateCampaignSummary> Campaigns = new ReadOnlyCollection<FateCampaignSummary>(
    [
        new("ARR Zodiac Atma", "Relic", "arr_atma", "12 unique Atma from 12 ARR zones while a Zenith relic is equipped.", "12 total drops", 12),
        new("Resistance: For Want of a Memory", "Relic", "resistance_for_want", "Tortured, Sorrowful, and Harrowing Memories from six Heavensward FATE zones.", "60 total memories", 60),
        new("Resistance: The Resistance Remembers", "Relic", "resistance_remembers", "Haunting and Vexatious Memories from Gyr Abania and Othard FATE regions.", "36 total memories", 36),
        new("Resistance: The Will to Resist", "Relic", "resistance_will", "Bitter Memories from the Bozjan Southern Front, level 60 dungeons, or daily Leveling roulette.", "6 total memories", 6),
        new("Resistance: A New Path of Resistance", "Relic", "resistance_new_path", "Loathsome Memories from Bozjan Southern Front critical engagements, Castrum Lacus Litore, or Crystal Tower raids.", "15 total memories", 15),
        new("Resistance: A Fond Memory", "Relic", "resistance_fond_memory", "Bleak and Lurid Memories from Zadnor's Northern Plateau skirmishes and critical engagements, or Eden normal raids.", "60 total memories", 60),
        new("Shared FATE: Shadowbringers", "Shared FATE", "shared_fate_shb", "Six Norvrandt zones unlock gemstone vendors and city vendor stock.", "396 gold FATEs across all zones", 396),
        new("Shared FATE: Endwalker", "Shared FATE", "shared_fate_ew", "Six Endwalker zones unlock gemstone vendors and Old Sharlayan / Radz-at-Han traders.", "396 gold FATEs across all zones", 396),
        new("Shared FATE: Dawntrail", "Shared FATE", "shared_fate_dt", "Six Dawntrail zones unlock gemstone vendors and the city trader tier.", "396 gold FATEs across all zones", 396),
        new("Phantom Weapons Penumbrae", "Relic", "phantom_penumbrae", "Collect 3 each of six demiatma for the first Dawntrail relic step through Dawntrail FATEs or Occult Crescent FATEs and critical encounters.", "18 total demiatma", 18)
    ]);

    public static IReadOnlyList<FateZoneContentEntry> ForZone(string zoneName)
    {
        var key = Normalize(zoneName);
        if (string.IsNullOrEmpty(key))
        {
            return [];
        }

        return Entries.Where(entry => Normalize(entry.ZoneName) == key).ToArray();
    }

    public static IReadOnlyList<FateZoneContentEntry> ForCampaign(string campaignKey)
    {
        var key = Normalize(campaignKey);
        if (string.IsNullOrEmpty(key))
        {
            return [];
        }

        return Entries.Where(entry => Normalize(entry.CampaignKey) == key).ToArray();
    }

    public static IReadOnlyList<FateZoneContentEntry> AllEntries()
        => Entries;

    public static IReadOnlyList<FateCampaignSummary> CampaignSummaries()
        => Campaigns;

    public static bool TryGetInventoryItemId(string? progressKey, out uint itemId)
    {
        if (ArrAtmaCatalog.TryGetItemId(progressKey, out itemId))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(progressKey))
        {
            itemId = 0u;
            return false;
        }

        return InventoryItemIds.TryGetValue(progressKey, out itemId);
    }

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return value.Trim().ToLowerInvariant();
    }
}

internal sealed record FateZoneContentEntry(
    string ZoneName,
    string Category,
    string Title,
    string Source,
    string Detail,
    string Goal,
    string CampaignKey,
    string ProgressKey,
    int TargetCount,
    string UnitLabel);

internal sealed record FateCampaignSummary(
    string Title,
    string Category,
    string CampaignKey,
    string Detail,
    string Goal,
    int TargetCount);


