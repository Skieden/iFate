using FFXIVClientStructs.FFXIV.Client.Game;

namespace GatherBuddy.SeFunctions;

public static class HousingManager
{
	public unsafe static bool IsInHousing()
	{
		HousingManager* ptr = HousingManager.Instance();
		if (ptr == null)
		{
			return false;
		}
		if (((HousingManager)ptr).CurrentTerritory == null)
		{
			return false;
		}
		return true;
	}
}
