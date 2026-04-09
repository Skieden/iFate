using System.Numerics;
using System.Text.Json.Serialization;

namespace GatherBuddy.AutoGather.Collectables.Data;

public class CollectableShop
{
	private Vector3? _scripShopLocation;

	public string Name { get; set; } = string.Empty;

	public Vector3 Location { get; set; }

	public uint AetheryteId { get; set; }

	public uint TerritoryId { get; set; }

	public uint NpcId { get; set; }

	public uint ScripShopNpcId { get; set; }

	public bool Disabled { get; set; }

	public bool IsLifestreamRequired { get; set; }

	public string LifestreamCommand { get; set; } = "";

	[JsonPropertyName("ScripShopLocation")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public Vector3 ScripShopLocation
	{
		get
		{
			return _scripShopLocation ?? Location;
		}
		set
		{
			_scripShopLocation = value;
		}
	}
}
