using System;
using System.Linq;
using ElliLib.Log;
using GatherBuddy.Classes;
using GatherBuddy.Enums;
using GatherBuddy.Structs;
using GatherBuddy.Time;

namespace GatherBuddy.Plugin;

public static class OceanUptime
{
	public const ushort OceanFishingTerritoryId = 900;

	public const long LoopTimestampEpoch = 748800000L;

	public const long TripDurationMilliseconds = 7200000L;

	public static readonly long LoopDurationMilliseconds = (long)GatherBuddy.GameData.OceanTimeline.Count * 7200000L;

	public static OceanRoute NextOceanRoute(OceanArea area, TimeStamp utcNow)
	{
		long num = ((utcNow.Time - 748800000) % LoopDurationMilliseconds + 7200000 - 1) / 7200000;
		return GatherBuddy.GameData.OceanTimeline[area, (int)num % GatherBuddy.GameData.OceanTimeline.Count];
	}

	public static TimeInterval GetOceanUptime(Fish fish, TimeStamp utcNow)
	{
		if (Dalamud.ClientState.TerritoryType == 900 && fish.CurrentWeather.Length != 0)
		{
			byte currentWeather = GatherBuddy.CurrentWeather.Current;
			if (!Array.Exists(fish.CurrentWeather, (global::GatherBuddy.Structs.Weather weather) => weather.Id == currentWeather))
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(7, 3, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendFormatted(fish.Name.English);
					builder.AppendLiteral(" cw:");
					builder.AppendFormatted(currentWeather);
					builder.AppendLiteral(" w:");
					builder.AppendFormatted(string.Join(", ", fish.CurrentWeather.Select((global::GatherBuddy.Structs.Weather x) => x.Id)));
				}
				log.Error(builder);
				return TimeInterval.Invalid;
			}
		}
		if (fish.OceanTime == OceanTime.Always)
		{
			return TimeInterval.Always;
		}
		long num = (utcNow.Time - 748800000) % LoopDurationMilliseconds;
		long num2 = num / 7200000;
		long num3 = utcNow.Time - num;
		for (long num4 = GatherBuddy.GameData.OceanTimeline.Count + num2; num2 < num4; num2++)
		{
			OceanRoute oceanRoute = GatherBuddy.GameData.OceanTimeline[fish.OceanArea, (int)(num2 % GatherBuddy.GameData.OceanTimeline.Count)];
			foreach (OceanTime item in fish.OceanTime.Enumerate())
			{
				var (normal, spectral) = oceanRoute.GetSpots(item);
				if (!fish.FishingSpots.All((FishingSpot s) => s != normal && s != spectral))
				{
					long num5 = num3 + num2 * 7200000;
					long num6 = num5 + 7200000;
					if (num6 >= (long)utcNow)
					{
						return new TimeInterval(new TimeStamp(num5), new TimeStamp(num6));
					}
				}
			}
		}
		GatherBuddy.Log.Warning("Ocean fish was not found accessible in entire loop.");
		return TimeInterval.Always;
	}
}
