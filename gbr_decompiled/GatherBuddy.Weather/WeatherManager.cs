using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game;
using ElliLib.Log;
using GatherBuddy.Classes;
using GatherBuddy.Structs;
using GatherBuddy.Time;
using Lumina.Excel.Sheets;

namespace GatherBuddy.Weather;

public class WeatherManager
{
	public Dictionary<uint, WeatherTimeline> Forecast { get; }

	public List<WeatherTimeline> UniqueZones { get; } = new List<WeatherTimeline>();

	private static TimeStamp GetRootTime(TimeStamp timestamp)
	{
		return timestamp.SyncToEorzeaWeather();
	}

	private static byte CalculateTarget(TimeStamp timestamp)
	{
		long totalSeconds = timestamp.TotalSeconds;
		long num = totalSeconds / 175;
		uint num2 = (uint)(num + 8 - num % 8) % 24;
		uint num3 = (uint)((int)(totalSeconds / 4200) * 100) + num2;
		num3 = (num3 << 11) ^ num3;
		num3 = (num3 >> 8) ^ num3;
		num3 %= 100;
		return (byte)num3;
	}

	private static global::GatherBuddy.Structs.Weather GetWeather(byte target, Territory territory)
	{
		(global::GatherBuddy.Structs.Weather, byte)[] rates = territory.WeatherRates.Rates;
		for (int i = 0; i < rates.Length; i++)
		{
			(global::GatherBuddy.Structs.Weather, byte) tuple = rates[i];
			var (result, _) = tuple;
			if (tuple.Item2 > target)
			{
				return result;
			}
		}
		return territory.WeatherRates.Rates[^1].Weather;
	}

