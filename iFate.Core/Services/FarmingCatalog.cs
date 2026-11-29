// Game identifiers and locations cross-checked against Auto FATE Grind/FATE Autopilot catalogues.
namespace iFate.Services;
public sealed record FarmingDrop(uint ItemId, uint[] Zones, int PerWeapon);
public sealed record FarmingRelicGoal(string Id, string Name, string Gate, uint QuestId, FarmingDrop[] Drops);
public sealed record FarmingYokai(uint MinionId, uint MedalId, uint WeaponId, uint[] Zones);
public sealed record FarmingVendorLocation(string Name, uint BaseId, uint Zone, float X, float Y, float Z, bool IsHub);
public static class FarmingCatalog {
public static bool UsesFourSharedFateRanks(uint zone) => zone is >= 1187u and <= 1192u;
public static readonly FarmingRelicGoal[] Relics = [
new("relicatma","Atma (Zodiac)","ZenithEquipped",66971u,[new(7851u,[148u],1),new(7852u,[146u],1),new(7853u,[139u],1),new(7854u,[152u],1),new(7855u,[145u],1),new(7856u,[134u],1),new(7857u,[140u],1),new(7858u,[180u],1),new(7859u,[135u],1),new(7860u,[154u],1),new(7861u,[141u],1),new(7862u,[138u],1)]),
new("relicluminous","Luminous Crystals (Anima)","None",0u,[new(13569u,[397u],1),new(13570u,[401u],1),new(13571u,[402u],1),new(13572u,[398u],1),new(13573u,[400u],1),new(13574u,[399u],1)]),
new("relicmemories","Memories of the Dying (Resistance)","None",0u,[new(31573u,[397u,401u],20),new(31574u,[398u,400u],20),new(31575u,[399u,402u],20)]),
new("reliclawsorder","Haunting and Vexatious Memories (Resistance)","QuestAccepted",69575u,[new(32957u,[612u,620u,621u],18),new(32958u,[613u,614u,622u],18)]),
new("phantomdemiatma","Demiatma (Phantom)","QuestAccepted",70855u,[new(47744u,[1187u],3),new(47745u,[1188u],3),new(47746u,[1189u],3),new(47747u,[1190u],3),new(47748u,[1191u],3),new(47749u,[1192u],3)]),
new("phantompaste","Crystal Paste (Phantom)","QuestAccepted",70991u,[new(50059u,[1187u,1188u,1189u,1190u,1191u,1192u],1200)]),
];
public static readonly FarmingYokai[] Yokai = [
new(200u,15168u,15210u,[148u,135u,141u]),
new(201u,15169u,15216u,[152u,138u,145u]),
new(202u,15170u,15212u,[153u,139u,146u]),
new(203u,15171u,15217u,[154u,180u,134u]),
new(204u,15172u,15213u,[140u,148u,135u]),
new(205u,15173u,15219u,[141u,152u,138u]),
new(206u,15174u,15218u,[145u,153u,139u]),
new(207u,15175u,15220u,[146u,154u,180u]),
new(208u,15176u,15211u,[134u,140u,148u]),
new(209u,15177u,15221u,[135u,141u,152u]),
new(210u,15178u,15214u,[138u,145u,153u]),
new(211u,15179u,15215u,[139u,146u,154u]),
new(212u,15180u,15209u,[180u,134u,140u]),
new(390u,30805u,30809u,[612u,613u,614u,620u,621u,622u]),
new(391u,30804u,30808u,[397u,398u,399u,400u,401u,402u]),
new(392u,30803u,30807u,[397u,398u,399u,400u,401u,402u]),
new(393u,30806u,30810u,[612u,613u,614u,620u,621u,622u]),
];
public static readonly FarmingVendorLocation[] Vendors = [
new("Siulmet",1027385u,813u,701.898f,21.7958f,-45.9079f,false),
new("Zumutt",1027497u,814u,-482.859f,417.19f,-629.042f,false),
new("Halden",1027892u,815u,-541.649f,45.4565f,-217.395f,false),
new("Sul Lad",1027665u,816u,-253.926f,40.324f,466.046f,false),
new("Nacille",1027709u,817u,323.079f,33.7629f,-162.036f,false),
new("Goushs Ooan",1027766u,818u,586.613f,348.98f,-173.632f,false),
new("Gramsol",1027998u,819u,-6.7598f,-7.7f,118.517f,true),
new("Pedronille",1027538u,820u,-32.8222f,84.184f,49.3019f,true),
new("Faezbroes",1037484u,956u,423.562f,166.283f,-423.983f,false),
new("Mahveydah",1037635u,957u,218.646f,4.7637f,658.839f,false),
new("Zawawa",1037724u,958u,-426.858f,22.3626f,430.132f,false),
new("Tradingway",1037793u,959u,19.6384f,-132.952f,-460.746f,false),
new("Aisara",1037909u,961u,146.861f,10.3859f,100.747f,false),
new("N-1499",1038004u,960u,468.98f,437.002f,330.62f,false),
new("Gadfrid",1037055u,962u,78.3673f,5.1423f,-36.7838f,true),
new("Sajareen",1037304u,963u,-4.7563f,0.9002f,-52.8448f,true),
new("Tepli",1048628u,1187u,301.503f,-172.282f,-484.55f,false),
new("Kunuhali",1048778u,1188u,-200.336f,6.3003f,-522.772f,false),
new("Rral Wuruq",1048933u,1189u,-381.561f,23.5356f,-436.932f,false),
new("Mitepe",1049283u,1190u,357.748f,-1.4908f,469.419f,false),
new("Toashana",1049438u,1191u,-258.373f,30.0f,-594.195f,false),
new("Clerk PX-0029",1049528u,1192u,30.3197f,53.2f,802.792f,false),
new("Kajeel Ja",1048383u,1185u,-23.9029f,-10.0f,105.344f,true),
new("Beryl",1049082u,1186u,-198.779f,0.9002f,-4.3314f,true),
];
public static readonly Dictionary<uint,uint> RankAchievements = new() {
[813u]=2343u,
[814u]=2344u,
[815u]=2345u,
[816u]=2346u,
[817u]=2347u,
[818u]=2348u,
[956u]=3022u,
[957u]=3023u,
[958u]=3024u,
[959u]=3025u,
[961u]=3026u,
[960u]=3027u,
[1187u]=3559u,
[1188u]=3560u,
[1189u]=3561u,
[1190u]=3562u,
[1191u]=3563u,
[1192u]=3564u,
};
}
