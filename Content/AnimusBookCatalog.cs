using System.Collections.ObjectModel;
using System.Linq;

namespace iFate.Content;

public static class AnimusBookCatalog
{
    private static readonly IReadOnlyList<AnimusBookDefinition> Books = new ReadOnlyCollection<AnimusBookDefinition>(
    [
        CreateBook(
            "skyfire_i",
            "Book of Skyfire I",
            "fire",
            1,
            previousBookKey: null,
            initiallyAvailable: true,
            Enemy("skyfire_i", "daring_harrier", "Daring Harrier", "Mor Dhona", "Fogfens (x16.9, y16.4)"),
            Enemy("skyfire_i", "5th_cohort_vanguard", "5th Cohort Vanguard", "Mor Dhona", "Castrum Centri (x10.6, y15.1)"),
            Enemy("skyfire_i", "4th_cohort_hoplomachus", "4th Cohort Hoplomachus", "Western Thanalan", "Imperial Outpost (x10.5, y6.0)"),
            Enemy("skyfire_i", "basilisk", "Basilisk", "Northern Thanalan", "Bluefog (x22.8, y22.9)"),
            Enemy("skyfire_i", "zanrak_pugilist", "Zanr'ak Pugilist", "Southern Thanalan", "Zanr'ak (x19.0, y25.0)"),
            Enemy("skyfire_i", "milkroot_cluster", "Milkroot Cluster", "East Shroud", "Sylphlands (x24.2, y16.8)"),
            Enemy("skyfire_i", "giant_logger", "Giant Logger", "Coerthas Central Highlands", "Boulder Downs (x13.0, y25.0)"),
            Enemy("skyfire_i", "synthetic_doblyn", "Synthetic Doblyn", "Outer La Noscea", "U'Ghamaro Mines (x23.0, y8.0)"),
            Enemy("skyfire_i", "shoalspine_sahagin", "Shoalspine Sahagin", "Western La Noscea", "Sapsa Spawning Grounds (x17.0, y15.0)"),
            Enemy("skyfire_i", "2nd_cohort_hoplomachus", "2nd Cohort Hoplomachus", "Eastern La Noscea", "Agelyss Wise (x25.0, y21.0)"),
            Dungeon("skyfire_i", "tam_tara", "The Tam-Tara Deepcroft", "Defeat Galvanth the Dominator in The Tam-Tara Deepcroft."),
            Dungeon("skyfire_i", "stone_vigil", "The Stone Vigil", "Defeat Isgebind in The Stone Vigil."),
            Dungeon("skyfire_i", "lost_city", "The Lost City of Amdapor", "Defeat Diabolos in The Lost City of Amdapor."),
            Fate("skyfire_i", "giant_seps", "Giant Seps", "Coerthas Central Highlands", "Boss FATE near x8.6, y12.0."),
            Fate("skyfire_i", "make_it_rain", "Make It Rain", "Outer La Noscea", "Boss FATE near x25.0, y18.0."),
            Fate("skyfire_i", "enmity_of_my_enemy", "The Enmity of My Enemy", "East Shroud", "Defense chain FATE near x27.0, y21.6. Requires The Enemy of My Enemy; start by speaking to Mianne Thousandmalm at Larkscall (x28.2, y20.3)."),
            Leve("skyfire_i", "pale_oblation", "Necrologos: Pale Oblation", "Northern Thanalan", "General leve from Rurubana at Camp Bluefog (x22.0, y29.0)."),
            Leve("skyfire_i", "an_imp_mobile", "An Imp Mobile", "Coerthas Central Highlands", "Maelstrom Grand Company leve from Lodille at Whitebrim Front (x11.9, y16.8)."),
            Leve("skyfire_i", "awry_salvages", "The Awry Salvages", "Mor Dhona", "Twin Adder Grand Company leve from Eidhart at Saint Coinach's Find (x30.0, y12.0).")),

        CreateBook(
            "skyfire_ii",
            "Book of Skyfire II",
            "fire",
            2,
            previousBookKey: "skyfire_i",
            initiallyAvailable: false,
            Enemy("skyfire_ii", "raging_harrier", "Raging Harrier", "Mor Dhona", "Fogfens (x17.0, y17.0)"),
            Enemy("skyfire_ii", "biast", "Biast", "Coerthas Central Highlands", "Boulder Downs (x16.0, y30.0)"),
            Enemy("skyfire_ii", "natalan_boldwing", "Natalan Boldwing", "Coerthas Central Highlands", "Natalan (x33.0, y18.0)"),
            Enemy("skyfire_ii", "shoaltooth_sahagin", "Shoaltooth Sahagin", "Western La Noscea", "Sapsa Spawning Grounds (x17.0, y17.0)"),
            Enemy("skyfire_ii", "shelfscale_reaver", "Shelfscale Reaver", "Western La Noscea", "Halfstone (x13.0, y17.0)"),
            Enemy("skyfire_ii", "ughamaro_golem", "U'Ghamaro Golem", "Outer La Noscea", "U'Ghamaro Mines (x27.5, y7.3)"),
            Enemy("skyfire_ii", "dullahan", "Dullahan", "North Shroud", "Proud Creek (x22.5, y20.0)"),
            Enemy("skyfire_ii", "sylpheed_sigh", "Sylpheed Sigh", "East Shroud", "Sylphlands (x29.0, y17.0)"),
            Enemy("skyfire_ii", "zaharak_archer", "Zahar'ak Archer", "Southern Thanalan", "Zahar'ak (x25.0, y21.0)"),
            Enemy("skyfire_ii", "tempered_gladiator", "Tempered Gladiator", "Southern Thanalan", "Zanr'ak (x21.5, y19.6)"),
            Dungeon("skyfire_ii", "brayflox", "Brayflox's Longstop", "Defeat Aiatar in Brayflox's Longstop."),
            Dungeon("skyfire_ii", "wanderers_palace", "The Wanderer's Palace", "Defeat Tonberry King in The Wanderer's Palace."),
            Dungeon("skyfire_ii", "copperbell_hard", "Copperbell Mines (Hard)", "Defeat Ouranos in Copperbell Mines (Hard)."),
            Fate("skyfire_ii", "heroes_of_the_2nd", "Heroes of the 2nd", "Southern Thanalan", "Kill-enemies FATE near x21.0, y16.0."),
            Fate("skyfire_ii", "breaching_south_tidegate", "Breaching South Tidegate", "Western La Noscea", "Boss chain FATE near x18.0, y22.0. Requires Gauging South Tidegate first."),
            Fate("skyfire_ii", "air_supply", "Air Supply", "North Shroud", "Kill-enemies FATE near x19.0, y20.0. Only Airstones and Ixali Swiftbeaks count."),
            Leve("skyfire_ii", "dont_forget_to_cry", "Don't Forget to Cry", "Northern Thanalan", "General leve from Rurubana at Camp Bluefog (x22.0, y29.0)."),
            Leve("skyfire_ii", "yellow_is_the_new_black", "Yellow Is the New Black", "Coerthas Central Highlands", "Twin Adder Grand Company leve from Lodille at Whitebrim Front (x12.0, y16.8)."),
            Leve("skyfire_ii", "museum_is_closed", "The Museum Is Closed", "Mor Dhona", "Immortal Flames Grand Company leve from Eidhart at Saint Coinach's Find (x30.0, y12.0).")),

        CreateBook(
            "netherfire_i",
            "Book of Netherfire I",
            "fire",
            3,
            previousBookKey: "skyfire_ii",
            initiallyAvailable: false,
            Enemy("netherfire_i", "hexing_harrier", "Hexing Harrier", "Mor Dhona", "Fogfens (x16.0, y15.0)"),
            Enemy("netherfire_i", "gigas_bonze", "Gigas Bonze", "Mor Dhona", "North Silvertear (x27.0, y9.0)"),
            Enemy("netherfire_i", "giant_lugger", "Giant Lugger", "Coerthas Central Highlands", "Boulder Downs (x13.0, y27.0)"),
            Enemy("netherfire_i", "wild_hog", "Wild Hog", "South Shroud", "Urth's Gift (x29.0, y24.0)"),
            Enemy("netherfire_i", "sylpheed_screech", "Sylpheed Screech", "East Shroud", "Sylphlands (x28.0, y15.0)"),
            Enemy("netherfire_i", "ughamaro_roundsman", "U'Ghamaro Roundsman", "Outer La Noscea", "U'Ghamaro Mines (x23.0, y7.0)"),
            Enemy("netherfire_i", "shelfclaw_reaver", "Shelfclaw Reaver", "Western La Noscea", "Halfstone (x13.0, y17.0)"),
            Enemy("netherfire_i", "2nd_cohort_laquearius", "2nd Cohort Laquearius", "Eastern La Noscea", "Agelyss Wise (x29.0, y20.0)"),
            Enemy("netherfire_i", "zaharak_fortune_teller", "Zahar'ak Fortune-teller", "Southern Thanalan", "Zahar'ak (x29.0, y19.0)"),
            Enemy("netherfire_i", "tempered_orator", "Tempered Orator", "Southern Thanalan", "Zanr'ak (x21.0, y20.0)"),
            Dungeon("netherfire_i", "qarn", "The Sunken Temple of Qarn", "Defeat Adjudicator in The Sunken Temple of Qarn."),
            Dungeon("netherfire_i", "haukke_hard", "Haukke Manor (Hard)", "Defeat Halicarnassus in Haukke Manor (Hard)."),
            Dungeon("netherfire_i", "halatali_hard", "Halatali (Hard)", "Defeat Mumuepo the Beholden in Halatali (Hard)."),
            Fate("netherfire_i", "another_notch_on_the_torch", "Another Notch on the Torch", "Mor Dhona", "Boss FATE near x31.0, y5.0."),
            Fate("netherfire_i", "everythings_better", "Everything's Better", "East Shroud", "Kill-enemies FATE near x23.0, y14.0."),
            Fate("netherfire_i", "return_to_cinder", "Return to Cinder", "Southern Thanalan", "Boss FATE near x24.0, y26.0."),
            Leve("netherfire_i", "circling_the_ceruleum", "Circling the Ceruleum", "Northern Thanalan", "General leve from Rurubana at Camp Bluefog (x22.0, y29.0)."),
            Leve("netherfire_i", "if_you_put_it_that_way", "If You Put It That Way", "Coerthas Central Highlands", "Immortal Flames Grand Company leve from Lodille at Whitebrim Front (x11.0, y16.0)."),
            Leve("netherfire_i", "one_big_problem_solved", "One Big Problem Solved", "Mor Dhona", "Maelstrom Grand Company leve from Eidhart at Saint Coinach's Find (x30.0, y12.0).")),

        CreateBook(
            "skyfall_i",
            "Book of Skyfall I",
            "fall",
            4,
            previousBookKey: null,
            initiallyAvailable: true,
            Enemy("skyfall_i", "mudpuppy", "Mudpuppy", "Mor Dhona", "Fogfens (x14.0, y11.0)"),
            Enemy("skyfall_i", "lake_cobra", "Lake Cobra", "Mor Dhona", "North Silvertear (x26.0, y12.0)"),
            Enemy("skyfall_i", "giant_reader", "Giant Reader", "Coerthas Central Highlands", "Boulder Downs (x12.0, y25.0)"),
            Enemy("skyfall_i", "shelfscale_sahagin", "Shelfscale Sahagin", "Western La Noscea", "Halfstone (x17.0, y19.0)"),
            Enemy("skyfall_i", "sea_wasp", "Sea Wasp", "Western La Noscea", "Halfstone (x14.0, y17.0)"),
            Enemy("skyfall_i", "ughamaro_quarryman", "U'Ghamaro Quarryman", "Outer La Noscea", "U'Ghamaro Mines (x23.0, y7.0)"),
            Enemy("skyfall_i", "2nd_cohort_eques", "2nd Cohort Eques", "Eastern La Noscea", "Agelyss Wise (x29.0, y21.0)"),
            Enemy("skyfall_i", "magitek_vanguard", "Magitek Vanguard", "Northern Thanalan", "Raubahn's Push (x17.0, y17.0)"),
            Enemy("skyfall_i", "amaljaa_lancer", "Amalj'aa Lancer", "Southern Thanalan", "Zanr'ak (x20.0, y20.0)"),
            Enemy("skyfall_i", "sylphlands_sentinel", "Sylphlands Sentinel", "East Shroud", "Sylphlands (x20.0, y10.0)"),
            Dungeon("skyfall_i", "copperbell", "Copperbell Mines", "Defeat Gyges the Great in Copperbell Mines."),
            Dungeon("skyfall_i", "dzemael", "Dzemael Darkhold", "Defeat Batraal in Dzemael Darkhold."),
            Dungeon("skyfall_i", "brayflox_hard", "Brayflox's Longstop (Hard)", "Defeat Gobmachine G-VI in Brayflox's Longstop (Hard)."),
            Fate("skyfall_i", "bellyful", "Bellyful", "Coerthas Central Highlands", "Boss FATE near x34.0, y14.0."),
            Fate("skyfall_i", "the_kings_justice", "The King's Justice", "Western La Noscea", "Boss FATE near x14.0, y34.0."),
            Fate("skyfall_i", "quartz_coupling", "Quartz Coupling", "Eastern Thanalan", "Kill-enemies FATE near x26.0, y24.0."),
            Leve("skyfall_i", "circling_the_ceruleum", "Circling the Ceruleum", "Northern Thanalan", "General leve from Rurubana at Camp Bluefog (x22.0, y29.0)."),
            Leve("skyfall_i", "whispers_of_the_gem", "Necrologos: Whispers of the Gem", "Coerthas Central Highlands", "General leve from Voilinaut at Whitebrim Front (x12.0, y16.0)."),
            Leve("skyfall_i", "go_home_to_mama", "Go Home to Mama", "Mor Dhona", "Maelstrom Grand Company leve from Eidhart at Saint Coinach's Find (x30.0, y12.0).")),

        CreateBook(
            "skyfall_ii",
            "Book of Skyfall II",
            "fall",
            5,
            previousBookKey: "skyfall_i",
            initiallyAvailable: false,
            Enemy("skyfall_ii", "gigas_bhikkhu", "Gigas Bhikkhu", "Mor Dhona", "North Silvertear (x33.0, y14.0)"),
            Enemy("skyfall_ii", "5th_cohort_hoplomachus", "5th Cohort Hoplomachus", "Mor Dhona", "Fogfens (x12.0, y12.0)"),
            Enemy("skyfall_ii", "natalan_watchwolf", "Natalan Watchwolf", "Coerthas Central Highlands", "Natalan (x31.0, y17.0)"),
            Enemy("skyfall_ii", "sylph_bonnet", "Sylph Bonnet", "East Shroud", "Sylphlands (x26.0, y13.0)"),
            Enemy("skyfall_ii", "ked", "Ked", "South Shroud", "Urth's Gift (x31.6, y24.3)"),
            Enemy("skyfall_ii", "4th_cohort_laquearius", "4th Cohort Laquearius", "Western Thanalan", "Cape Westwind (x10.0, y6.0)"),
            Enemy("skyfall_ii", "iron_tortoise", "Iron Tortoise", "Southern Thanalan", "Zanr'ak (x16.0, y24.0)"),
            Enemy("skyfall_ii", "shelfeye_reaver", "Shelfeye Reaver", "Western La Noscea", "Halfstone (x13.0, y17.0)"),
            Enemy("skyfall_ii", "sapsa_shelfscale", "Sapsa Shelfscale", "Western La Noscea", "Sapsa Spawning Grounds (x14.0, y14.0)"),
            Enemy("skyfall_ii", "ughamaro_bedesman", "U'Ghamaro Bedesman", "Outer La Noscea", "U'Ghamaro Mines (x23.0, y8.0)"),
            Dungeon("skyfall_ii", "totorak", "The Thousand Maws of Toto-Rak", "Defeat Graffias in The Thousand Maws of Toto-Rak."),
            Dungeon("skyfall_ii", "amdapor_keep", "Amdapor Keep", "Defeat Anantaboga in Amdapor Keep."),
            Dungeon("skyfall_ii", "haukke_hard", "Haukke Manor (Hard)", "Defeat Halicarnassus in Haukke Manor (Hard)."),
            Fate("skyfall_ii", "black_and_nburu", "Black and Nburu", "Mor Dhona", "Boss FATE near x16.0, y14.0."),
            Fate("skyfall_ii", "breaching_north_tidegate", "Breaching North Tidegate", "Western La Noscea", "Boss chain FATE near x21.0, y19.0. Requires Gauging North Tidegate first."),
            Fate("skyfall_ii", "breaking_dawn", "Breaking Dawn", "East Shroud", "Boss FATE near x32.0, y14.0."),
            Leve("skyfall_ii", "someones_in_the_doghouse", "Someone's in the Doghouse", "Northern Thanalan", "General leve from Rurubana at Camp Bluefog (x22.0, y29.0)."),
            Leve("skyfall_ii", "get_off_our_lake", "Get Off Our Lake", "Mor Dhona", "Twin Adder Grand Company leve from Eidhart at Saint Coinach's Find (x30.0, y12.0)."),
            Leve("skyfall_ii", "areas_a_bit_sketchy", "The Area's a Bit Sketchy", "Coerthas Central Highlands", "General leve from Voilinaut at Whitebrim Front (x12.6, y16.7).")),

        CreateBook(
            "netherfall_i",
            "Book of Netherfall I",
            "fall",
            6,
            previousBookKey: "skyfall_ii",
            initiallyAvailable: false,
            Enemy("netherfall_i", "amaljaa_brigand", "Amalj'aa Brigand", "Southern Thanalan", "Zanr'ak (x20.0, y21.0)"),
            Enemy("netherfall_i", "4th_cohort_secutor", "4th Cohort Secutor", "Western Thanalan", "Cape Westwind (x9.0, y6.0)"),
            Enemy("netherfall_i", "5th_cohort_laquearius", "5th Cohort Laquearius", "Mor Dhona", "Fogfens (x12.0, y12.0)"),
            Enemy("netherfall_i", "gigas_sozu", "Gigas Sozu", "Mor Dhona", "North Silvertear (x29.0, y14.0)"),
            Enemy("netherfall_i", "snow_wolf", "Snow Wolf", "Coerthas Central Highlands", "Boulder Downs (x16.0, y31.6)"),
            Enemy("netherfall_i", "sapsa_shelfclaw", "Sapsa Shelfclaw", "Western La Noscea", "Sapsa Spawning Grounds (x14.0, y15.0)"),
            Enemy("netherfall_i", "ughamaro_priest", "U'Ghamaro Priest", "Outer La Noscea", "U'Ghamaro Mines (x22.0, y6.0)"),
            Enemy("netherfall_i", "violet_screech", "Violet Screech", "East Shroud", "Sylphlands (x24.0, y14.0)"),
            Enemy("netherfall_i", "ixali_windtalon", "Ixali Windtalon", "North Shroud", "Proud Creek (x19.0, y19.0)"),
            Enemy("netherfall_i", "lesser_kalong", "Lesser Kalong", "South Shroud", "Urth's Gift (x29.0, y23.0)"),
            Dungeon("netherfall_i", "cutters_cry", "Cutter's Cry", "Defeat Chimera in Cutter's Cry."),
            Dungeon("netherfall_i", "pharos_sirius", "Pharos Sirius", "Defeat Siren in Pharos Sirius."),
            Dungeon("netherfall_i", "lost_city", "The Lost City of Amdapor", "Defeat Diabolos in The Lost City of Amdapor."),
            Fate("netherfall_i", "rude_awakening", "Rude Awakening", "North Shroud", "Boss FATE near x22.0, y20.0."),
            Fate("netherfall_i", "ceruleum_road", "The Ceruleum Road", "Northern Thanalan", "Escort FATE near x21.0, y29.0. Speak with the Wary Merchant at Camp Bluefog to start."),
            Fate("netherfall_i", "the_four_winds", "The Four Winds", "Coerthas Central Highlands", "Boss FATE near x34.0, y20.0."),
            Leve("netherfall_i", "gut_feeling", "Got a Gut Feeling about This", "Coerthas Central Highlands", "General leve from Voilinaut at Whitebrim Front (x12.0, y16.0)."),
            Leve("netherfall_i", "subduing_the_subprime", "Subduing the Subprime", "Northern Thanalan", "General leve from Rurubana at Camp Bluefog (x22.0, y29.0)."),
            Leve("netherfall_i", "who_writes_history", "Who Writes History", "Mor Dhona", "Immortal Flames Grand Company leve from Eidhart at Saint Coinach's Find (x30.0, y12.0).")),

        CreateBook(
            "skywind_i",
            "Book of Skywind I",
            "wind",
            7,
            previousBookKey: null,
            initiallyAvailable: true,
            Enemy("skywind_i", "hippogryph", "Hippogryph", "Mor Dhona", "North Silvertear (x33.0, y11.0)"),
            Enemy("skywind_i", "5th_cohort_eques", "5th Cohort Eques", "Mor Dhona", "Fogfens (x12.0, y12.0)"),
            Enemy("skywind_i", "natalan_windtalon", "Natalan Windtalon", "Coerthas Central Highlands", "Natalan (x34.0, y22.0)"),
            Enemy("skywind_i", "sapsa_elbst", "Sapsa Elbst", "Western La Noscea", "Sapsa Spawning Grounds (x17.0, y15.0)"),
            Enemy("skywind_i", "trenchtooth_sahagin", "Trenchtooth Sahagin", "Western La Noscea", "Halfstone (x20.0, y20.0)"),
            Enemy("skywind_i", "elite_roundsman", "Elite Roundsman", "Outer La Noscea", "U'Ghamaro Mines (x25.0, y8.0)"),
            Enemy("skywind_i", "2nd_cohort_secutor", "2nd Cohort Secutor", "Eastern La Noscea", "Agelyss Wise (x25.0, y21.0)"),
            Enemy("skywind_i", "ahriman", "Ahriman", "Northern Thanalan", "Bluefog (x24.0, y21.0)"),
            Enemy("skywind_i", "amaljaa_thaumaturge", "Amalj'aa Thaumaturge", "Southern Thanalan", "Zanr'ak (x18.0, y19.0)"),
            Enemy("skywind_i", "sylpheed_snarl", "Sylpheed Snarl", "East Shroud", "Sylphlands (x28.0, y17.0)"),
            Dungeon("skywind_i", "sastasha", "Sastasha", "Defeat Denn the Orcatoothed in Sastasha."),
            Dungeon("skywind_i", "aurum_vale", "The Aurum Vale", "Defeat Miser's Mistress in The Aurum Vale."),
            Dungeon("skywind_i", "halatali_hard", "Halatali (Hard)", "Defeat Mumuepo the Beholden in Halatali (Hard)."),
            Fate("skywind_i", "surprise", "Surprise", "Upper La Noscea", "Defense FATE near x26.0, y18.0. Fails quickly if nobody is present; camp the spawn point."),
            Fate("skywind_i", "in_spite_of_it_all", "In Spite of It All", "Central Shroud", "Boss FATE near x11.0, y18.0."),
            Fate("skywind_i", "good_to_be_bud", "Good to Be Bud", "Mor Dhona", "Kill-enemies FATE near x13.0, y12.0."),
            Leve("skywind_i", "subduing_the_subprime", "Subduing the Subprime", "Northern Thanalan", "General leve from Rurubana at Camp Bluefog (x22.0, y29.0)."),
            Leve("skywind_i", "big_mouth", "Someone's Got a Big Mouth", "Coerthas Central Highlands", "Maelstrom Grand Company leve from Lodille at Whitebrim Front (x11.0, y16.0)."),
            Leve("skywind_i", "big_bad_idea", "Big, Bad Idea", "Mor Dhona", "General leve from K'leytai at Saint Coinach's Find (x29.0, y12.0).")),

        CreateBook(
            "skywind_ii",
            "Book of Skywind II",
            "wind",
            8,
            previousBookKey: "skywind_i",
            initiallyAvailable: false,
            Enemy("skywind_ii", "gigas_shramana", "Gigas Shramana", "Mor Dhona", "North Silvertear (x28.0, y13.0)"),
            Enemy("skywind_ii", "5th_cohort_signifer", "5th Cohort Signifer", "Mor Dhona", "Fogfens (x10.0, y13.0)"),
            Enemy("skywind_ii", "watchwolf", "Watchwolf", "North Shroud", "Proud Creek (x19.0, y19.0)"),
            Enemy("skywind_ii", "dreamtoad", "Dreamtoad", "East Shroud", "Sylphlands (x26.0, y18.0)"),
            Enemy("skywind_ii", "zaharak_battle_drake", "Zahar'ak Battle Drake", "Southern Thanalan", "Zahar'ak (x30.0, y19.0)"),
            Enemy("skywind_ii", "amaljaa_archer", "Amalj'aa Archer", "Southern Thanalan", "Zanr'ak (x20.0, y22.0)"),
            Enemy("skywind_ii", "4th_cohort_signifer", "4th Cohort Signifer", "Western Thanalan", "Cape Westwind (x11.0, y7.0)"),
            Enemy("skywind_ii", "elite_priest", "Elite Priest", "Outer La Noscea", "U'Ghamaro Mines (x24.0, y7.0)"),
            Enemy("skywind_ii", "sapsa_shelftooth", "Sapsa Shelftooth", "Western La Noscea", "Sapsa Spawning Grounds (x15.0, y15.0)"),
            Enemy("skywind_ii", "natalan_fogcaller", "Natalan Fogcaller", "Coerthas Central Highlands", "Natalan (x32.0, y18.0 / x34.0, y20.0 / x34.0, y23.0)"),
            Dungeon("skywind_ii", "haukke", "Haukke Manor", "Defeat Lady Amandine in Haukke Manor."),
            Dungeon("skywind_ii", "copperbell_hard", "Copperbell Mines (Hard)", "Defeat Ouranos in Copperbell Mines (Hard)."),
            Dungeon("skywind_ii", "brayflox_hard", "Brayflox's Longstop (Hard)", "Defeat Gobmachine G-VI in Brayflox's Longstop (Hard)."),
            Fate("skywind_ii", "taken", "Taken", "Southern Thanalan", "Kill-enemies FATE near x18.0, y20.0."),
            Fate("skywind_ii", "tower_of_power", "Tower of Power", "Coerthas Central Highlands", "Kill-enemies FATE near x10.5, y28.6. Speak with the House Haillenarte Guard to start."),
            Fate("skywind_ii", "what_gored_before", "What Gored Before", "South Shroud", "Boss FATE near x32.0, y25.0."),
            Leve("skywind_ii", "pale_oblation", "Necrologos: Pale Oblation", "Northern Thanalan", "General leve from Rurubana at Camp Bluefog (x22.0, y29.0)."),
            Leve("skywind_ii", "bloodhounds_of_coerthas", "The Bloodhounds of Coerthas", "Coerthas Central Highlands", "Twin Adder Grand Company leve from Lodille at Whitebrim Front (x11.0, y16.0)."),
            Leve("skywind_ii", "put_your_stomp_on_it", "Put Your Stomp on It", "Mor Dhona", "General leve from K'leytai at Saint Coinach's Find (x29.0, y12.0).")),

        CreateBook(
            "skyearth_i",
            "Book of Skyearth I",
            "earth",
            9,
            previousBookKey: null,
            initiallyAvailable: true,
            Enemy("skyearth_i", "violet_sigh", "Violet Sigh", "East Shroud", "Sylphlands (x24.0, y13.0)"),
            Enemy("skyearth_i", "ixali_boldwing", "Ixali Boldwing", "North Shroud", "Proud Creek (x21.0, y20.0)"),
            Enemy("skyearth_i", "amaljaa_scavenger", "Amalj'aa Scavenger", "Southern Thanalan", "Zanr'ak (x20.0, y21.0)"),
            Enemy("skyearth_i", "zaharak_pugilist", "Zahar'ak Pugilist", "Southern Thanalan", "Zahar'ak (x23.0, y21.0)"),
            Enemy("skyearth_i", "axolotl", "Axolotl", "Western La Noscea", "Sapsa Spawning Grounds (x14.0, y15.0)"),
            Enemy("skyearth_i", "elite_quarryman", "Elite Quarryman", "Outer La Noscea", "U'Ghamaro Mines (x24.0, y7.0)"),
            Enemy("skyearth_i", "2nd_cohort_signifer", "2nd Cohort Signifer", "Eastern La Noscea", "Agelyss Wise (x30.0, y20.0)"),
            Enemy("skyearth_i", "natalan_swiftbeak", "Natalan Swiftbeak", "Coerthas Central Highlands", "Natalan (x31.0, y17.0)"),
            Enemy("skyearth_i", "5th_cohort_secutor", "5th Cohort Secutor", "Mor Dhona", "Fogfens (x10.0, y13.0)"),
            Enemy("skyearth_i", "hapalit", "Hapalit", "Mor Dhona", "North Silvertear (x30.0, y5.0)"),
            Dungeon("skyearth_i", "halatali", "Halatali", "Defeat Tangata in Halatali."),
            Dungeon("skyearth_i", "amdapor_keep", "Amdapor Keep", "Defeat Anantaboga in Amdapor Keep."),
            Dungeon("skyearth_i", "pharos_sirius", "Pharos Sirius", "Defeat Siren in Pharos Sirius."),
            Fate("skyearth_i", "taste_of_fear", "The Taste of Fear", "Coerthas Central Highlands", "Boss FATE near x4.8, y21.8."),
            Fate("skyearth_i", "big_bagoly_theory", "The Big Bagoly Theory", "Eastern Thanalan", "Boss FATE near x30.0, y25.0 on the lower map level."),
            Fate("skyearth_i", "schism", "Schism", "Outer La Noscea", "Boss FATE near x25.0, y16.0. Speak with the Storm Private at x23.0, y16.0 and destroy all crates before the boss appears."),
            Leve("skyearth_i", "dont_forget_to_cry", "Don't Forget to Cry", "Northern Thanalan", "General leve from Rurubana at Camp Bluefog (x22.0, y29.0)."),
            Leve("skyearth_i", "liminal_ones", "Necrologos: The Liminal Ones", "Mor Dhona", "General leve from K'leytai at Saint Coinach's Find (x29.0, y12.0)."),
            Leve("skyearth_i", "no_big_whoop", "No Big Whoop", "Coerthas Central Highlands", "Immortal Flames Grand Company leve from Lodille at Whitebrim Front (x11.0, y16.0)."))
    ]);

