using System;
using Dalamud.Plugin.Services;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.System.Timer;
using FFXIVClientStructs.FFXIV.Common;
using GatherBuddy.Time;

namespace GatherBuddy.SeFunctions;

public class SeTime
{
	public TimeStamp ServerTime { get; private set; }

	public TimeStamp EorzeaTime { get; private set; }

	public long EorzeaTotalMinute { get; private set; }

	public long EorzeaTotalHour { get; private set; }

	public short EorzeaMinuteOfDay { get; private set; }

	public byte EorzeaHourOfDay { get; private set; }

	public byte EorzeaMinuteOfHour { get; private set; }

	public event Action? Updated;

	public event Action? HourChanged;

	public event Action? WeatherChanged;

	private static TimeStamp GetServerTime()
	{
		return new TimeStamp(Framework.GetServerTime() * 1000);
	}

	public SeTime()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Expected O, but got Unknown
		Update(null);
		Dalamud.Framework.Update += new OnUpdateDelegate(Update);
	}

	public void Dispose()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Expected O, but got Unknown
		Dalamud.Framework.Update -= new OnUpdateDelegate(Update);
	}

	private unsafe TimeStamp GetEorzeaTime()
	{
		Framework* ptr = Framework.Instance();
		if (ptr == null)
		{
			return ServerTime.ConvertToEorzea();
		}
		if (Math.Abs(new TimeStamp(((TimePoint)(&((Framework)ptr).UtcTime)).Timestamp * 1000) - ServerTime) >= 5000)
		{
			return ServerTime.ConvertToEorzea();
		}
		return new TimeStamp(((ClientTime)(&((Framework)ptr).ClientTime)).EorzeaTime * 1000);
	}

	private void Update(IFramework _)
	{
		ServerTime = GetServerTime();
		EorzeaTime = GetEorzeaTime();
		long totalMinutes = EorzeaTime.TotalMinutes;
		if (totalMinutes != EorzeaTotalMinute)
		{
			EorzeaTotalMinute = totalMinutes;
			EorzeaMinuteOfDay = (short)(EorzeaTotalMinute % 1440);
			EorzeaMinuteOfHour = (byte)(EorzeaMinuteOfDay % 60);
		}
		long num = EorzeaTotalMinute / 60;
		if (num != EorzeaTotalHour)
		{
			EorzeaTotalHour = num;
			EorzeaHourOfDay = (byte)(EorzeaMinuteOfDay / 60);
			this.HourChanged?.Invoke();
			bool isEnabled;
			if ((EorzeaHourOfDay & 7) == 0)
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(43, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Eorzea Hour and Weather Change triggered. ");
					builder.AppendFormatted((long)ServerTime);
					builder.AppendLiteral(" ");
					builder.AppendFormatted((long)EorzeaTime);
				}
				logger.Verbose(builder);
				this.WeatherChanged?.Invoke();
			}
			else
			{
				Logger log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.VerboseInterpolatedStringHandler builder2 = new Logger.VerboseInterpolatedStringHandler(31, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("Eorzea Hour Change triggered. ");
					builder2.AppendFormatted((long)ServerTime);
					builder2.AppendLiteral(" ");
					builder2.AppendFormatted((long)EorzeaTime);
				}
				logger2.Verbose(builder2);
			}
		}
		this.Updated?.Invoke();
	}
}
