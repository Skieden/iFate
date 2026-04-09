using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using GatherBuddy.Alarms;
using GatherBuddy.Classes;
using GatherBuddy.GatherGroup;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using Newtonsoft.Json;

namespace GatherBuddy.AutoGather.Lists;

public class AutoGatherList
{
	public struct Config
	{
		public const byte CurrentVersion = 5;

		public uint[] ItemIds;

		public Dictionary<uint, uint> Quantities;

		public Dictionary<uint, uint> PrefferedLocations;

		public Dictionary<uint, bool> EnabledItems;

		public string Name;

		public string Description;

		public string FolderPath;

		public int Order;

		public bool Enabled;

		public bool Fallback;

		public Config(AutoGatherList list)
		{
			ItemIds = list.Items.Select((IGatherable i) => i.ItemId).ToArray();
			Quantities = list.Quantities.ToDictionary<KeyValuePair<IGatherable, uint>, uint, uint>((KeyValuePair<IGatherable, uint> v) => v.Key.ItemId, (KeyValuePair<IGatherable, uint> v) => v.Value);
			PrefferedLocations = list.PreferredLocations.ToDictionary<KeyValuePair<IGatherable, ILocation>, uint, uint>((KeyValuePair<IGatherable, ILocation> v) => v.Key.ItemId, (KeyValuePair<IGatherable, ILocation> v) => v.Value.Id);
			EnabledItems = list.EnabledItems.ToDictionary<KeyValuePair<IGatherable, bool>, uint, bool>((KeyValuePair<IGatherable, bool> v) => v.Key.ItemId, (KeyValuePair<IGatherable, bool> v) => v.Value);
			Name = list.Name;
			Description = list.Description;
			FolderPath = list.FolderPath;
			Order = list.Order;
			Enabled = list.Enabled;
			Fallback = list.Fallback;
		}

		internal readonly string ToBase64()
		{
			string s = JsonConvert.SerializeObject((object)this);
			return Functions.CompressedBase64(((IEnumerable<byte>)Encoding.UTF8.GetBytes(s)).Prepend((byte)5).ToArray());
		}

		internal static bool FromBase64(string data, out Config cfg)
		{
			cfg = default(Config);
			try
			{
				byte[] array = Functions.DecompressedBase64(data);
				if (array.Length == 0 || (array[0] != 5 && array[0] != 4))
				{
					return false;
				}
				Encoding uTF = Encoding.UTF8;
				Span<byte> span = array.AsSpan();
				string text = uTF.GetString(span.Slice(1, span.Length - 1));
				cfg = JsonConvert.DeserializeObject<Config>(text);
				if (cfg.ItemIds == null || cfg.Name == null || cfg.Description == null || cfg.Quantities == null || cfg.PrefferedLocations == null)
				{
					return false;
				}
				ref string folderPath = ref cfg.FolderPath;
				if (folderPath == null)
				{
					folderPath = string.Empty;
				}
				return true;
			}
			catch (Exception)
			{
				return false;
			}
		}
	}

	private List<IGatherable> items = new List<IGatherable>();

	private Dictionary<IGatherable, uint> quantities = new Dictionary<IGatherable, uint>();

	private Dictionary<IGatherable, ILocation> preferredLocations = new Dictionary<IGatherable, ILocation>();

	private Dictionary<IGatherable, bool> enabledItems = new Dictionary<IGatherable, bool>();

	public ReadOnlyCollection<IGatherable> Items => items.AsReadOnly();

	public ReadOnlyDictionary<IGatherable, uint> Quantities => quantities.AsReadOnly();

	public ReadOnlyDictionary<IGatherable, ILocation> PreferredLocations => preferredLocations.AsReadOnly();

	public ReadOnlyDictionary<IGatherable, bool> EnabledItems => enabledItems.AsReadOnly();

	public string Name { get; set; } = string.Empty;

	public string Description { get; set; } = string.Empty;

	public string FolderPath { get; set; } = string.Empty;

	public int Order { get; set; }

	public bool Enabled { get; set; }

	public bool Fallback { get; set; }

	public AutoGatherList Clone()
	{
		return new AutoGatherList
		{
			items = new List<IGatherable>(items),
			quantities = new Dictionary<IGatherable, uint>(quantities),
			preferredLocations = new Dictionary<IGatherable, ILocation>(preferredLocations),
			enabledItems = new Dictionary<IGatherable, bool>(enabledItems),
			Name = Name,
			Description = Description,
			FolderPath = FolderPath,
			Order = Order,
			Enabled = false,
			Fallback = Fallback
		};
	}

	public bool Add(IGatherable item, uint quantity = 1u)
	{
		if (quantities.ContainsKey(item))
		{
			return false;
		}
		items.Add(item);
		quantities[item] = NormalizeQuantity(item, quantity);
		enabledItems[item] = true;
		return true;
	}

