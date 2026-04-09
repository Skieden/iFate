using System;
using System.Runtime.CompilerServices;
using GatherBuddy.Automation;
using GatherBuddy.Classes;

namespace GatherBuddy.AutoGather.AtkReaders;

public class ItemSlot(int index, ItemSlotReader reader, uint itemSlotFlags, uint gatherChances, uint itemLevels)
{
	[CompilerGenerated]
	private Gatherable _003CItem_003Ek__BackingField;

	private const uint RareFlagMask = 65536u;

	public bool HasBonus => reader.HasBonus;

	public bool RequiresPerception => reader.RequiresPerception;

	public bool HasGivingLandBuff => reader.HasGivingLandBuff;

	public bool IsCollectable => reader.IsCollectable;

	public sbyte Yield => reader.Yield;

	public sbyte BoonChance => reader.BoonChance;

	public bool IsEmpty => reader.ItemId == 0;

	public Gatherable Item
	{
		get
		{
			Gatherable gatherable = _003CItem_003Ek__BackingField;
			if (gatherable == null)
			{
				if (IsEmpty)
				{
					throw new IndexOutOfRangeException("Item slot is empty.");
				}
				gatherable = (_003CItem_003Ek__BackingField = GatherBuddy.GameData.Gatherables[reader.ItemId]);
			}
			return gatherable;
		}
	}

	public int GatherChance => (sbyte)((gatherChances >> index * 8) & 0xFF);

	public int ItemLevel => (sbyte)((itemLevels >> index * 8) & 0xFF);

	public bool IsRare
	{
		get
		{
			uint num = (uint)(65536 << index);
			return (itemSlotFlags & num) != 0;
		}
	}

	public bool IsHidden => (itemSlotFlags & (uint)(1 << index)) != 0;

	public unsafe void Gather()
	{
		if (GenericHelpers.TryGetAddonByName("Gathering", out var addon))
		{
			Callback.Fire(addon, true, index, 0);
		}
	}
}
