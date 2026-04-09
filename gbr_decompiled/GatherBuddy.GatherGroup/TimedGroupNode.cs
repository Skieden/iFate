using System;
using GatherBuddy.Interfaces;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace GatherBuddy.GatherGroup;

public class TimedGroupNode
{
	internal struct Config
	{
		public string Annotation;

		public uint ItemId;

		public uint PreferLocation;

		public short StartMinute;

		public short EndMinute;

		[JsonConverter(typeof(StringEnumConverter))]
		public ObjectType Type;
	}

	public IGatherable Item;

	public ILocation? PreferLocation;

	public int EorzeaStartMinute;

	public int EorzeaEndMinute;

	public string Annotation = string.Empty;

	public TimedGroupNode(IGatherable item)
	{
		Item = item;
	}

	public bool IsUp(uint eorzeaMinuteOfDay)
	{
		if (EorzeaStartMinute == EorzeaEndMinute)
		{
			return true;
		}
		if (EorzeaStartMinute < EorzeaEndMinute)
		{
			if (eorzeaMinuteOfDay >= EorzeaStartMinute)
			{
				return eorzeaMinuteOfDay < EorzeaEndMinute;
			}
			return false;
		}
		if (eorzeaMinuteOfDay < EorzeaStartMinute)
		{
			return eorzeaMinuteOfDay < EorzeaEndMinute;
		}
		return true;
	}

	public int Length()
	{
		if (EorzeaStartMinute == EorzeaEndMinute)
		{
			return 1440;
		}
		if (EorzeaStartMinute < EorzeaEndMinute)
		{
			return EorzeaEndMinute - EorzeaStartMinute;
		}
		return 1440 - EorzeaStartMinute + EorzeaEndMinute;
	}

	public TimedGroupNode Clone()
	{
		return new TimedGroupNode(Item)
		{
			EorzeaStartMinute = EorzeaStartMinute,
			EorzeaEndMinute = EorzeaEndMinute,
			Annotation = Annotation
		};
	}

	internal Config ToConfig()
	{
		return new Config
		{
			ItemId = Item.ItemId,
			Type = Item.Type,
			PreferLocation = (PreferLocation?.Id ?? 0),
			StartMinute = (short)EorzeaStartMinute,
			EndMinute = (short)EorzeaEndMinute,
			Annotation = Annotation
		};
	}

	internal static bool FromConfig(Config cfg, out TimedGroupNode? timedGroupNode)
	{
		timedGroupNode = null;
		var (gatherable, location) = GatherBuddy.GameData.GetConfig(cfg.Type, cfg.ItemId, cfg.PreferLocation);
		if (gatherable == null || (location == null && cfg.PreferLocation != 0))
		{
			return false;
		}
		timedGroupNode = new TimedGroupNode(gatherable)
		{
			PreferLocation = location,
			EorzeaStartMinute = Math.Clamp((int)cfg.StartMinute, 0, 1439),
			EorzeaEndMinute = Math.Clamp((int)cfg.EndMinute, 0, 1439),
			Annotation = cfg.Annotation
		};
		return true;
	}
}
