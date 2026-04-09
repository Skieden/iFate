using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ElliLib.Log;
using GatherBuddy.Classes;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.Structs;
using Newtonsoft.Json;

namespace GatherBuddy.CustomInfo;

public class LocationManager
{
	public readonly List<ILocation> AllLocations = GatherBuddy.GameData.GatheringNodes.Values.Cast<ILocation>().Concat(GatherBuddy.GameData.FishingSpots.Values).ToList();

	public const string FileName = "custom_locations.json";

	public IEnumerable<LocationData> CustomLocations => from l in AllLocations.Where(HasCustomization)
		select new LocationData(l);

	private static bool HasCustomization(ILocation loc)
	{
		if (loc.ClosestAetheryte == loc.DefaultAetheryte && loc.IntegralXCoord == loc.DefaultXCoord && loc.IntegralYCoord == loc.DefaultYCoord && !loc.Markers.AnySet)
		{
			return loc.Radius != loc.DefaultRadius;
		}
		return true;
	}

	private string CustomLocationData()
	{
		return JsonConvert.SerializeObject((object)CustomLocations);
	}

	public void SetMarkers(ILocation loc, in WaymarkSet markers)
	{
		if (loc.SetMarkers(markers))
		{
			Save();
		}
	}

	public void SetXCoord(ILocation loc, int newCoord)
	{
		if (loc.SetXCoord(newCoord))
		{
			Save();
		}
	}

	public void SetYCoord(ILocation loc, int newCoord)
	{
		if (loc.SetYCoord(newCoord))
		{
			Save();
		}
	}

	public void SetAetheryte(ILocation loc, Aetheryte? newAetheryte)
	{
		if (loc.SetAetheryte(newAetheryte))
		{
			Save();
		}
	}

	public void SetRadius(ILocation loc, ushort newRadius)
	{
		if (loc.SetRadius(newRadius))
		{
			Save();
		}
	}

	public void Save()
	{
		FileInfo fileInfo = Functions.ObtainSaveFile("custom_locations.json");
		if (fileInfo == null)
		{
			return;
		}
		try
		{
			string contents = CustomLocationData();
			File.WriteAllText(fileInfo.FullName, contents);
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(43, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Could not write custom locations to file ");
				builder.AppendFormatted(fileInfo.FullName);
				builder.AppendLiteral(":\n");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
		}
	}

	public static LocationManager Load()
	{
		FileInfo fileInfo = Functions.ObtainSaveFile("custom_locations.json");
		LocationManager locationManager = new LocationManager();
		if (fileInfo == null || !fileInfo.Exists)
		{
			locationManager.Save();
			return locationManager;
		}
		bool isEnabled;
		try
		{
			bool flag = false;
			LocationData[] array = JsonConvert.DeserializeObject<LocationData[]>(File.ReadAllText(fileInfo.FullName));
			for (int i = 0; i < array.Length; i++)
			{
				LocationData locationData = array[i];
				ILocation location = locationData.Type switch
				{
					ObjectType.Gatherable => GatherBuddy.GameData.GatheringNodes.GetValueOrDefault(locationData.Id), 
					ObjectType.Fish => GatherBuddy.GameData.FishingSpots.GetValueOrDefault(locationData.Id), 
					_ => null, 
				};
				if (location == null)
				{
					Logger log = GatherBuddy.Log;
					Logger logger = log;
					Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(43, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder.AppendLiteral("Invalid custom location ");
						builder.AppendFormatted(locationData.Id);
						builder.AppendLiteral(" of type ");
						builder.AppendFormatted(locationData.Type);
						builder.AppendLiteral(", skipped.");
					}
					logger.Error(builder);
					flag = true;
					continue;
				}
				Aetheryte value = null;
				if (locationData.AetheryteId != -1 && !GatherBuddy.GameData.Aetherytes.TryGetValue((uint)locationData.AetheryteId, out value))
				{
					Logger log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(46, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("Invalid aetheryte id ");
						builder2.AppendFormatted(locationData.AetheryteId);
						builder2.AppendLiteral(" in custom location for ");
						builder2.AppendFormatted(location.Name);
						builder2.AppendLiteral(".");
					}
					logger2.Error(builder2);
					flag = true;
				}
				else
				{
					flag |= !location.SetAetheryte(value);
					flag |= !location.SetXCoord(locationData.XCoord);
					flag |= !location.SetYCoord(locationData.YCoord);
					flag |= !location.SetMarkers(locationData.Markers);
					flag |= !location.SetRadius(locationData.Radius);
				}
			}
			if (flag)
			{
				locationManager.Save();
			}
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			Logger logger3 = log;
			Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(28, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder3.AppendLiteral("Error loading custom infos:\n");
				builder3.AppendFormatted(t);
			}
			logger3.Error(builder3);
		}
		return locationManager;
	}
}