    public static IReadOnlyList<AnimusBookDefinition> AllBooks()
        => Books;

    public static AnimusBookDefinition? FindBook(string? bookKey)
    {
        var key = Normalize(bookKey);
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        return Books.FirstOrDefault(book => Normalize(book.BookKey) == key);
    }

    public static string GetFamilyShortLabel(string? familyKey)
        => Normalize(familyKey) switch
        {
            "fire" => "Fire",
            "fall" => "Fall",
            "wind" => "Wind",
            "earth" => "Earth",
            _ => "Unknown",
        };

    public static string GetFamilyMenuLabel(string? familyKey)
        => $"The Books of {GetFamilyShortLabel(familyKey)}";

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return value.Trim().ToLowerInvariant();
    }

    private static AnimusBookDefinition CreateBook(
        string bookKey,
        string title,
        string familyKey,
        int sortOrder,
        string? previousBookKey,
        bool initiallyAvailable,
        params AnimusObjectiveDefinition[] objectives)
        => new(
            bookKey,
            title,
            GetFamilyShortLabel(familyKey),
            GetFamilyMenuLabel(familyKey),
            sortOrder,
            previousBookKey ?? string.Empty,
            initiallyAvailable,
            new ReadOnlyCollection<AnimusObjectiveDefinition>(objectives));

    private static AnimusObjectiveDefinition Enemy(string bookKey, string objectiveKey, string title, string zoneName, string detail)
        => new($"animus_{bookKey}_enemy_{objectiveKey}", AnimusObjectiveKind.Enemy, title, zoneName, detail, 3, "kills");

    private static AnimusObjectiveDefinition Dungeon(string bookKey, string objectiveKey, string title, string detail)
        => new($"animus_{bookKey}_dungeon_{objectiveKey}", AnimusObjectiveKind.Dungeon, title, title, detail, 1, "clear");

    private static AnimusObjectiveDefinition Fate(string bookKey, string objectiveKey, string title, string zoneName, string detail)
        => new($"animus_{bookKey}_fate_{objectiveKey}", AnimusObjectiveKind.Fate, title, zoneName, detail, 1, "clear");

    private static AnimusObjectiveDefinition Leve(string bookKey, string objectiveKey, string title, string zoneName, string detail)
        => new($"animus_{bookKey}_leve_{objectiveKey}", AnimusObjectiveKind.Leve, title, zoneName, detail, 1, "clear");
}

public enum AnimusObjectiveKind
{
    Enemy = 0,
    Dungeon = 1,
    Fate = 2,
    Leve = 3,
}

public sealed record AnimusBookDefinition(
    string BookKey,
    string Title,
    string FamilyLabel,
    string FamilyMenuLabel,
    int SortOrder,
    string PreviousBookKey,
    bool InitiallyAvailable,
    IReadOnlyList<AnimusObjectiveDefinition> Objectives);

public sealed record AnimusObjectiveDefinition(
    string ProgressKey,
    AnimusObjectiveKind Kind,
    string Title,
    string ZoneName,
    string Detail,
    int TargetCount,
    string UnitLabel);