using System;
using System.Collections.Generic;

namespace iFate.Content;

internal readonly record struct AnimusEnemyMapCoordinate(float MapX, float MapY);

internal sealed record AnimusEnemyRouteDefinition(
    uint TerritoryTypeRowId,
    uint MapRowId,
    IReadOnlyList<AnimusEnemyMapCoordinate> Anchors);

internal static class AnimusEnemyRouteCatalog
{
    private static readonly Dictionary<string, AnimusEnemyRouteDefinition> Routes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["animus_skyfire_i_enemy_daring_harrier"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(17.0f, 16.0f)),
        ["animus_skyfire_i_enemy_5th_cohort_vanguard"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(10.6f, 14.8f)),
        ["animus_skyfire_i_enemy_4th_cohort_hoplomachus"] = Route(140u, 20u, new AnimusEnemyMapCoordinate(12.3f, 6.9f)),
        ["animus_skyfire_i_enemy_basilisk"] = Route(147u, 24u, new AnimusEnemyMapCoordinate(22.1f, 26.6f)),
        ["animus_skyfire_i_enemy_zanrak_pugilist"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(18.2f, 24.6f)),
        ["animus_skyfire_i_enemy_milkroot_cluster"] = Route(152u, 5u, new AnimusEnemyMapCoordinate(24.2f, 16.9f)),
        ["animus_skyfire_i_enemy_giant_logger"] = Route(155u, 53u, new AnimusEnemyMapCoordinate(13.7f, 27.7f)),
        ["animus_skyfire_i_enemy_synthetic_doblyn"] = Route(180u, 30u, new AnimusEnemyMapCoordinate(24.6f, 7.3f)),
        ["animus_skyfire_i_enemy_shoalspine_sahagin"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(17.3f, 16.8f)),
        ["animus_skyfire_i_enemy_2nd_cohort_hoplomachus"] = Route(137u, 17u, new AnimusEnemyMapCoordinate(29.5f, 20.8f)),
        ["animus_skyfire_ii_enemy_raging_harrier"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(17.0f, 16.0f)),
        ["animus_skyfire_ii_enemy_biast"] = Route(155u, 53u, new AnimusEnemyMapCoordinate(14.8f, 29.2f)),
        ["animus_skyfire_ii_enemy_natalan_boldwing"] = Route(155u, 53u, new AnimusEnemyMapCoordinate(34.5f, 22.1f)),
        ["animus_skyfire_ii_enemy_shoaltooth_sahagin"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(17.3f, 16.8f)),
        ["animus_skyfire_ii_enemy_shelfscale_reaver"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(13.8f, 17.2f)),
        ["animus_skyfire_ii_enemy_ughamaro_golem"] = Route(180u, 30u, new AnimusEnemyMapCoordinate(27.4f, 7.1f)),
        ["animus_skyfire_ii_enemy_dullahan"] = Route(154u, 7u, new AnimusEnemyMapCoordinate(22.0f, 20.9f)),
        ["animus_skyfire_ii_enemy_sylpheed_sigh"] = Route(152u, 5u, new AnimusEnemyMapCoordinate(28.2f, 12.9f)),
        ["animus_skyfire_ii_enemy_zaharak_archer"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(26.1f, 21.1f)),
        ["animus_skyfire_ii_enemy_tempered_gladiator"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(22.3f, 18.7f)),
        ["animus_netherfire_i_enemy_hexing_harrier"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(17.0f, 16.0f)),
        ["animus_netherfire_i_enemy_gigas_bonze"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(30.0f, 14.7f)),
        ["animus_netherfire_i_enemy_giant_lugger"] = Route(155u, 53u, new AnimusEnemyMapCoordinate(13.7f, 27.7f)),
        ["animus_netherfire_i_enemy_wild_hog"] = Route(153u, 6u, new AnimusEnemyMapCoordinate(30.4f, 25.1f)),
        ["animus_netherfire_i_enemy_sylpheed_screech"] = Route(152u, 5u, new AnimusEnemyMapCoordinate(28.2f, 12.9f)),
        ["animus_netherfire_i_enemy_ughamaro_roundsman"] = Route(180u, 30u, new AnimusEnemyMapCoordinate(24.6f, 7.3f)),
        ["animus_netherfire_i_enemy_shelfclaw_reaver"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(13.8f, 17.2f)),
        ["animus_netherfire_i_enemy_2nd_cohort_laquearius"] = Route(137u, 17u, new AnimusEnemyMapCoordinate(29.5f, 20.8f)),
        ["animus_netherfire_i_enemy_zaharak_fortune_teller"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(31.8f, 18.8f)),
        ["animus_netherfire_i_enemy_tempered_orator"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(22.3f, 18.7f)),
        ["animus_skyfall_i_enemy_mudpuppy"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(13.1f, 10.7f)),
        ["animus_skyfall_i_enemy_lake_cobra"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(25.6f, 12.5f)),
        ["animus_skyfall_i_enemy_giant_reader"] = Route(155u, 53u, new AnimusEnemyMapCoordinate(13.7f, 27.7f)),
        ["animus_skyfall_i_enemy_shelfscale_sahagin"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(17.8f, 19.9f)),
        ["animus_skyfall_i_enemy_sea_wasp"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(13.8f, 17.2f)),
        ["animus_skyfall_i_enemy_ughamaro_quarryman"] = Route(180u, 30u, new AnimusEnemyMapCoordinate(24.6f, 7.3f)),
        ["animus_skyfall_i_enemy_2nd_cohort_eques"] = Route(137u, 17u, new AnimusEnemyMapCoordinate(29.5f, 20.8f)),
        ["animus_skyfall_i_enemy_magitek_vanguard"] = Route(147u, 24u, new AnimusEnemyMapCoordinate(16.8f, 16.9f)),
        ["animus_skyfall_i_enemy_amaljaa_lancer"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(18.1f, 21.0f)),
        ["animus_skyfall_i_enemy_sylphlands_sentinel"] = Route(152u, 5u, new AnimusEnemyMapCoordinate(24.6f, 11.2f)),
        ["animus_skyfall_ii_enemy_gigas_bhikkhu"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(33.1f, 16.1f)),
        ["animus_skyfall_ii_enemy_5th_cohort_hoplomachus"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(10.6f, 14.8f)),
        ["animus_skyfall_ii_enemy_natalan_watchwolf"] = Route(155u, 53u, new AnimusEnemyMapCoordinate(32.9f, 20.7f)),
        ["animus_skyfall_ii_enemy_sylph_bonnet"] = Route(152u, 5u, new AnimusEnemyMapCoordinate(26.1f, 13.2f)),
        ["animus_skyfall_ii_enemy_ked"] = Route(153u, 6u, new AnimusEnemyMapCoordinate(32.6f, 23.7f)),
        ["animus_skyfall_ii_enemy_4th_cohort_laquearius"] = Route(140u, 20u, new AnimusEnemyMapCoordinate(10.6f, 6.0f)),
        ["animus_skyfall_ii_enemy_iron_tortoise"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(16.2f, 25.0f)),
        ["animus_skyfall_ii_enemy_shelfeye_reaver"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(13.8f, 17.2f)),
        ["animus_skyfall_ii_enemy_sapsa_shelfscale"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(14.3f, 14.4f)),
        ["animus_skyfall_ii_enemy_ughamaro_bedesman"] = Route(180u, 30u, new AnimusEnemyMapCoordinate(24.6f, 7.3f)),
        ["animus_netherfall_i_enemy_amaljaa_brigand"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(20.7f, 21.3f)),
        ["animus_netherfall_i_enemy_4th_cohort_secutor"] = Route(140u, 20u, new AnimusEnemyMapCoordinate(11.6f, 6.6f)),
        ["animus_netherfall_i_enemy_5th_cohort_laquearius"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(10.6f, 14.8f)),
        ["animus_netherfall_i_enemy_gigas_sozu"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(30.0f, 14.7f)),
        ["animus_netherfall_i_enemy_snow_wolf"] = Route(155u, 53u, new AnimusEnemyMapCoordinate(16.2f, 31.6f)),
        ["animus_netherfall_i_enemy_sapsa_shelfclaw"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(14.3f, 14.4f)),
        ["animus_netherfall_i_enemy_ughamaro_priest"] = Route(180u, 30u, new AnimusEnemyMapCoordinate(24.6f, 7.3f)),
        ["animus_netherfall_i_enemy_violet_screech"] = Route(152u, 5u, new AnimusEnemyMapCoordinate(24.6f, 11.2f)),
        ["animus_netherfall_i_enemy_ixali_windtalon"] = Route(154u, 7u, new AnimusEnemyMapCoordinate(20.0f, 20.0f)),
        ["animus_netherfall_i_enemy_lesser_kalong"] = Route(153u, 6u, new AnimusEnemyMapCoordinate(30.4f, 25.1f)),
        ["animus_skywind_i_enemy_hippogryph"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(27.0f, 8.0f)),
        ["animus_skywind_i_enemy_5th_cohort_eques"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(10.6f, 14.8f)),
        ["animus_skywind_i_enemy_natalan_windtalon"] = Route(155u, 53u, new AnimusEnemyMapCoordinate(34.5f, 22.1f)),
        ["animus_skywind_i_enemy_sapsa_elbst"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(17.4f, 15.9f)),
        ["animus_skywind_i_enemy_trenchtooth_sahagin"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(20.0f, 19.5f)),
        ["animus_skywind_i_enemy_elite_roundsman"] = Route(180u, 30u, new AnimusEnemyMapCoordinate(24.6f, 7.3f)),
        ["animus_skywind_i_enemy_2nd_cohort_secutor"] = Route(137u, 17u, new AnimusEnemyMapCoordinate(29.5f, 20.8f)),
        ["animus_skywind_i_enemy_ahriman"] = Route(147u, 24u, new AnimusEnemyMapCoordinate(24.5f, 21.3f)),
        ["animus_skywind_i_enemy_amaljaa_thaumaturge"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(20.2f, 20.8f)),
        ["animus_skywind_i_enemy_sylpheed_snarl"] = Route(152u, 5u, new AnimusEnemyMapCoordinate(28.2f, 12.9f)),
        ["animus_skywind_ii_enemy_gigas_shramana"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(30.0f, 14.7f)),
        ["animus_skywind_ii_enemy_5th_cohort_signifer"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(10.6f, 14.8f)),
        ["animus_skywind_ii_enemy_watchwolf"] = Route(154u, 7u, new AnimusEnemyMapCoordinate(19.2f, 19.8f)),
        ["animus_skywind_ii_enemy_dreamtoad"] = Route(152u, 5u, new AnimusEnemyMapCoordinate(27.5f, 18.3f)),
        ["animus_skywind_ii_enemy_zaharak_battle_drake"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(31.8f, 18.8f)),
        ["animus_skywind_ii_enemy_amaljaa_archer"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(20.6f, 23.6f)),
        ["animus_skywind_ii_enemy_4th_cohort_signifer"] = Route(140u, 20u, new AnimusEnemyMapCoordinate(12.2f, 6.9f)),
        ["animus_skywind_ii_enemy_elite_priest"] = Route(180u, 30u, new AnimusEnemyMapCoordinate(24.6f, 7.3f)),
        ["animus_skywind_ii_enemy_sapsa_shelftooth"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(14.3f, 14.4f)),
        ["animus_skywind_ii_enemy_natalan_fogcaller"] = Route(155u, 53u, new AnimusEnemyMapCoordinate(34.5f, 22.1f), new AnimusEnemyMapCoordinate(32.0f, 18.0f), new AnimusEnemyMapCoordinate(34.0f, 20.0f), new AnimusEnemyMapCoordinate(34.0f, 23.0f)),
        ["animus_skyearth_i_enemy_violet_sigh"] = Route(152u, 5u, new AnimusEnemyMapCoordinate(24.5f, 11.1f)),
        ["animus_skyearth_i_enemy_ixali_boldwing"] = Route(154u, 7u, new AnimusEnemyMapCoordinate(19.2f, 19.8f)),
        ["animus_skyearth_i_enemy_amaljaa_scavenger"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(19.4f, 21.0f)),
        ["animus_skyearth_i_enemy_zaharak_pugilist"] = Route(146u, 23u, new AnimusEnemyMapCoordinate(26.0f, 21.2f)),
        ["animus_skyearth_i_enemy_axolotl"] = Route(138u, 18u, new AnimusEnemyMapCoordinate(13.9f, 15.5f)),
        ["animus_skyearth_i_enemy_elite_quarryman"] = Route(180u, 30u, new AnimusEnemyMapCoordinate(24.6f, 7.3f)),
        ["animus_skyearth_i_enemy_2nd_cohort_signifer"] = Route(137u, 17u, new AnimusEnemyMapCoordinate(29.5f, 20.8f)),
        ["animus_skyearth_i_enemy_natalan_swiftbeak"] = Route(155u, 53u, new AnimusEnemyMapCoordinate(34.5f, 22.1f)),
        ["animus_skyearth_i_enemy_5th_cohort_secutor"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(10.6f, 14.8f)),
        ["animus_skyearth_i_enemy_hapalit"] = Route(156u, 25u, new AnimusEnemyMapCoordinate(31.0f, 5.6f)),
    };

    public static bool TryFind(string progressKey, out AnimusEnemyRouteDefinition route)
    {
        if (Routes.TryGetValue(progressKey, out var resolvedRoute))
        {
            route = resolvedRoute;
            return true;
        }

        route = null!;
        return false;
    }

    private static AnimusEnemyRouteDefinition Route(uint territoryTypeRowId, uint mapRowId, params AnimusEnemyMapCoordinate[] anchors)
        => new(territoryTypeRowId, mapRowId, anchors);
}