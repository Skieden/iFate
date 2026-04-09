using Dalamud.Utility.Signatures;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.WKS;
using GatherBuddy.Classes;
using Lumina.Excel.Sheets;

namespace GatherBuddy.SeFunctions;

public sealed class CurrentBait : SeAddressBase
{
	private delegate byte ExecuteCommandDelegate(int id, int unk1, uint baitId, int unk2, int unk3);

	public enum ChangeBaitReturn
	{
		Success,
		AlreadyEquipped,
		NotInInventory,
		InvalidBait,
		UnknownError
	}

	[Signature("E8 ?? ?? ?? ?? 41 C6 04 24")]
	private readonly ExecuteCommandDelegate _executeCommand;

	public unsafe uint Current
	{
		get
		{
			//IL_0020: Unknown result type (might be due to invalid IL or missing references)
			//IL_0025: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_002d: Unknown result type (might be due to invalid IL or missing references)
			ushort territoryType = Dalamud.ClientState.TerritoryType;
			if (GatherBuddy.GameData.Territories.TryGetValue(territoryType, out Territory value))
			{
				TerritoryType data = value.Data;
				if (((TerritoryType)(ref data)).TerritoryIntendedUse.RowId == 60)
				{
					WKSManager* ptr = WKSManager.Instance();
					if (ptr != null)
					{
						return ((WKSManager)ptr).FishingBait;
					}
				}
			}
			return *(uint*)Address;
		}
	}

	public CurrentBait(ISigScannerWrapper sigScanner)
		: base(sigScanner, "8B 0D ?? ?? ?? ?? 3B D9 75")
	{
		Dalamud.Interop.InitializeFromAttributes((object)this);
	}

	public unsafe static int HasItem(uint itemId)
	{
		return ((InventoryManager)InventoryManager.Instance()).GetInventoryItemCount(itemId, false, true, true, (short)0);
	}

	public ChangeBaitReturn ChangeBait(uint baitId)
	{
		if (baitId == Current)
		{
			return ChangeBaitReturn.AlreadyEquipped;
		}
		if (baitId == 0 || !GatherBuddy.GameData.Bait.ContainsKey(baitId))
		{
			return ChangeBaitReturn.InvalidBait;
		}
		if (HasItem(baitId) <= 0)
		{
			return ChangeBaitReturn.NotInInventory;
		}
		if (_executeCommand(701, 4, baitId, 0, 0) != 1)
		{
			return ChangeBaitReturn.UnknownError;
		}
		return ChangeBaitReturn.Success;
	}
}
