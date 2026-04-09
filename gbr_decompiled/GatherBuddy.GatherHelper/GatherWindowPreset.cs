using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GatherBuddy.Alarms;
using GatherBuddy.Classes;
using GatherBuddy.GatherGroup;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using Newtonsoft.Json;

namespace GatherBuddy.GatherHelper;

public class GatherWindowPreset
{
	public struct Config
	{
		public const byte CurrentVersion = 1;

		public uint[] ItemIds;

		public ObjectType[] ItemTypes;

		public string Name;

		public string Description;

		public bool Enabled;

		public Config(GatherWindowPreset preset)
		{
			ItemIds = preset.Items.Select((IGatherable i) => i.ItemId).ToArray();
			ItemTypes = preset.Items.Select((IGatherable i) => i.Type).ToArray();
			Name = preset.Name;
			Description = preset.Description;
			Enabled = preset.Enabled;
		}

		internal string ToBase64()
		{
			string s = JsonConvert.SerializeObject((object)this);
			return Functions.CompressedBase64(((IEnumerable<byte>)Encoding.UTF8.GetBytes(s)).Prepend((byte)1).ToArray());
		}

		internal static bool FromBase64(string data, out Config cfg)
		{
			cfg = default(Config);
			try
			{
				byte[] array = Functions.DecompressedBase64(data);
				if (array.Length == 0 || array[0] != 1)
				{
					return false;
				}
				Encoding uTF = Encoding.UTF8;
				Span<byte> span = array.AsSpan();
				string text = uTF.GetString(span.Slice(1, span.Length - 1));
				cfg = JsonConvert.DeserializeObject<Config>(text);
				if (cfg.ItemIds == null || cfg.ItemTypes == null || cfg.Name == null || cfg.Description == null)
				{
					return false;
				}
				return true;
			}
			catch (Exception)
			{
				return false;
			}
		}
	}

	public List<IGatherable> Items { get; init; } = new List<IGatherable>();

	public string Name { get; set; } = string.Empty;

	public string Description { get; set; } = string.Empty;

	public bool Enabled { get; set; }

	public GatherWindowPreset Clone()
	{
		return new GatherWindowPreset
		{
			Name = Name,
			Description = Description,
			Enabled = false,
			Items = Items.ToList()
		};
	}

	public bool Add(IGatherable item)
	{
		if (Items.Contains(item))
		{
			return false;
		}
		Items.Add(item);
		return true;
	}

	public bool HasItems()
	{
		if (Enabled)
		{
			return Items.Count > 0;
		}
		return false;
	}

	public static bool FromConfig(Config cfg, out GatherWindowPreset ret)
	{
		ret = new GatherWindowPreset
		{
			Name = cfg.Name,
			Description = cfg.Description,
			Enabled = cfg.Enabled
		};
		int num = Math.Min(cfg.ItemIds.Length, cfg.ItemTypes.Length);
		bool result = cfg.ItemIds.Length != cfg.ItemTypes.Length;
		for (int i = 0; i < num; i++)
		{
			Gatherable value;
			Fish value2;
			IGatherable gatherable = cfg.ItemTypes[i] switch
			{
				ObjectType.Gatherable => GatherBuddy.GameData.Gatherables.TryGetValue(cfg.ItemIds[i], out value) ? value : null, 
				ObjectType.Fish => GatherBuddy.GameData.Fishes.TryGetValue(cfg.ItemIds[i], out value2) ? value2 : null, 
				_ => null, 
			};
			if (gatherable == null)
			{
				result = true;
			}
			else if (!ret.Add(gatherable))
			{
				result = true;
			}
		}
		return result;
	}

	public GatherWindowPreset()
	{
	}

	public GatherWindowPreset(TimedGroup group)
	{
		Name = group.Name;
		Description = group.Description;
		Items = new List<IGatherable>(group.Nodes.Count);
		foreach (IGatherable item in group.Nodes.Select((TimedGroupNode n) => n.Item))
		{
			Add(item);
		}
	}

	public GatherWindowPreset(AlarmGroup group)
	{
		Name = group.Name;
		Description = group.Description;
		Items = new List<IGatherable>(group.Alarms.Count);
		foreach (IGatherable item in group.Alarms.Select((Alarm n) => n.Item))
		{
			Add(item);
		}
	}
}
