using System;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using Lumina.Excel.Sheets;

namespace GatherBuddy.AutoGather.Extensions;

public static class GatherableExtensions
{
	private static readonly ImmutableArray<InventoryType> _inventoryTypes;

	private static readonly uint[] _inventoryTypesArray;

	public unsafe static int GetInventoryCount(this IGatherable gatherable)
	{
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		InventoryManager* ptr = InventoryManager.Instance();
		int num = ((InventoryManager)ptr).GetInventoryItemCount(gatherable.ItemId, false, false, false, (short)0);
		Item itemData = gatherable.ItemData;
		if (((Item)(ref itemData)).IsCollectable)
		{
			num += ((InventoryManager)ptr).GetInventoryItemCount(gatherable.ItemId, false, false, false, (short)1);
		}
		return num;
	}

	public static int GetTotalCount(this IGatherable gatherable)
	{
		if (GatherBuddy.Config.AutoGatherConfig.CheckRetainers && AllaganTools.Enabled)
		{
			return (int)AllaganTools.ItemCountOwned(gatherable.ItemId, arg2: true, _inventoryTypesArray);
		}
		return gatherable.GetInventoryCount();
	}

	static GatherableExtensions()
	{
		InventoryType[] array = new InventoryType[13];
		RuntimeHelpers.InitializeArray(array, (RuntimeFieldHandle)/*OpCode not supported: LdMemberToken*/);
		_inventoryTypes = ImmutableCollectionsMarshal.AsImmutableArray((InventoryType[]?)(object)array);
		_inventoryTypesArray = _inventoryTypes.Cast<uint>().ToArray();
	}
}
