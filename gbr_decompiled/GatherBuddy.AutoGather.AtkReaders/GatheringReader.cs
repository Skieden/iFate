using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GatherBuddy.Automation;

namespace GatherBuddy.AutoGather.AtkReaders;

public class GatheringReader : AtkReader
{
	public readonly ImmutableArray<ItemSlot> ItemSlots;

	private uint GatherChancesRaw1 => ReadUInt(1).GetValueOrDefault();

	private uint GatherChancesRaw2 => ReadUInt(2).GetValueOrDefault();

	private uint GatherChances
	{
		get
		{
			if (GatherChancesRaw1 == 0 || GatherChancesRaw1 == uint.MaxValue)
			{
				return BinaryPrimitives.ReverseEndianness(GatherChancesRaw2);
			}
			return BinaryPrimitives.ReverseEndianness(GatherChancesRaw1);
		}
	}

	private uint ItemLevelRaw1 => ReadUInt(3).GetValueOrDefault();

	private uint ItemLevelRaw2 => ReadUInt(4).GetValueOrDefault();

	private uint ItemLevel
	{
		get
		{
			if (ItemLevelRaw1 == 0 || ItemLevelRaw1 == uint.MaxValue)
			{
				return BinaryPrimitives.ReverseEndianness(ItemLevelRaw2);
			}
			return BinaryPrimitives.ReverseEndianness(ItemLevelRaw1);
		}
	}

	private IEnumerable<ItemSlotReader> ItemSlotReaders => Loop<ItemSlotReader>(5, 11, 8);

	private uint ItemSlotFlags => ReadUInt(98).GetValueOrDefault();

	public bool QuickGatheringAllowed => ReadBool(105) == true;

	public bool QuickGatheringEnabled => ReadBool(106) == true;

	public bool QuickGatheringInProgress => ReadBool(107) == true;

	private uint LastSelectedSlot => ReadUInt(108).GetValueOrDefault();

	public int IntegrityRemaining => (int)ReadUInt(109).GetValueOrDefault();

	public int IntegrityMax => (int)ReadUInt(110).GetValueOrDefault();

	public bool Touched => IntegrityRemaining != IntegrityMax;

	public bool HasUnhidden => ItemSlots.Any((ItemSlot i) => !i.IsEmpty && i.IsHidden);

	public unsafe GatheringReader(AtkUnitBase* addon)
		: base(addon)
	{
		ItemSlots = ImmutableCollectionsMarshal.AsImmutableArray(ItemSlotReaders.Select((ItemSlotReader slot, int i) => new ItemSlot(i, slot, ItemSlotFlags, GatherChances, ItemLevel)).ToArray());
	}
}
