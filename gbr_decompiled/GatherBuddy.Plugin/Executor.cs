using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using GatherBuddy.Classes;
using GatherBuddy.Enums;
using GatherBuddy.Interfaces;
using GatherBuddy.SeFunctions;
using GatherBuddy.Structs;
using GatherBuddy.Time;
using GatherBuddy.Utility;
using Lumina.Excel.Sheets;

namespace GatherBuddy.Plugin;

public class Executor
{
	private enum IdentifyType
	{
		None,
		Item,
		Fish
	}

	private readonly CommandManager _commandManager = new CommandManager(Dalamud.GameGui, new ProcessChatBox(Dalamud.SigScanner));

	private readonly MacroManager _macroManager = new MacroManager();

	private readonly GatherBuddy _plugin;

	public readonly Identificator Identificator = new Identificator();

	private IdentifyType _identifyType;

	private string _name = string.Empty;

	private IGatherable? _item;

	private GatheringType? _gatheringType;

	private ILocation? _location;

	private TimeInterval _uptime = TimeInterval.Always;

	private readonly List<ILocation> _visitedLocations = new List<ILocation>();

	private bool _keepVisitedLocations;

	private TimeStamp _lastGatherReset = TimeStamp.Epoch;

	private bool _teleporting;

	public IGatherable? LastItem { get; private set; }

	public Executor(GatherBuddy plugin)
	{
		_plugin = plugin;
	}

	private void FindGatherableLogged(string itemName)
	{
		_item = Identificator.IdentifyGatherable(itemName);
		Communicator.PrintIdentifiedItem(itemName, _item);
	}

	private void FindFishLogged(string fishName)
	{
		_item = Identificator.IdentifyFish(fishName);
		Communicator.PrintIdentifiedItem(fishName, _item);
	}

	private void CheckVisitedLocations()
	{
		_lastGatherReset = GatherBuddy.Time.ServerTime.AddEorzeaHours(1L);
		if (_keepVisitedLocations)
		{
			_item = LastItem;
		}
		else
		{
			_visitedLocations.Clear();
		}
		LastItem = _item;
		if (_item != null && _location != null)
		{
			_visitedLocations.Add(_location);
		}
		if ((LastItem?.Locations.Count() ?? 0) == _visitedLocations.Count)
		{
			_visitedLocations.Clear();
		}
	}

	private void HandleAlarm()
	{
		switch (_identifyType)
		{
		case IdentifyType.None:
			break;
		case IdentifyType.Item:
			_item = _plugin.AlarmManager.LastItemAlarm?.Item1.Item;
			break;
		case IdentifyType.Fish:
			_item = _plugin.AlarmManager.LastFishAlarm?.Item1.Item;
			break;
		default:
			throw new ArgumentOutOfRangeException();
		}
	}

	private void HandleNext()
	{
		_item = LastItem;
		if (_lastGatherReset < GatherBuddy.Time.ServerTime)
		{
			_visitedLocations.Clear();
		}
		_keepVisitedLocations = true;
		if (_item == null)
		{
			Communicator.Print("No previous gather command registered.");
		}
	}

	private void DoIdentify()
	{
		_keepVisitedLocations = false;
		if (_name.Length == 0)
		{
			return;
		}
		string name = _name;
		if (!(name == "alarm"))
		{
			if (name == "next")
			{
				HandleNext();
				return;
			}
			switch (_identifyType)
			{
			case IdentifyType.None:
				break;
			case IdentifyType.Item:
				FindGatherableLogged(_name);
				break;
			case IdentifyType.Fish:
				FindFishLogged(_name);
				break;
			default:
				throw new ArgumentOutOfRangeException();
			}
		}
		else
		{
			HandleAlarm();
		}
	}

	private void FindClosestLocation()
	{
		FindClosestLocation(_item);
	}

