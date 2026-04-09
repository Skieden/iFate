using System.Collections.Generic;
using System.Numerics;
using GatherBuddy.AutoGather.Collectables.Data;

namespace GatherBuddy.AutoGather.Collectables;

public static class CollectableNpcLocations
{
	public static List<CollectableShop> CollectableShops = new List<CollectableShop>
	{
		new CollectableShop
		{
			Name = "Solution Nine",
			Location = new Vector3(-162.17f, 0.9219f, -30.458f),
			ScripShopLocation = new Vector3(-161.84605f, 0.921f, -42.06536f),
			AetheryteId = 186u,
			TerritoryId = 1186u,
			NpcId = 1027542u,
			ScripShopNpcId = 1027541u,
			IsLifestreamRequired = true,
			LifestreamCommand = "Nexus Arcade"
		},
		new CollectableShop
		{
			Name = "Eulmore",
			Location = new Vector3(16.94f, 82.05f, -19.177f),
			AetheryteId = 134u,
			TerritoryId = 820u,
			NpcId = 1027542u,
			ScripShopNpcId = 1027541u
		},
		new CollectableShop
		{
			Name = "Old Gridania",
			Location = new Vector3(143.62454f, 13.74769f, -105.33799f),
			AetheryteId = 2u,
			TerritoryId = 133u,
			NpcId = 1027542u,
			ScripShopNpcId = 1027541u,
			IsLifestreamRequired = true,
			LifestreamCommand = "Leatherworkers"
		}
	};

	public static CollectableShop GetDefaultShop()
	{
		return new CollectableShop
		{
			Name = "Eulmore",
			Location = new Vector3(16.94f, 82.05f, -19.177f),
			AetheryteId = 134u,
			TerritoryId = 820u,
			NpcId = 1027542u,
			ScripShopNpcId = 1027541u
		};
	}
}
