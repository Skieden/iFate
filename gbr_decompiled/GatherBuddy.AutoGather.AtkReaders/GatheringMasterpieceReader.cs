using FFXIVClientStructs.FFXIV.Component.GUI;
using GatherBuddy.Automation;
using GatherBuddy.Classes;

namespace GatherBuddy.AutoGather.AtkReaders;

public class GatheringMasterpieceReader : AtkReader
{
	private uint ItemId => ReadUInt(2).GetValueOrDefault();

	public Gatherable Item => GatherBuddy.GameData.Gatherables[ItemId];

	public unsafe bool HighVisible => ((AtkResNode)((AtkUnitBase)addon).GetNodeById(15u)).IsVisible();

	public unsafe bool MidVisible => ((AtkResNode)((AtkUnitBase)addon).GetNodeById(14u)).IsVisible();

	public unsafe bool LowVisible => ((AtkResNode)((AtkUnitBase)addon).GetNodeById(13u)).IsVisible();

	public int CollectabilityCurrent => (int)ReadUInt(13).GetValueOrDefault();

	public int CollectabilityMax => (int)ReadUInt(14).GetValueOrDefault();

	public int IntegrityCurrent => (int)ReadUInt(62).GetValueOrDefault();

	public int IntegrityMax => (int)ReadUInt(63).GetValueOrDefault();

	public int ScourGain => (int)ReadUInt(48).GetValueOrDefault();

	public int BrazenGainMin => (int)ReadUInt(49).GetValueOrDefault();

	public int BrazenGainMax => (int)ReadUInt(50).GetValueOrDefault();

	public int MeticulousGain => (int)ReadUInt(51).GetValueOrDefault();

	public int LowThreshold => (int)ReadUInt(65).GetValueOrDefault();

	public int MidThreshold => (int)ReadUInt(66).GetValueOrDefault();

	public int HighThreshold => (int)ReadUInt(67).GetValueOrDefault();

	public bool IsValid => !base.IsNull;

	public unsafe GatheringMasterpieceReader(AtkUnitBase* addon)
		: base(addon)
	{
	}
}
