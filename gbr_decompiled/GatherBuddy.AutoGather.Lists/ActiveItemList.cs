using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Utility;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using GatherBuddy.AutoGather.Extensions;
using GatherBuddy.AutoGather.Helpers;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Enums;
using GatherBuddy.Helpers;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.SeFunctions;
using GatherBuddy.Time;

namespace GatherBuddy.AutoGather.Lists;

internal sealed class ActiveItemList : IEnumerable<GatherTarget>, IEnumerable, IDisposable
{
	private readonly List<GatherTarget> _gatherableItems = new List<GatherTarget>();

	private readonly AutoGatherListsManager _listsManager;

	private readonly AutoGather _autoGather;

	private readonly Dictionary<uint, int> _teleportationCosts = new Dictionary<uint, int>();

	private readonly Dictionary<GatheringNode, TimeInterval> _visitedTimedNodes = new Dictionary<GatheringNode, TimeInterval>();

	private TimeStamp _lastUpdateTime = TimeStamp.MinValue;

	private uint _lastTerritoryId;

	private int _lastWeatherId;

	private bool _activeItemsChanged;

	private bool _consumedCloudedNode;

	private bool _forceUpdateUnconditionally;

	private GatheringType _lastJob = GatheringType.Unknown;

	private GatherTarget _currentItem;

	internal ReadOnlyDictionary<GatheringNode, TimeInterval> DebugVisitedTimedLocations => _visitedTimedNodes.AsReadOnly();

	public GatherTarget CurrentOrDefault
	{
		get
		{
			if (!IsInitialized)
			{
				return GetNextOrDefault();
			}
			return _currentItem;
		}
	}

	public bool HasItemsToGather => _gatherableItems.Any(NeedsGathering);

	public bool IsCloudedNodeConsumed => _consumedCloudedNode;

	public bool IsInitialized => _lastUpdateTime != TimeStamp.MinValue;

	public ActiveItemList(AutoGatherListsManager listsManager, AutoGather autoGather)
	{
		_listsManager = listsManager;
		_autoGather = autoGather;
		_listsManager.ActiveItemsChanged += OnActiveItemsChanged;
	}

	public IEnumerator<GatherTarget> GetEnumerator()
	{
		return _gatherableItems.Where(NeedsGathering).GetEnumerator();
	}

	public GatherTarget GetNextOrDefault()
	{
		if (IsUpdateNeeded())
		{
			DoUpdate();
		}
		return _currentItem = _gatherableItems.FirstOrDefault((GatherTarget x) => x.Time.InRange(_lastUpdateTime) && NeedsGathering(x));
	}

	public GatherTarget PeekNextTimed()
	{
		return _gatherableItems.FirstOrDefault((GatherTarget x) => !x.Time.InRange(_lastUpdateTime) && x.Time != TimeInterval.Invalid);
	}

	public void MarkVisited(IGameObject target)
	{
		_gatherableItems.FirstOrDefault((GatherTarget x) => x.Node?.WorldPositions.ContainsKey(target.BaseId) ?? false).Deconstruct(out IGatherable _, out ILocation Location, out TimeInterval Time, out uint _);
		ILocation location = Location;
		TimeInterval value = Time;
		GatheringNode gatheringNode = location as GatheringNode;
		if (gatheringNode == null)
		{
			gatheringNode = GatherBuddy.GameData.GatheringNodes.Values.FirstOrDefault((GatheringNode n) => n.WorldPositions.ContainsKey(target.BaseId));
			value = gatheringNode?.Times.NextUptime(IsInitialized ? _lastUpdateTime : GatherBuddy.Time.ServerTime) ?? default(TimeInterval);
		}
		NodeType? nodeType = gatheringNode?.NodeType;
		if (nodeType.HasValue)
		{
			switch (nodeType.GetValueOrDefault())
			{
			case NodeType.Unspoiled:
			case NodeType.Legendary:
				_visitedTimedNodes[gatheringNode] = value;
				_forceUpdateUnconditionally = true;
				break;
			case NodeType.Clouded:
				_consumedCloudedNode = true;
				_forceUpdateUnconditionally = true;
				break;
			case NodeType.Ephemeral:
				break;
			}
		}
	}

