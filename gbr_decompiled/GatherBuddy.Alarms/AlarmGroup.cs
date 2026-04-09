using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GatherBuddy.GatherGroup;
using GatherBuddy.GatherHelper;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using Newtonsoft.Json;

namespace GatherBuddy.Alarms;

public class AlarmGroup
{
	internal struct Config
	{
		public const byte CurrentVersion = 1;

		public string Name { get; set; }

		public string Description { get; set; }

		public IEnumerable<Alarm.Config> Alarms { get; set; }

		public bool Enabled { get; set; }

		public Config(AlarmGroup group)
		{
			Name = group.Name;
			Description = group.Description;
			Enabled = group.Enabled;
			Alarms = group.Alarms.Select((Alarm a) => new Alarm.Config(a));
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
				if (cfg.Alarms == null || cfg.Name == null || cfg.Description == null)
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

	public string Name { get; set; } = string.Empty;

	public string Description { get; set; } = string.Empty;

	public List<Alarm> Alarms { get; set; } = new List<Alarm>();

	public bool Enabled { get; set; }

	public AlarmGroup()
	{
	}

	public AlarmGroup Clone()
	{
		return new AlarmGroup
		{
			Name = Name,
			Description = Description,
			Alarms = Alarms.Select((Alarm a) => a.Clone()).ToList(),
			Enabled = false
		};
	}

	public AlarmGroup(TimedGroup group)
	{
		Name = group.Name;
		Description = group.Description;
		Alarms = new List<Alarm>(group.Nodes.Count);
		foreach (TimedGroupNode node in group.Nodes.Where((TimedGroupNode n) => n.Item.InternalLocationId > 0))
		{
			if (!Alarms.Any((Alarm a) => a.Item.ItemId == node.Item.ItemId && a.PreferLocation == node.PreferLocation))
			{
				Alarms.Add(new Alarm(node.Item)
				{
					Enabled = true,
					Name = node.Annotation,
					PreferLocation = node.PreferLocation,
					PrintMessage = true
				});
			}
		}
	}

	public AlarmGroup(GatherWindowPreset preset)
	{
		Name = preset.Name;
		Description = preset.Description;
		Alarms = (from i in preset.Items
			where i.InternalLocationId > 0
			select new Alarm(i)
			{
				Enabled = true,
				Name = string.Empty,
				PrintMessage = true
			}).ToList();
	}
}
