using Dalamud.Game.Text.SeStringHandling;
using GatherBuddy.Automation;

namespace GatherBuddy.AutoGather.AtkReaders;

public class ItemSlotReader : AtkReader
{
	public uint ItemId => ReadUInt(1).GetValueOrDefault();

	private uint FlagsRaw => ReadUInt(5).GetValueOrDefault();

	public bool HasBonus => (FlagsRaw & 4) != 0;

	public bool RequiresPerception => (FlagsRaw & 1) != 0;

	private SeString RequiresPerceptionText => ReadSeString(6);

	private uint BuffsValuesRaw => ReadUInt(7).GetValueOrDefault();

	public sbyte Yield => (sbyte)(BuffsValuesRaw & 0xFF);

	public sbyte BoonChance => (sbyte)((BuffsValuesRaw >> 8) & 0xFF);

	public bool HasGivingLandBuff => ReadBool(9) == true;

	private uint CollectableRaw => ReadUInt(10).GetValueOrDefault();

	public bool IsCollectable => CollectableRaw == 2;

	public ItemSlotReader(nint addon, int beginOffset = 0)
		: base(addon, beginOffset)
	{
	}
}
