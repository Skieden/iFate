using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game;
using ElliLib.Log;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Enums;
using GatherBuddy.Interfaces;
using GatherBuddy.SeFunctions;
using GatherBuddy.Time;
using GatherBuddy.Utility;
using GatherBuddy.Weather;
using Lumina.Excel.Sheets;

namespace GatherBuddy.Plugin;

public class UptimeManager : IDisposable
{
	public readonly IGatherable[] TimedGatherables;

	private readonly (ILocation Location, TimeInterval Interval)[] _bestUptime;

	private readonly (ILocation Location, uint Reset)[] _bestLocation;

	private uint _lastReset = 1u;

	private ushort _currentTerritory;

	private ushort _aetherStreamX;

	private ushort _aetherStreamY;

	private ushort _aetherPlane;

	public event Action<IGatherable>? UptimeChange;

	public UptimeManager(GameData gameData)
	{
		TimedGatherables = new IGatherable[gameData.TimedGatherables];
		foreach (Gatherable item in gameData.Gatherables.Values.Where((Gatherable g) => g.InternalLocationId > 0))
		{
			TimedGatherables[item.InternalLocationId - 1] = item;
		}
		foreach (Fish item2 in gameData.Fishes.Values.Where((Fish g) => g.InternalLocationId > 0))
		{
			TimedGatherables[item2.InternalLocationId - 1] = item2;
		}
		_bestUptime = new(ILocation, TimeInterval)[gameData.TimedGatherables + 1];
		for (int num = 0; num < _bestUptime.Length; num++)
		{
			_bestUptime[num] = (Location: null, Interval: TimeInterval.Never);
		}
		_bestLocation = new(ILocation, uint)[gameData.MultiNodeGatherables];
		for (int num2 = 0; num2 < _bestLocation.Length; num2++)
		{
			_bestLocation[num2] = (Location: null, Reset: 0u);
		}
		SetCurrentTerritory(Dalamud.ClientState.TerritoryType);
		Dalamud.ClientState.TerritoryChanged += OnTerritoryChange;
	}

	public void ResetLocations()
	{
		_lastReset++;
	}

	public void ResetModifiedUptimes()
	{
		foreach (Fish item in from f in TimedGatherables.OfType<Fish>()
			where f.HasOverridenData
			select f)
		{
			int internalLocationId = item.InternalLocationId;
			if (internalLocationId <= 0)
			{
				if (internalLocationId < 0)
				{
					_bestLocation[~item.InternalLocationId] = (Location: null, Reset: 0u);
				}
			}
			else
			{
				_bestUptime[item.InternalLocationId] = (Location: null, Interval: TimeInterval.Never);
			}
		}
	}

