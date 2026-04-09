using System.Text.Json.Serialization;
using Dalamud.Game;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;

namespace GatherBuddy.AutoGather.Collectables.Data;

public class ScripShopItem
{
	[JsonIgnore]
	[JsonIgnore]
	private Item? _itemCache;

	[JsonIgnore]
	[JsonIgnore]
	private ISharedImmediateTexture? _iconTextureCache;

	[JsonIgnore]
	[JsonIgnore]
	public string Name
	{
		get
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			//IL_0009: Unknown result type (might be due to invalid IL or missing references)
			//IL_000e: Unknown result type (might be due to invalid IL or missing references)
			Item item = Item;
			return ((object)((Item)(ref item)).Name/*cast due to .constrained prefix*/).ToString();
		}
	}

	[JsonPropertyName("ItemId")]
	public uint ItemID { get; set; }

	public int Index { get; set; }

	public uint ItemCost { get; set; }

	public int Page { get; set; }

	public int SubPage { get; set; }

	public ScripType ScripType { get; set; }

	[JsonIgnore]
	[JsonIgnore]
	public Item Item
	{
		get
		{
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			//IL_000b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0047: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			//IL_0038: Unknown result type (might be due to invalid IL or missing references)
			//IL_003a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0045: Unknown result type (might be due to invalid IL or missing references)
			Item valueOrDefault = _itemCache.GetValueOrDefault();
			if (!_itemCache.HasValue)
			{
				valueOrDefault = Dalamud.GameData.GetExcelSheet<Item>((ClientLanguage?)null, (string)null).GetRow(ItemID);
				_itemCache = valueOrDefault;
				return valueOrDefault;
			}
			return valueOrDefault;
		}
	}

	[JsonIgnore]
	[JsonIgnore]
	public uint ItemId => ItemID;

	[JsonIgnore]
	[JsonIgnore]
	public ISharedImmediateTexture IconTexture
	{
		get
		{
			//IL_0011: Unknown result type (might be due to invalid IL or missing references)
			//IL_0016: Unknown result type (might be due to invalid IL or missing references)
			//IL_0029: Unknown result type (might be due to invalid IL or missing references)
			//IL_002e: Unknown result type (might be due to invalid IL or missing references)
			ISharedImmediateTexture? obj = _iconTextureCache;
			if (obj == null)
			{
				ITextureProvider textures = Dalamud.Textures;
				Item item = Item;
				GameIconLookup val = new GameIconLookup((uint)((Item)(ref item)).Icon, false, true, (ClientLanguage?)null);
				obj = (_iconTextureCache = textures.GetFromGameIcon(ref val));
			}
			return obj;
		}
	}
}