	internal void DebugMarkVisited(GatherTarget x)
	{
		_forceUpdateUnconditionally = true;
		bool flag = x.Time != TimeInterval.Always;
		if (flag)
		{
			bool flag2;
			switch (x.Node?.NodeType)
			{
			case NodeType.Unspoiled:
			case NodeType.Legendary:
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		if (flag)
		{
			_visitedTimedNodes[x.Node] = x.Time;
		}
		GatheringNode? node = x.Node;
		if (node != null && node.NodeType == NodeType.Clouded)
		{
			_consumedCloudedNode = EnhancedCurrentWeather.GetCurrentWeatherId() == x.Node.UmbralWeather.Id;
		}
	}

	private bool NeedsGathering((IGatherable item, uint quantity) value)
	{
		var (gatherable, num) = value;
		if (gatherable.GetTotalCount() < num)
		{
			return CheckOvercap(gatherable);
		}
		return false;
	}

	private bool NeedsGathering(GatherTarget target)
	{
		return NeedsGathering((item: target.Item, quantity: target.Quantity));
	}

	private static bool CheckOvercap(IGatherable item)
	{
		if (item.IsTreasureMap)
		{
			return item.GetInventoryCount() < 1;
		}
		if (item.IsCrystal)
		{
			return item.GetInventoryCount() < 9999;
		}
		return true;
	}

	private void OnActiveItemsChanged()
	{
		_activeItemsChanged = true;
	}

	private void RemoveExpiredVisited(TimeStamp adjustedServerTime)
	{
		foreach (var (key, timeInterval2) in _visitedTimedNodes)
		{
			if (timeInterval2.End <= adjustedServerTime)
			{
				_visitedTimedNodes.Remove(key);
			}
		}
	}

	internal void DebugClearVisited()
	{
		_visitedTimedNodes.Clear();
		_forceUpdateUnconditionally = true;
	}

	public void ForceRefresh()
	{
		_forceUpdateUnconditionally = true;
	}

	private void UpdateItemsToGather()
	{
		int minerLevel = (DiscipleOfLand.MinerLevel + 5) / 5 * 5;
		int botanistLevel = (DiscipleOfLand.BotanistLevel + 5) / 5 * 5;
		TimeStamp adjustedServerTime = _lastUpdateTime;
		uint territoryId = _lastTerritoryId;
		_ = _lastWeatherId;
		DateTime? nextAllowance = null;
		IOrderedEnumerable<GatherTarget> orderedEnumerable = from x in (from x in (from x in _listsManager.ActiveItems.Where(NeedsGathering)
					select (Item: x.Item, Quantity: x.Quantity, PreferredLocation: _listsManager.GetPreferredLocation(x.Item))).SelectMany<(IGatherable, uint, ILocation), (IGatherable, ILocation, TimeInterval, uint, ILocation)>(((IGatherable Item, uint Quantity, ILocation PreferredLocation) x) => x.Item.Locations.Select(delegate(ILocation Location)
				{
					IGatherable item = x.Item;
					TimeInterval item2;
					if (!(Location is GatheringNode { Times: var times }))
					{
						if (!(Location is FishingSpot fishingSpot))
						{
							throw new InvalidOperationException();
						}
						item2 = GatherBuddy.UptimeManager.NextUptime(x.Item as Fish, fishingSpot.Territory, adjustedServerTime);
					}
					else
					{
						item2 = times.NextUptime(adjustedServerTime);
					}
					return (Item: item, Location: Location, Time: item2, Quantity: x.Quantity, PreferredLocation: x.PreferredLocation);
				})).Select<(IGatherable, ILocation, TimeInterval, uint, ILocation), (IGatherable, ILocation, TimeInterval, uint, ILocation)>(delegate((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x)
				{
					if (x.Item.IsTreasureMap)
					{
						DateTime valueOrDefault = nextAllowance.GetValueOrDefault();
						DateTime dateTime;
						if (!nextAllowance.HasValue)
						{
							valueOrDefault = DiscipleOfLand.NextTreasureMapAllowance;
							nextAllowance = valueOrDefault;
							dateTime = valueOrDefault;
						}
						else
						{
							dateTime = valueOrDefault;
						}
						if (dateTime > adjustedServerTime.DateTime)
						{
							(IGatherable, ILocation, TimeInterval, uint, ILocation) result = x;
							result.Item3 = TimeInterval.Invalid;
							return ((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation))result;
						}
					}
					return x;
				})
				where !RequiresHomeWorld(x.Location) || Functions.OnHomeWorld()
				where x.Location.GatheringType.ToGroup() switch
				{
					GatheringType.Miner => (x.Location as GatheringNode).Level <= minerLevel, 
					GatheringType.Botanist => (x.Location as GatheringNode).Level <= botanistLevel, 
					_ => true, 
				}
				select x).Select<(IGatherable, ILocation, TimeInterval, uint, ILocation), (IGatherable, ILocation, TimeInterval, uint, ILocation)>(delegate((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x)
			{
				(IGatherable, ILocation, TimeInterval, uint, ILocation) result = x;
				result.Item3 = IntersectMoochUptime(x.Item, x.Location, x.Time, adjustedServerTime);
				return ((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation))result;
			}).Select<(IGatherable, ILocation, TimeInterval, uint, ILocation), (IGatherable, ILocation, TimeInterval, uint, ILocation)>(delegate((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x)
			{
				(IGatherable, ILocation, TimeInterval, uint, ILocation) result = x;
				result.Item2 = CorrectForPredatorLocation(x.Item, x.Location);
				return ((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation))result;
			}).Select<(IGatherable, ILocation, TimeInterval, uint, ILocation), (IGatherable, ILocation, TimeInterval, uint, ILocation)>(delegate((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x)
			{
				(IGatherable, ILocation, TimeInterval, uint, ILocation) result = x;
				result.Item3 = IntersectPredatorUptime(x.Item, x.Location, x.Time, adjustedServerTime);
				return ((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation))result;
			})
				.Select<(IGatherable, ILocation, TimeInterval, uint, ILocation), (IGatherable, ILocation, TimeInterval, uint, ILocation)>(delegate((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x)
				{
					if (!(x.Location is GatheringNode key) || !_visitedTimedNodes.ContainsKey(key))
					{
						return x;
					}
					(IGatherable, ILocation, TimeInterval, uint, ILocation) result = x;
					result.Item3 = TimeInterval.Invalid;
					return ((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation))result;
				})
				.GroupBy<(IGatherable, ILocation, TimeInterval, uint, ILocation), IGatherable, (IGatherable, ILocation, TimeInterval, uint, ILocation), (IGatherable, ILocation, TimeInterval, uint, ILocation)>(((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x) => x.Item, ((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x) => x, (IGatherable _, IEnumerable<(IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation)> g) => g.OrderBy(((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x) => !x.Time.InRange(adjustedServerTime)).ThenBy(delegate((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x)
				{
					if (x.Location == x.PreferredLocation)
					{
						return 0;
					}
					GatheringType gatheringType = x.Location.GatheringType.ToGroup();
					return ((int)gatheringType == Player.Job switch
					{
						16u => 6, 
						17u => 5, 
						18u => 7, 
						_ => 255, 
					}) ? 1 : ((x.Location.GatheringType.ToGroup() == GatherBuddy.Config.PreferredGatheringType) ? 2 : 3);
				}).ThenBy(((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x) => x.Location is FishingSpot fishingSpot && fishingSpot.IsShadowNode)
					.ThenBy(((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x) => GetHorizontalSquaredDistanceToPlayer(x.Location))
					.ThenByDescending(((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x) => x.Time.End)
					.ThenBy(((IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity, ILocation PreferredLocation) x) => GatherBuddy.Config.AetherytePreference switch
					{
						AetherytePreference.Distance => AutoGather.FindClosestAetheryte(x.Location)?.WorldDistance(x.Location.Territory.Id, x.Location.IntegralXCoord, x.Location.IntegralYCoord) ?? int.MaxValue, 
						AetherytePreference.Cost => GetTeleportationCost(x.Location), 
						_ => 0, 
					})
					.First())
			select new GatherTarget(x.Item, x.Location, x.Time, x.Quantity) into x
			orderby (!x.Time.InRange(adjustedServerTime)) ? x.Time.Start : TimeStamp.MinValue, x.Time == TimeInterval.Always
			select x;
		if (GatherBuddy.Config.AutoGatherConfig.SortingMethod == AutoGatherConfig.SortingType.Location)
		{
			orderedEnumerable = orderedEnumerable.ThenBy((GatherTarget x) => (x.Gatherable == null) ? 9 : GetNodeTypeAsPriority(x.Gatherable)).ThenBy((GatherTarget x) => (x.Location.Territory.Id != territoryId) ? GetTeleportationCost(x.Location) : 0).ThenBy(delegate(GatherTarget x)
			{
				GatheringType gatheringType = x.Location.GatheringType.ToGroup();
				return (int)gatheringType != Player.Job switch
				{
					16u => 6, 
					17u => 5, 
					18u => 7, 
					_ => 255, 
				};
			})
				.ThenBy((GatherTarget x) => GetHorizontalSquaredDistanceToPlayer(x.Location));
		}
		_gatherableItems.Clear();
		if (Diadem.IsInside)
		{
			bool frontDiadem = true;
			bool frontUmbral = false;
			IEnumerable<GatherTarget> collection = from x in orderedEnumerable
				select (Target: x, Priority: GetDiademPriority(in x, ref frontDiadem, ref frontUmbral)) into x
				orderby x.Priority
				select x.Target;
			_gatherableItems.AddRange(collection);
		}
		else
		{
			_gatherableItems.AddRange(orderedEnumerable);
		}
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(23, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Gatherable items: (");
			builder.AppendFormatted(_gatherableItems.Count);
			builder.AppendLiteral("): ");
			builder.AppendFormatted(string.Join(", ", _gatherableItems.Select((GatherTarget x) => x.Item.Name)));
			builder.AppendLiteral(".");
		}
		log.Verbose(builder);
	}

	private ILocation CorrectForPredatorLocation(IGatherable item, ILocation location)
	{
		//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_012b: Unknown result type (might be due to invalid IL or missing references)
		if (!(item is Fish fish))
		{
			return location;
		}
		if (fish.Predators.Length != 0)
		{
			(Fish, int) tuple = fish.Predators[0];
			Fish item2 = tuple.Item1;
			int item3 = tuple.Item2;
			bool flag = _autoGather.SpearfishingSessionCatches.GetValueOrDefault(item2.ItemId, 0) >= item3;
			FishingSpot fishingSpot = fish.FishingSpots.FirstOrDefault((FishingSpot fs) => fs.IsShadowNode);
			if (fishingSpot != null)
			{
				bool isEnabled;
				if (flag)
				{
					location = fishingSpot;
					Logger log = GatherBuddy.Log;
					Logger logger = log;
					Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(59, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder.AppendLiteral("[ActiveItemList] First predator met for ");
						builder.AppendFormatted(fish.Name[GatherBuddy.Language]);
						builder.AppendLiteral(", using shadow node");
					}
					logger.Debug(builder);
				}
				else if (fishingSpot.ParentNode != null)
				{
					location = fishingSpot.ParentNode;
					Logger log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(63, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("[ActiveItemList] First predator not met for ");
						builder2.AppendFormatted(fish.Name[GatherBuddy.Language]);
						builder2.AppendLiteral(", using parent node");
					}
					logger2.Debug(builder2);
				}
			}
		}
		else if (location is FishingSpot { IsShadowNode: not false, ParentNode: not null } fishingSpot2 && !_autoGather.AreSpawnRequirementsMet(fishingSpot2))
		{
			location = fishingSpot2.ParentNode;
		}
		return location;
	}

	private static bool RequiresHomeWorld(ILocation loc)
	{
		if (loc is GatheringNode gatheringNode)
		{
			if (gatheringNode.NodeType != NodeType.Legendary && gatheringNode.NodeType != NodeType.Unspoiled)
			{
				return gatheringNode.Territory == Diadem.Territory;
			}
			return true;
		}
		return false;
	}

	private static TimeInterval IntersectPredatorUptime(IGatherable item, ILocation location, TimeInterval time, TimeStamp now)
	{
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		if (!(item is Fish fish) || fish.Predators.Length == 0)
		{
			return time;
		}
		Territory territory = ((!(location is FishingSpot fishingSpot)) ? Territory.Invalid : fishingSpot.Territory);
		Territory territory2 = territory;
		if (territory2 == Territory.Invalid)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(51, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[ActiveItemList] Could not determine territory for ");
				builder.AppendFormatted(fish.Name[GatherBuddy.Language]);
			}
			log.Debug(builder);
			return time;
		}
		(Fish, int)[] predators = fish.Predators;
		for (int i = 0; i < predators.Length; i++)
		{
			Fish item2 = predators[i].Item1;
			TimeInterval timeInterval = GatherBuddy.UptimeManager.NextUptime(item2, territory2, now);
			if (timeInterval != TimeInterval.Always)
			{
				time = time.Overlap(timeInterval);
			}
		}
		if (!(time == TimeInterval.Never))
		{
			return time;
		}
		return TimeInterval.Invalid;
	}

	private static TimeInterval IntersectMoochUptime(IGatherable item, ILocation location, TimeInterval time, TimeStamp now)
	{
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		if (!(item is Fish fish) || fish.Mooches.Length == 0)
		{
			return time;
		}
		Territory territory = ((!(location is FishingSpot fishingSpot)) ? Territory.Invalid : fishingSpot.Territory);
		Territory territory2 = territory;
		if (territory2 == Territory.Invalid)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(51, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[ActiveItemList] Could not determine territory for ");
				builder.AppendFormatted(fish.Name[GatherBuddy.Language]);
			}
			log.Debug(builder);
			return time;
		}
		Fish[] mooches = fish.Mooches;
		foreach (Fish fish2 in mooches)
		{
			TimeInterval timeInterval = GatherBuddy.UptimeManager.NextUptime(fish2, territory2, now);
			if (timeInterval != TimeInterval.Always)
			{
				time = time.Overlap(timeInterval);
			}
		}
		if (!(time == TimeInterval.Never))
		{
			return time;
		}
		return TimeInterval.Invalid;
	}

	private static float GetHorizontalSquaredDistanceToPlayer(ILocation node)
	{
		if (node.Territory.Id != Dalamud.ClientState.TerritoryType)
		{
			return float.MaxValue;
		}
		IPlayerCharacter val = Player.Object;
		if (val == null)
		{
			return float.MaxValue;
		}
		Vector3 mapCoordinates = MapUtil.GetMapCoordinates((IGameObject)(object)val, false);
		return Vector2.DistanceSquared(value2: new Vector2(mapCoordinates.X * 100f, mapCoordinates.Y * 100f), value1: new Vector2(node.IntegralXCoord, node.IntegralYCoord));
	}

	private static int GetNodeTypeAsPriority(Gatherable item)
	{
		return item.NodeType switch
		{
			NodeType.Legendary => 0, 
			NodeType.Unspoiled => 1, 
			NodeType.Ephemeral => 2, 
			NodeType.Clouded => 3, 
			NodeType.Regular => 9, 
			_ => 99, 
		};
	}

	private int GetTeleportationCost(ILocation location)
	{
		Aetheryte aetheryte = AutoGather.FindClosestAetheryte(location);
		if (aetheryte == null)
		{
			return int.MaxValue;
		}
		return _teleportationCosts.GetValueOrDefault(aetheryte.Id, int.MaxValue);
	}

	private unsafe void UpdateTeleportationCosts()
	{
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Unknown result type (might be due to invalid IL or missing references)
		_teleportationCosts.Clear();
		Telepo* ptr = Telepo.Instance();
		if (ptr != null)
		{
			((Telepo)ptr).UpdateAetheryteList();
			_teleportationCosts.EnsureCapacity(((Telepo)ptr).TeleportList.Count);
			for (int i = 0; i < ((Telepo)ptr).TeleportList.Count; i++)
			{
				TeleportInfo val = ((Telepo)ptr).TeleportList[i];
				_teleportationCosts[val.AetheryteId] = (int)val.GilCost;
			}
		}
	}

	private bool IsUpdateNeeded()
	{
		GatheringType gatheringType = Player.Job switch
		{
			16u => GatheringType.Miner, 
			17u => GatheringType.Botanist, 
			18u => GatheringType.Fisher, 
			_ => GatheringType.Unknown, 
		};
		if (_activeItemsChanged || _forceUpdateUnconditionally || _lastUpdateTime.TotalEorzeaHours() != AutoGather.AdjustedServerTime.TotalEorzeaHours() || _lastTerritoryId != Dalamud.ClientState.TerritoryType || (Diadem.IsInside && _lastWeatherId != EnhancedCurrentWeather.GetCurrentWeatherId()) || _lastJob != gatheringType)
		{
			return true;
		}
		return false;
	}

	private void DoUpdate()
	{
		ushort territoryType = Dalamud.ClientState.TerritoryType;
		int num = (Diadem.IsInside ? EnhancedCurrentWeather.GetCurrentWeatherId() : 0);
		TimeStamp adjustedServerTime = AutoGather.AdjustedServerTime;
		long num2 = adjustedServerTime.TotalEorzeaHours();
		uint lastTerritoryId = _lastTerritoryId;
		int lastWeatherId = _lastWeatherId;
		long num3 = _lastUpdateTime.TotalEorzeaHours();
		GatheringType lastJob = Player.Job switch
		{
			16u => GatheringType.Miner, 
			17u => GatheringType.Botanist, 
			18u => GatheringType.Fisher, 
			_ => GatheringType.Unknown, 
		};
		_activeItemsChanged = false;
		_forceUpdateUnconditionally = false;
		_lastUpdateTime = adjustedServerTime;
		_lastTerritoryId = territoryType;
		_lastWeatherId = num;
		_lastJob = lastJob;
		if (territoryType != lastTerritoryId)
		{
			UpdateTeleportationCosts();
		}
		if (lastWeatherId != num)
		{
			_consumedCloudedNode = false;
		}
		if (num2 != num3)
		{
			RemoveExpiredVisited(adjustedServerTime);
		}
		UpdateItemsToGather();
	}

	IEnumerator IEnumerable.GetEnumerator()
	{
		return GetEnumerator();
	}

	internal void Reset()
	{
		_lastTerritoryId = 0u;
		_lastWeatherId = 0;
		_lastUpdateTime = TimeStamp.MinValue;
		_gatherableItems.Clear();
		_gatherableItems.TrimExcess();
		_teleportationCosts.Clear();
		_teleportationCosts.TrimExcess();
	}

	private int GetDiademPriority(in GatherTarget target, ref bool frontDiadem, ref bool frontUmbral)
	{
		if (target.Location.Territory != Diadem.Territory)
		{
			frontDiadem = false;
			return 4;
		}
		uint id = target.Item.UmbralWeather.Id;
		if (id != 0)
		{
			frontUmbral |= frontDiadem;
			if (_lastWeatherId != id || (_consumedCloudedNode && target.Node != null))
			{
				if (!frontDiadem)
				{
					return 4;
				}
				return 3;
			}
			return 0;
		}
		if (!frontDiadem)
		{
			if (!frontUmbral)
			{
				return 4;
			}
			return 2;
		}
		return 1;
	}

	public void Dispose()
	{
		if (_listsManager != null)
		{
			_listsManager.ActiveItemsChanged -= OnActiveItemsChanged;
		}
	}
}