	public static WeatherListing[] GetForecast(Territory territory, uint amount, TimeStamp timestamp)
	{
		if (amount == 0)
		{
			return Array.Empty<WeatherListing>();
		}
		if (territory.WeatherRates.Rates.Length == 0)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(65, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Trying to get forecast for territory ");
				builder.AppendFormatted(territory.Id);
				builder.AppendLiteral(" which has no weather rates.");
			}
			log.Error(builder);
			return Array.Empty<WeatherListing>();
		}
		WeatherListing[] array = new WeatherListing[amount];
		TimeStamp rootTime = GetRootTime(timestamp);
		for (int i = 0; i < amount; i++)
		{
			global::GatherBuddy.Structs.Weather weather = GetWeather(CalculateTarget(rootTime), territory);
			array[i] = new WeatherListing(weather, rootTime);
			rootTime += 1400000L;
		}
		return array;
	}

	public static WeatherListing[] GetForecast(Territory territory, uint amount)
	{
		return GetForecast(territory, amount, GatherBuddy.Time.ServerTime);
	}

	public static WeatherListing GetForecast(Territory territory, TimeStamp timestamp)
	{
		return GetForecast(territory, 1u, timestamp)[0];
	}

	public static WeatherListing[] GetForecastOffset(Territory territory, uint amount, long millisecondOffset)
	{
		return GetForecast(territory, amount, GatherBuddy.Time.ServerTime.AddMilliseconds(millisecondOffset));
	}

	public WeatherManager(GameData data)
	{
		Forecast = data.WeatherTerritories.ToDictionary((Territory t) => t.Id, (Territory t) => new WeatherTimeline(t));
		foreach (WeatherTimeline item in Forecast.Values.Where((WeatherTimeline t) => UniqueZones.All((WeatherTimeline l) => l.Territory.Name != t.Territory.Name)))
		{
			UniqueZones.Add(item);
		}
	}

	private WeatherTimeline FindOrCreateForecast(Territory territory, uint increment)
	{
		if (Forecast.TryGetValue(territory.Id, out WeatherTimeline value))
		{
			return value;
		}
		WeatherTimeline weatherTimeline = new WeatherTimeline(territory, increment);
		Forecast[territory.Id] = weatherTimeline;
		return weatherTimeline;
	}

	public WeatherTimeline RequestForecast(Territory territory, uint amount)
	{
		return FindOrCreateForecast(territory, amount).Update(amount);
	}

	public (global::GatherBuddy.Structs.Weather Last, global::GatherBuddy.Structs.Weather Current, global::GatherBuddy.Structs.Weather Next) FindLastCurrentNextWeather(uint territoryId)
	{
		if (Forecast.TryGetValue(territoryId, out WeatherTimeline value))
		{
			value.Update(3u);
			return (Last: value.LastWeather.Weather, Current: value.CurrentWeather.Weather, Next: value.List[2].Weather);
		}
		Territory territory = GatherBuddy.GameData.FindOrAddTerritory(Dalamud.GameData.GetExcelSheet<TerritoryType>((ClientLanguage?)null, (string)null).GetRowOrDefault(territoryId));
		if (territory == null || territory.WeatherRates.Rates.Length != 1 || territory.WeatherRates.Rates[0].CumulativeRate != 100)
		{
			return (Last: global::GatherBuddy.Structs.Weather.Invalid, Current: global::GatherBuddy.Structs.Weather.Invalid, Next: global::GatherBuddy.Structs.Weather.Invalid);
		}
		return (Last: territory.WeatherRates.Rates[0].Weather, Current: territory.WeatherRates.Rates[0].Weather, Next: territory.WeatherRates.Rates[0].Weather);
	}

	public WeatherListing RequestForecast(Territory territory, IList<global::GatherBuddy.Structs.Weather> weather, TimeStamp now, uint increment = 32u)
	{
		return RequestForecast(territory, weather, Array.Empty<global::GatherBuddy.Structs.Weather>(), RepeatingInterval.Always, now, increment);
	}

	public WeatherListing RequestForecast(Territory territory, IList<global::GatherBuddy.Structs.Weather> weather, RepeatingInterval eorzeanHours, TimeStamp now, uint increment = 32u)
	{
		return RequestForecast(territory, weather, Array.Empty<global::GatherBuddy.Structs.Weather>(), eorzeanHours, now, increment);
	}

	public WeatherListing RequestForecast(Territory territory, IList<global::GatherBuddy.Structs.Weather> weather, IList<global::GatherBuddy.Structs.Weather> previousWeather, RepeatingInterval eorzeanHours, TimeStamp now, uint increment = 32u)
	{
		return FindOrCreateForecast(territory, increment).Find(weather, previousWeather, eorzeanHours, now, increment);
	}

	public TimeStamp ExtendedDuration(Territory territory, IList<global::GatherBuddy.Structs.Weather> weather, IList<global::GatherBuddy.Structs.Weather> previousWeather, WeatherListing listing, uint increment = 32u)
	{
		bool flag = weather.Any();
		bool flag2 = previousWeather.Any();
		if (!flag && !flag2)
		{
			return TimeStamp.MaxValue;
		}
		TimeStamp end = listing.End;
		if (flag2 && previousWeather.All((global::GatherBuddy.Structs.Weather w) => w.Id != listing.Weather.Id))
		{
			return end;
		}
		WeatherTimeline weatherTimeline = FindOrCreateForecast(territory, increment);
		weatherTimeline.TrimFront();
		int num = weatherTimeline.FindIndex(listing);
		if (num < 0)
		{
			return end;
		}
		for (int num2 = 0; num2 < 24; num2++)
		{
			if (flag2 && previousWeather.All((global::GatherBuddy.Structs.Weather w) => w.Id != listing.Weather.Id))
			{
				return end;
			}
			if (num == weatherTimeline.List.Count - 1)
			{
				weatherTimeline.Append(increment);
			}
			listing = weatherTimeline.List[++num];
			if (flag && weather.All((global::GatherBuddy.Structs.Weather w) => w.Id != listing.Weather.Id))
			{
				return end;
			}
			end += 1400000L;
		}
		return end;
	}
}