	public ILocation? FindClosestLocation(IGatherable item)
	{
		if (item == null)
		{
			return null;
		}
		if (!item.Locations.Any())
		{
			Communicator.LocationNotFound(item, _gatheringType);
			return null;
		}
		_location = null;
		if (GatherBuddy.Config.PreferredGatheringType != GatheringType.Multiple && !_gatheringType.HasValue && item is Gatherable { GatheringType: GatheringType.Multiple })
		{
			_gatheringType = GatherBuddy.Config.PreferredGatheringType;
		}
		bool keepVisitedLocations = _keepVisitedLocations;
		GatheringType? gatheringType = _gatheringType;
		(_location, _uptime) = ((!keepVisitedLocations) ? (gatheringType.HasValue ? GatherBuddy.UptimeManager.NextUptime((Gatherable)item, _gatheringType.Value, GatherBuddy.Time.ServerTime) : GatherBuddy.UptimeManager.BestLocation(item)) : (gatheringType.HasValue ? GatherBuddy.UptimeManager.NextUptime((Gatherable)item, _gatheringType.Value, GatherBuddy.Time.ServerTime, _visitedLocations) : GatherBuddy.UptimeManager.NextUptime(item, GatherBuddy.Time.ServerTime, _visitedLocations)));
		if (_location == null)
		{
			Communicator.LocationNotFound(item, _gatheringType);
		}
		return _location;
	}

	private void DoTeleport()
	{
		_teleporting = false;
		if (!GatherBuddy.Config.UseTeleport || _location?.ClosestAetheryte == null)
		{
			return;
		}
		if (GatherBuddy.Config.SkipTeleportIfClose && Dalamud.ClientState.TerritoryType == _location.Territory.Id)
		{
			IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
			if (localPlayer != null)
			{
				Vector3 position = ((IGameObject)localPlayer).Position;
				Aetheryte closestAetheryte = _location.ClosestAetheryte;
				int x = Maps.NodeToMap(position.X, _location.Territory.SizeFactor);
				int y = Maps.NodeToMap(position.Z, _location.Territory.SizeFactor);
				double num = ((closestAetheryte != null) ? System.Math.Sqrt(closestAetheryte.WorldDistance(_location.Territory.Id, _location.IntegralXCoord, _location.IntegralYCoord)) : double.PositiveInfinity);
				if (System.Math.Sqrt(global::GatherBuddy.Utility.Math.SquaredDistance(x, y, _location.IntegralXCoord, _location.IntegralYCoord)) < num * 1.5)
				{
					return;
				}
			}
		}
		_teleporting = true;
		TeleportToAetheryte(_location.ClosestAetheryte);
	}

	private void DoGearChange()
	{
		//IL_015f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0169: Expected O, but got Unknown
		string set;
		uint territory;
		DateTime time;
		DateTime waitTime;
		if (GatherBuddy.Config.UseGearChange && _location != null)
		{
			set = _location.GatheringType.ToGroup() switch
			{
				GatheringType.Fisher => GatherBuddy.Config.FisherSetName, 
				GatheringType.Botanist => GatherBuddy.Config.BotanistSetName, 
				GatheringType.Miner => GatherBuddy.Config.MinerSetName, 
				_ => null, 
			};
			if (set == null)
			{
				Communicator.PrintError("No job type associated with location ", _location.Name, GatherBuddy.Config.SeColorArguments, ".");
				return;
			}
			if (set.Length == 0)
			{
				Communicator.PrintError("No gear set for ", _location.GatheringType.ToString(), GatherBuddy.Config.SeColorArguments, " configured.");
				return;
			}
			territory = _location.ClosestAetheryte?.Territory.Id ?? _location.Territory.Id;
			time = DateTime.UtcNow.AddSeconds(30.0);
			waitTime = DateTime.UtcNow.AddSeconds(_teleporting ? 6 : (-1));
			Dalamud.Framework.Update += new OnUpdateDelegate(DoGearChangeOnArrival);
		}
		void DoGearChangeOnArrival(object _)
		{
			//IL_005f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0069: Expected O, but got Unknown
			//IL_00c6: Unknown result type (might be due to invalid IL or missing references)
			//IL_00d0: Expected O, but got Unknown
			if (!(DateTime.UtcNow < waitTime) && !Dalamud.Conditions[(ConditionFlag)45] && !Dalamud.Conditions[(ConditionFlag)27] && territory == Dalamud.ClientState.TerritoryType)
			{
				if (DateTime.UtcNow > time)
				{
					Dalamud.Framework.Update -= new OnUpdateDelegate(DoGearChangeOnArrival);
				}
				else
				{
					_commandManager.Execute("/gearset change \"" + set + "\"");
					if (_item is Fish fish)
					{
						GatherBuddy.CurrentBait.ChangeBait(fish.InitialBait.Id);
					}
					Dalamud.Framework.Update -= new OnUpdateDelegate(DoGearChangeOnArrival);
				}
			}
		}
	}