	public void RemoveAt(int index)
	{
		IGatherable key = items[index];
		enabledItems.Remove(key);
		quantities.Remove(key);
		preferredLocations.Remove(key);
		items.RemoveAt(index);
	}

	public bool Replace(int index, IGatherable item)
	{
		if (quantities.ContainsKey(item))
		{
			return false;
		}
		IGatherable gatherable = items[index];
		quantities.Remove(gatherable, out var value);
		enabledItems.Remove(gatherable, out var value2);
		if (gatherable is Gatherable key)
		{
			preferredLocations.Remove(key);
		}
		items[index] = item;
		quantities[item] = NormalizeQuantity(item, value);
		enabledItems[item] = value2;
		return true;
	}

	public bool Move(int from, int to)
	{
		return Functions.Move(items, from, to);
	}

	public bool SetQuantity(IGatherable item, uint quantity)
	{
		if (quantities.TryGetValue(item, out var value))
		{
			quantity = NormalizeQuantity(item, quantity);
			if (value != quantity)
			{
				quantities[item] = quantity;
				return true;
			}
		}
		return false;
	}

	public bool SetEnabled(IGatherable item, bool enabled)
	{
		if (enabledItems.TryGetValue(item, out var value) && value != enabled)
		{
			enabledItems[item] = enabled;
			return true;
		}
		return false;
	}

	private static uint NormalizeQuantity(IGatherable item, uint quantity)
	{
		if (quantity < 1)
		{
			quantity = 1u;
		}
		if (quantity > 999999)
		{
			quantity = 999999u;
		}
		return quantity;
	}

	public bool SetPreferredLocation(IGatherable item, ILocation? location)
	{
		if (quantities.ContainsKey(item) && preferredLocations.GetValueOrDefault(item) != location)
		{
			if (location == null)
			{
				preferredLocations.Remove(item);
			}
			else
			{
				preferredLocations[item] = location;
			}
			return true;
		}
		return false;
	}

	public bool HasItems()
	{
		if (Enabled)
		{
			return Items.Count > 0;
		}
		return false;
	}

	public static bool FromConfig(Config cfg, out AutoGatherList list)
	{
		uint[] itemIds;
		if (cfg.EnabledItems == null || cfg.EnabledItems.Count == 0)
		{
			cfg.EnabledItems = new Dictionary<uint, bool>(cfg.ItemIds.Length);
			itemIds = cfg.ItemIds;
			foreach (uint key in itemIds)
			{
				cfg.EnabledItems[key] = true;
			}
		}
		list = new AutoGatherList
		{
			Name = cfg.Name,
			Description = cfg.Description,
			FolderPath = (cfg.FolderPath ?? string.Empty),
			Order = cfg.Order,
			Enabled = cfg.Enabled,
			Fallback = cfg.Fallback,
			items = new List<IGatherable>(cfg.ItemIds.Length),
			quantities = new Dictionary<IGatherable, uint>(cfg.ItemIds.Length),
			preferredLocations = new Dictionary<IGatherable, ILocation>(cfg.PrefferedLocations.Count),
			enabledItems = new Dictionary<IGatherable, bool>(cfg.EnabledItems.Count)
		};
		bool flag = false;
		itemIds = cfg.ItemIds;
		foreach (uint key2 in itemIds)
		{
			IGatherable gatherable;
			if (GatherBuddy.GameData.Gatherables.TryGetValue(key2, out Gatherable value))
			{
				gatherable = value;
			}
			else
			{
				if (!GatherBuddy.GameData.Fishes.TryGetValue(key2, out Fish value2))
				{
					continue;
				}
				gatherable = value2;
			}
			uint valueOrDefault;
			if (!list.Add(gatherable, valueOrDefault = cfg.Quantities.GetValueOrDefault(gatherable.ItemId)))
			{
				continue;
			}
			flag |= list.quantities[gatherable] != valueOrDefault;
			if (cfg.PrefferedLocations.TryGetValue(key2, out var locId))
			{
				ILocation location = gatherable.Locations.FirstOrDefault((ILocation n) => n.Id == locId);
				if (location != null)
				{
					list.SetPreferredLocation(gatherable, location);
				}
				else
				{
					flag = true;
				}
			}
			if (cfg.EnabledItems.TryGetValue(key2, out var value3))
			{
				list.SetEnabled(gatherable, value3);
			}
		}
		return flag;
	}

	public AutoGatherList()
	{
	}

	public AutoGatherList(TimedGroup group)
	{
		Name = group.Name;
		Description = group.Description;
		foreach (Gatherable item in group.Nodes.Select((TimedGroupNode n) => n.Item).OfType<Gatherable>())
		{
			Add(item);
		}
	}

	public AutoGatherList(AlarmGroup group)
	{
		Name = group.Name;
		Description = group.Description;
		foreach (Gatherable item in group.Alarms.Select((Alarm n) => n.Item).OfType<Gatherable>())
		{
			Add(item);
		}
	}
}
