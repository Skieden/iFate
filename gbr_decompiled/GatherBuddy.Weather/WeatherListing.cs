using GatherBuddy.Structs;
using GatherBuddy.Time;

namespace GatherBuddy.Weather;

public readonly struct WeatherListing
{
	public global::GatherBuddy.Structs.Weather Weather { get; }

	public TimeStamp Timestamp { get; }

	public TimeStamp End => Timestamp + 1400000L;

	public TimeInterval Uptime => new TimeInterval
	{
		Start = Timestamp,
		End = End
	};

	public WeatherListing(global::GatherBuddy.Structs.Weather weather, TimeStamp timeStamp)
	{
		Weather = weather;
		Timestamp = timeStamp;
	}

	public static WeatherListing RoundedListing(global::GatherBuddy.Structs.Weather weather, TimeStamp inexactTimestamp)
	{
		return new WeatherListing(weather, inexactTimestamp.SyncToEorzeaWeather());
	}

	public long Offset(TimeStamp timeStamp)
	{
		return timeStamp - Timestamp;
	}
}