	private unsafe void DoMapFlag()
	{
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Expected O, but got Unknown
		//IL_011f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0124: Unknown result type (might be due to invalid IL or missing references)
		//IL_0128: Unknown result type (might be due to invalid IL or missing references)
		//IL_012d: Unknown result type (might be due to invalid IL or missing references)
		//IL_014f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0154: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ee: Unknown result type (might be due to invalid IL or missing references)
		//IL_0210: Unknown result type (might be due to invalid IL or missing references)
		//IL_0215: Unknown result type (might be due to invalid IL or missing references)
		//IL_029d: Unknown result type (might be due to invalid IL or missing references)
		//IL_02c7: Unknown result type (might be due to invalid IL or missing references)
		//IL_02cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_02d0: Unknown result type (might be due to invalid IL or missing references)
		//IL_02d5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0304: Unknown result type (might be due to invalid IL or missing references)
		if ((!GatherBuddy.Config.WriteCoordinates && !GatherBuddy.Config.UseCoordinates) || _location == null || _location.IntegralXCoord == 100 || _location.IntegralYCoord == 100)
		{
			return;
		}
		AgentMap* ptr = AgentMap.Instance();
		Communicator.PrintCoordinates(SeStringBuilderExtension.AddFullMapLink(new SeStringBuilder(), _location.Name, _location.Territory, (float)_location.IntegralXCoord / 100f, (float)_location.IntegralYCoord / 100f).BuiltString);
		if (ptr == null)
		{
			return;
		}
		if (GatherBuddy.Config.UseFlag)
		{
			Maps.SetFlagMarker(ptr, _location);
		}
		if (GatherBuddy.Config.UseCoordinates)
		{
			(uint, uint) tuple = GatherBuddy.GameData.GatheringIcons[_location.GatheringType];
			((AgentMap)ptr).TempMapMarkerCount = 0;
			int num = Maps.IntegerToInternal(_location.IntegralXCoord, _location.Territory.SizeFactor);
			TerritoryType data = _location.Territory.Data;
			Map? valueNullable = ((TerritoryType)(ref data)).Map.ValueNullable;
			short? obj;
			Map valueOrDefault;
			if (!valueNullable.HasValue)
			{
				obj = null;
			}
			else
			{
				valueOrDefault = valueNullable.GetValueOrDefault();
				obj = ((Map)(ref valueOrDefault)).OffsetX;
			}
			int valueOrDefault2 = (num - obj).GetValueOrDefault();
			int num2 = Maps.IntegerToInternal(_location.IntegralYCoord, _location.Territory.SizeFactor);
			data = _location.Territory.Data;
			valueNullable = ((TerritoryType)(ref data)).Map.ValueNullable;
			short? obj2;
			if (!valueNullable.HasValue)
			{
				obj2 = null;
			}
			else
			{
				valueOrDefault = valueNullable.GetValueOrDefault();
				obj2 = ((Map)(ref valueOrDefault)).OffsetY;
			}
			((AgentMap)ptr).AddGatheringTempMarker(valueOrDefault2, (num2 - obj2).GetValueOrDefault(), (int)_location.Radius, tuple.Item1, 4u, _item?.Name[GatherBuddy.Language] ?? _location.Name);
			data = _location.Territory.Data;
			((AgentMap)ptr).OpenMap(((TerritoryType)(ref data)).Map.RowId, _location.Territory.Id, _item?.Name[GatherBuddy.Language] ?? _location.Name, (MapType)2);
		}
	}

	private void DoAdditionalInfo()
	{
		Communicator.PrintUptime(_uptime);
	}

