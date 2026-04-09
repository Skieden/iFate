using System.Runtime.CompilerServices;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using GatherBuddy.Classes;
using GatherBuddy.Plugin;

namespace GatherBuddy.SeFunctions;

public static class Teleporter
{
	public unsafe static bool IsAttuned(uint aetheryte)
	{
		Telepo* ptr = Telepo.Instance();
		if (ptr == null)
		{
			GatherBuddy.Log.Error("Could not check attunement: Telepo is missing.");
			return false;
		}
		if (!Dalamud.PlayerState.IsLoaded)
		{
			return true;
		}
		((Telepo)ptr).UpdateAetheryteList();
		TeleportInfo* last = ((Telepo)ptr).TeleportList.Last;
		for (TeleportInfo* ptr2 = ((Telepo)ptr).TeleportList.First; ptr2 != last; ptr2 = (TeleportInfo*)((byte*)ptr2 + Unsafe.SizeOf<TeleportInfo>()))
		{
			if (((TeleportInfo)ptr2).AetheryteId == aetheryte)
			{
				return true;
			}
		}
		return false;
	}

	public unsafe static bool Teleport(uint aetheryte)
	{
		if (IsAttuned(aetheryte))
		{
			((Telepo)Telepo.Instance()).Teleport(aetheryte, (byte)0);
			return true;
		}
		Communicator.PrintError("Could not teleport to ", GatherBuddy.GameData.Aetherytes.TryGetValue(aetheryte, out Aetheryte value) ? value.Name : "Unknown Aetheryte", GatherBuddy.Config.SeColorNames, " not attuned.");
		return false;
	}

	public unsafe static void TeleportUnchecked(uint aetheryte)
	{
		((Telepo)Telepo.Instance()).Teleport(aetheryte, (byte)0);
	}
}
