using System;
using System.Collections.Generic;
using System.Linq;
using GatherBuddy.Classes;
using GatherBuddy.Structs;
using GatherBuddy.Time;

namespace GatherBuddy.Weather;

public class WeatherTimeline : IComparable<WeatherTimeline>
{
	public const int MillisecondsPerWeather = 1400000;

	public Territory Territory { get; }

	public List<WeatherListing> List { get; }

	public WeatherListing CurrentWeather => Get(1u);

	public WeatherListing LastWeather => Get(0u);

	private WeatherListing Get(uint idx)
	{
		TrimFront();
		if (List.Count <= idx)
		{
			Append((uint)(idx + 1 - List.Count));
		}
		return List[(int)idx];
	}

	public void TrimFront()
	{
		TimeStamp now = GatherBuddy.Time.ServerTime;
		int num = List.FindIndex((WeatherListing w) => w.Offset(now) < 2800000);
		if (num > 0)
		{
			List.RemoveRange(0, num);
		}
	}

	private IEnumerable<WeatherListing> RequestData(uint amount, long millisecondOffset)
	{
		return WeatherManager.GetForecastOffset(Territory, amount, millisecondOffset);
	}

	public void Append(uint amount)
	{
		long millisecondOffset = ((List.Count > 0) ? (1400000 - List.Last().Offset(GatherBuddy.Time.ServerTime)) : (-1400000));
		List.AddRange(RequestData(amount, millisecondOffset));
	}

	public WeatherTimeline Update(uint amount)
	{
		TrimFront();
		if (List.Count < amount)
		{
			Append((uint)(amount - List.Count));
		}
		return this;
	}

	public WeatherTimeline(Territory territory, uint cache = 32u)
	{
		Territory = territory;
		List = RequestData(cache, -1400000L).ToList();
	}

	public int CompareTo(WeatherTimeline? other)
	{
		return Territory.Id.CompareTo(other?.Territory.Id ?? 0);
	}

	public WeatherListing Find(IList<global::GatherBuddy.Structs.Weather> weather, IList<global::GatherBuddy.Structs.Weather> previousWeather, RepeatingInterval eorzeanHours, TimeStamp now, uint increment = 32u)
	{
		TrimFront();
		bool flag = false;
		int i = 1;
		TimeStamp timeStamp = now.AddDays(100L);
		do
		{
			for (i--; i < List.Count; i++)
			{
				if (flag)
				{
					WeatherListing result = List[i];
					if (weather.Count == 0 || weather.Contains(result.Weather))
					{
						TimeInterval timeInterval = result.Uptime.FirstOverlap(eorzeanHours);
						if (timeInterval.Duration > 0 && timeInterval.End > now)
						{
							return result;
						}
					}
				}
				flag = previousWeather.Count == 0 || previousWeather.Contains(List[i].Weather);
			}
			Append(increment);
		}
		while (!(List.Last().Timestamp >= timeStamp));
		return new WeatherListing(global::GatherBuddy.Structs.Weather.Invalid, TimeStamp.Epoch);
	}

	public int FindIndex(WeatherListing listing)
	{
		return List.FindIndex((WeatherListing w) => w.Timestamp == listing.Timestamp);
	}
}
