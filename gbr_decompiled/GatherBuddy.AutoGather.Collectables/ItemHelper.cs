using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Dalamud.Game;
using Dalamud.Game.Inventory;
using Lumina.Excel.Sheets;

namespace GatherBuddy.AutoGather.Collectables;

public static class ItemHelper
{
	public static List<GameInventoryItem> GetCurrentInventoryItems()
	{
		ReadOnlySpan<GameInventoryType> readOnlySpan = RuntimeHelpers.CreateSpan<GameInventoryType>((RuntimeFieldHandle)/*OpCode not supported: LdMemberToken*/);
		List<GameInventoryItem> list = new List<GameInventoryItem>(140);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			list.AddRange(Dalamud.GameInventory.GetInventoryItems(readOnlySpan[i]));
		}
		return list;
	}

	public static List<Item> GetLuminaItemsFromInventory()
	{
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Unknown result type (might be due to invalid IL or missing references)
		List<Item> list = new List<Item>();
		foreach (GameInventoryItem currentInventoryItem in GetCurrentInventoryItems())
		{
			GameInventoryItem invItem = currentInventoryItem;
			Item item = ((IEnumerable<Item>)Dalamud.GameData.GetExcelSheet<Item>((ClientLanguage?)null, (string)null)).FirstOrDefault((Func<Item, bool>)((Item i) => ((Item)(ref i)).RowId == ((GameInventoryItem)(ref invItem)).BaseItemId));
			if (((Item)(ref item)).RowId != 0)
			{
				list.Add(item);
			}
		}
		return list;
	}
}