	private ILocation GetLocation(IGatherable item)
	{
		//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
		int num = ~item.InternalLocationId;
		(ILocation Location, uint Reset) tuple = _bestLocation[num];
		var (result, _) = tuple;
		if (tuple.Reset >= _lastReset)
		{
			return result;
		}
		ILocation location = item.Locations.FirstOrDefault((ILocation l) => (l is FishingSpot fishingSpot && (!fishingSpot.Spearfishing || !fishingSpot.IsShadowNode)) || (l is GatheringNode { Times: var times } && times.AlwaysUp()));
		if (location == null && item is Fish { IsSpearFish: not false } fish)
		{
			location = fish.FishingSpots.FirstOrDefault((FishingSpot f) => f.IsShadowNode)?.ParentNode;
		}
		if (location == null)
		{
			location = FindClosestAetheryte(item) ?? item.Locations.FirstOrDefault();
		}
		if (location == null)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(54, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("No valid location found for ");
				builder.AppendFormatted(item.Name[GatherBuddy.Language]);
				builder.AppendLiteral(". Using fallback location.");
			}
			log.Warning(builder);
			ILocation location2 = GatherBuddy.GameData.GatheringNodes.Values.FirstOrDefault();
			location = location2 ?? GatherBuddy.GameData.FishingSpots.Values.FirstOrDefault();
		}
		_bestLocation[num] = (Location: location, Reset: _lastReset);
		return location;
	}

	private void OnTerritoryChange(ushort id)
	{
		SetCurrentTerritory(id);
	}

	public void Dispose()
	{
		Dalamud.ClientState.TerritoryChanged -= OnTerritoryChange;
	}

	private static bool IntervalBetter(TimeInterval lhs, TimeInterval rhs, TimeStamp now)
	{
		if (lhs.End < now)
		{
			return true;
		}
		if (lhs.Start < now)
		{
			if (rhs.Start < now)
			{
				return rhs.End > lhs.End;
			}
			return false;
		}
		if (rhs.Start < now)
		{
			return true;
		}
		return lhs.Start >= rhs.Start;
	}

	private static TimeInterval GetUptime(Fish fish, Territory territory, TimeStamp now)
	{
		if (fish.OceanFish)
		{
			return OceanUptime.GetOceanUptime(fish, now);
		}
		if (fish.FishRestrictions == FishRestrictions.Time)
		{
			if (!(fish.Interval == RepeatingInterval.Always))
			{
				return fish.Interval.NextRealUptime(now);
			}
			return TimeInterval.Invalid;
		}
		if (fish.FishRestrictions.HasFlag(FishRestrictions.Time) && fish.Interval == RepeatingInterval.Always)
		{
			return TimeInterval.Invalid;
		}
		if (fish.CurrentWeather.Length == 0 && fish.PreviousWeather.Length == 0)
		{
			return TimeInterval.Invalid;
		}
		if (fish.UmbralWeather.IsUmbral)
		{
			return TimeInterval.Always;
		}
		WeatherListing listing = GatherBuddy.WeatherManager.RequestForecast(territory, fish.CurrentWeather, fish.PreviousWeather, fish.Interval, now);
		if (listing.Timestamp == TimeStamp.Epoch)
		{
			return TimeInterval.Invalid;
		}
		TimeStamp end = GatherBuddy.WeatherManager.ExtendedDuration(territory, fish.CurrentWeather, fish.PreviousWeather, listing);
		return new TimeInterval(listing.Timestamp, end).FirstOverlap(fish.Interval);
	}

	private static (ILocation?, TimeInterval) GetBestUptime(IEnumerable<GatheringNode> nodes, TimeStamp now)
	{
		TimeInterval timeInterval = TimeInterval.Never;
		GatheringNode item = null;
		foreach (GatheringNode node in nodes)
		{
			TimeInterval timeInterval2 = node.Times.NextUptime(now);
			if (IntervalBetter(timeInterval, timeInterval2, now))
			{
				timeInterval = timeInterval2;
				item = node;
			}
		}
		return (item, timeInterval);
	}

	private static (ILocation?, TimeInterval) GetBestUptime(Fish f, IEnumerable<FishingSpot> spots, TimeStamp now)
	{
		TimeInterval timeInterval = TimeInterval.Never;
		FishingSpot item = null;
		foreach (FishingSpot spot in spots)
		{
			TimeInterval uptime = GetUptime(f, spot.Territory, now);
			if (IntervalBetter(timeInterval, uptime, now))
			{
				timeInterval = uptime;
				item = spot;
			}
		}
		return (item, timeInterval);
	}

	private (ILocation, TimeInterval) UpdateUptime(IGatherable item)
	{
		var (item2, item3) = _bestUptime[item.InternalLocationId];
		if (item3.End < GatherBuddy.Time.ServerTime)
		{
			if (item is Gatherable gatherable)
			{
				(item2, item3) = GetBestUptime(gatherable.NodeList, GatherBuddy.Time.ServerTime);
			}
			else if (item is Fish fish)
			{
				(item2, item3) = GetBestUptime(fish, fish.FishingSpots, GatherBuddy.Time.ServerTime);
			}
			_bestUptime[item.InternalLocationId] = (Location: item2, Interval: item3);
			this.UptimeChange?.Invoke(item);
		}
		return (item2, item3);
	}

	public (ILocation Location, TimeInterval Interval) BestLocation(IGatherable item)
	{
		int internalLocationId = item.InternalLocationId;
		if (internalLocationId <= 0)
		{
			if (internalLocationId < 0)
			{
				return (Location: GetLocation(item), Interval: TimeInterval.Always);
			}
			return (Location: item.Locations.FirstOrDefault() ?? GatherBuddy.GameData.GatheringNodes.First().Value, Interval: TimeInterval.Always);
		}
		return UpdateUptime(item);
	}

	public TimeInterval NextUptime(Fish fish, Territory territory, TimeStamp now)
	{
		if (fish.InternalLocationId <= 0)
		{
			return TimeInterval.Always;
		}
		if (!fish.OceanFish)
		{
			if (fish.FishRestrictions.HasFlag(FishRestrictions.Time) && fish.Interval.AlwaysUp())
			{
				return TimeInterval.Invalid;
			}
			if (fish.FishRestrictions.HasFlag(FishRestrictions.Weather) && fish.PreviousWeather.Length == 0 && fish.CurrentWeather.Length == 0)
			{
				return TimeInterval.Invalid;
			}
		}
		return GetUptime(fish, territory, now);
	}

	public (ILocation? Location, TimeInterval interval) NextUptime(IGatherable item, TimeStamp now, IReadOnlyList<ILocation>? excludes = null)
	{
		if (item.InternalLocationId == 0)
		{
			return (Location: item.Locations.FirstOrDefault(), interval: TimeInterval.Always);
		}
		if (item.InternalLocationId < 0)
		{
			return (Location: FindClosestAetheryte(item, null, excludes), interval: TimeInterval.Always);
		}
		if (!(item is Gatherable gatherable))
		{
			if (item is Fish fish)
			{
				return GetBestUptime(fish, fish.FishingSpots.Except(excludes ?? Array.Empty<ILocation>()).Cast<FishingSpot>(), now);
			}
			throw new ArgumentException();
		}
		return GetBestUptime(gatherable.NodeList.Except(excludes ?? Array.Empty<ILocation>()).Cast<GatheringNode>(), now);
	}

	public (ILocation? Location, TimeInterval interval) NextUptime(Gatherable item, GatheringType type, TimeStamp now, IReadOnlyList<ILocation>? excludes = null)
	{
		if (item.InternalLocationId == 0)
		{
			return (Location: item.Locations.FirstOrDefault(), interval: TimeInterval.Always);
		}
		if (item.InternalLocationId < 0)
		{
			return (Location: FindClosestAetheryte(item, type), interval: TimeInterval.Always);
		}
		return GetBestUptime(item.NodeList.Where((GatheringNode n) => n.GatheringType.ToGroup() == type).Except(excludes ?? Array.Empty<ILocation>()).Cast<GatheringNode>(), now);
	}

	private ILocation? FindClosestAetheryteCost(IGatherable item, GatheringType? type = null, IReadOnlyList<ILocation>? excludes = null)
	{
		if (_currentTerritory == 0)
		{
			return FindClosestAetheryteTravel(item, type, excludes);
		}
		IEnumerable<ILocation> enumerable;
		if (excludes == null)
		{
			IEnumerable<ILocation> locations = item.Locations;
			enumerable = locations;
		}
		else
		{
			enumerable = item.Locations.Except(excludes);
		}
		IEnumerable<ILocation> source = enumerable;
		source = ((!type.HasValue) ? source.Where((ILocation l) => l is FishingSpot || ((GatheringNode)l).Times.AlwaysUp()) : source.Where((ILocation l) => l is GatheringNode gatheringNode && gatheringNode.GatheringType.ToGroup() == type));
		return source.Where((ILocation a) => a.ClosestAetheryte != null && Teleporter.IsAttuned(a.ClosestAetheryte.Id)).ArgMin((ILocation a) => a.ClosestAetheryte.AetherDistance(_aetherStreamX, _aetherStreamY, _aetherPlane));
	}

	private static ILocation? FindClosestAetheryteTravel(IGatherable item, GatheringType? type = null, IReadOnlyList<ILocation>? excludes = null)
	{
		IEnumerable<ILocation> enumerable;
		if (excludes != null)
		{
			enumerable = item.Locations.Except(excludes);
		}
		else
		{
			IEnumerable<ILocation> locations = item.Locations;
			enumerable = locations;
		}
		IEnumerable<ILocation> enumerable2 = enumerable;
		enumerable2 = ((!type.HasValue) ? enumerable2 : enumerable2.Where((ILocation l) => l is GatheringNode gatheringNode && gatheringNode.GatheringType.ToGroup() == type));
		return enumerable2.Where((ILocation l) => l.ClosestAetheryte != null && Teleporter.IsAttuned(l.ClosestAetheryte.Id)).ArgMin((ILocation l) => l.AetheryteDistance());
	}

	private ILocation? FindClosestAetheryte(IGatherable item, GatheringType? type = null, IReadOnlyList<ILocation>? excludes = null)
	{
		return GatherBuddy.Config.AetherytePreference switch
		{
			AetherytePreference.Distance => FindClosestAetheryteTravel(item, type, excludes), 
			AetherytePreference.Cost => FindClosestAetheryteCost(item, type, excludes), 
			_ => throw new ArgumentException(), 
		};
	}

	private void SetCurrentTerritory(ushort territory)
	{
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0059: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		//IL_0067: Unknown result type (might be due to invalid IL or missing references)
		if (territory != _currentTerritory)
		{
			_currentTerritory = territory;
			TerritoryTypeTelepo? rowOrDefault = Dalamud.GameData.GetExcelSheet<TerritoryTypeTelepo>((ClientLanguage?)null, (string)null).GetRowOrDefault((uint)territory);
			if (rowOrDefault.HasValue)
			{
				TerritoryTypeTelepo value = rowOrDefault.Value;
				ushort x = ((TerritoryTypeTelepo)(ref value)).X;
				value = rowOrDefault.Value;
				ushort y = ((TerritoryTypeTelepo)(ref value)).Y;
				value = rowOrDefault.Value;
				ushort aetherPlane = (ushort)((TerritoryTypeTelepo)(ref value)).Relay.RowId;
				_aetherStreamX = x;
				_aetherStreamY = y;
				_aetherPlane = aetherPlane;
			}
			else
			{
				_aetherStreamX = 0;
				_aetherStreamY = 0;
				_aetherPlane = 0;
			}
			if (GatherBuddy.Config.AetherytePreference == AetherytePreference.Cost)
			{
				ResetLocations();
			}
		}
	}
}
