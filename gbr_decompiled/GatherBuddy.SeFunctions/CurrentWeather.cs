using System;
using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.AutoGather.Helpers;

namespace GatherBuddy.SeFunctions;

public sealed class CurrentWeather : SeAddressBase
{
	public unsafe byte Current
	{
		get
		{
			try
			{
				if (Diadem.IsInside)
				{
					WeatherManager* ptr = WeatherManager.Instance();
					if (ptr != null)
					{
						return ((WeatherManager)ptr).GetCurrentWeather();
					}
				}
				if (Address == IntPtr.Zero)
				{
					return 0;
				}
				return *(byte*)Address;
			}
			catch
			{
				return 0;
			}
		}
	}

	public CurrentWeather(ISigScannerWrapper sigScanner)
		: base(sigScanner, "48 8B 05 ?? ?? ?? ?? 0F B6 12", 8)
	{
	}
}