	private void DoWaymarks()
	{
		uint territory;
		WaymarkSet markers;
		if (GatherBuddy.Config.PlaceCustomWaymarks && _location != null)
		{
			territory = _location.Territory.Id;
			markers = _location.Markers;
			if (Dalamud.ClientState.TerritoryType == territory)
			{
				GatherBuddy.WaymarkManager.SetWaymarks(in markers);
				return;
			}
			DateTime.UtcNow.AddSeconds(30.0);
			Dalamud.ClientState.TerritoryChanged += DoWaymarkOnArrival;
		}
		void DoWaymarkOnArrival(ushort t)
		{
			if (territory == t)
			{
				GatherBuddy.WaymarkManager.SetWaymarks(in markers);
			}
			Dalamud.ClientState.TerritoryChanged -= DoWaymarkOnArrival;
		}
	}

	public bool DoCommand(string argument)
	{
		if (Dalamud.Objects.LocalPlayer == null || Dalamud.Conditions[(ConditionFlag)45])
		{
			return true;
		}
		switch (argument)
		{
		case "identify":
			DoIdentify();
			FindClosestLocation();
			CheckVisitedLocations();
			return true;
		case "mapmarker":
			DoMapFlag();
			return true;
		case "gearchange":
			DoGearChange();
			return true;
		case "teleport":
			DoTeleport();
			return true;
		case "information":
			DoAdditionalInfo();
			return true;
		case "waymarks":
			DoWaymarks();
			return true;
		case "auto":
			GatherBuddy.AutoGather.Enabled = !GatherBuddy.AutoGather.Enabled;
			Communicator.Print(GatherBuddy.AutoGather.Enabled ? "Auto-gathering enabled." : "Auto-gathering disabled.");
			return true;
		case "auto on":
			GatherBuddy.AutoGather.Enabled = true;
			Communicator.Print("Auto-gathering enabled.");
			return true;
		case "auto off":
			GatherBuddy.AutoGather.Enabled = false;
			Communicator.Print("Auto-gathering disabled.");
			return true;
		default:
			return false;
		}
	}

	public void GatherLocation(ILocation location)
	{
		_identifyType = IdentifyType.None;
		_name = string.Empty;
		_item = null;
		_gatheringType = location.GatheringType.ToGroup();
		_location = location;
		if (location is GatheringNode gatheringNode)
		{
			_uptime = gatheringNode.Times.NextUptime(GatherBuddy.Time.ServerTime);
		}
		else
		{
			_uptime = TimeInterval.Always;
		}
		_macroManager.Execute();
	}

	public void GatherItem(IGatherable? item, GatheringType? type = null)
	{
		if (item != null)
		{
			_identifyType = IdentifyType.None;
			_name = string.Empty;
			_item = item;
			_location = null;
			_gatheringType = type?.ToGroup();
			_uptime = TimeInterval.Always;
			_macroManager.Execute();
		}
	}

	public void GatherFishByName(string fishName)
	{
		if (fishName.Length != 0)
		{
			_identifyType = IdentifyType.Fish;
			_name = fishName.ToLowerInvariant();
			_item = null;
			_location = null;
			_gatheringType = null;
			_uptime = TimeInterval.Always;
			_macroManager.Execute();
		}
	}

	public void GatherItemByName(string itemName, GatheringType? type = null)
	{
		if (itemName.Length != 0)
		{
			_identifyType = IdentifyType.Item;
			_name = itemName.ToLowerInvariant();
			_item = null;
			_location = null;
			_gatheringType = type;
			_uptime = TimeInterval.Always;
			_macroManager.Execute();
		}
	}

	public static void TeleportToAetheryte(Aetheryte aetheryte)
	{
		if (aetheryte.Id != 0)
		{
			Teleporter.Teleport(aetheryte.Id);
		}
	}

	public static void TeleportToTerritory(Territory territory)
	{
		if (territory.Aetherytes.Count == 0)
		{
			Communicator.PrintError(string.Empty, territory.Name, GatherBuddy.Config.SeColorArguments, " has no valid aetheryte.");
			return;
		}
		Aetheryte aetheryte = territory.Aetherytes.FirstOrDefault((Aetheryte a) => Teleporter.IsAttuned(a.Id));
		if (aetheryte == null)
		{
			Communicator.PrintError("Not attuned to any aetheryte in ", territory.Name, GatherBuddy.Config.SeColorArguments, ".");
		}
		else
		{
			Teleporter.TeleportUnchecked(aetheryte.Id);
		}
	}
}
