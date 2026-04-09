using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.AutoGather.Helpers;

namespace GatherBuddy.SeFunctions;

public sealed class EnhancedCurrentWeather
{
	public unsafe static byte GetCurrentWeatherId()
	{
		WeatherManager* ptr = WeatherManager.Instance();
		if (ptr == null)
		{
			return 0;
		}
		ushort territoryType = Dalamud.ClientState.TerritoryType;
		if (territoryType != 0 && ((WeatherManager)ptr).HasIndividualWeather(territoryType))
		{
			return ((WeatherManager)ptr).GetIndividualWeather(territoryType);
		}
		return ((WeatherManager)ptr).GetCurrentWeather();
	}

	public unsafe static byte GetCurrentWeatherWithDebug()
	{
		WeatherManager* ptr = WeatherManager.Instance();
		if (ptr == null)
		{
			return 0;
		}
		ushort territoryType = Dalamud.ClientState.TerritoryType;
		bool isInside = Diadem.IsInside;
		byte currentWeather = ((WeatherManager)ptr).GetCurrentWeather();
		if (territoryType != 0 && ((WeatherManager)ptr).HasIndividualWeather(territoryType))
		{
			byte individualWeather = ((WeatherManager)ptr).GetIndividualWeather(territoryType);
			if (isInside)
			{
				return individualWeather;
			}
		}
		return currentWeather;
	}
}
