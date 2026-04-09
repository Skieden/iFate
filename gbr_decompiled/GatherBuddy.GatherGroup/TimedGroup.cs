using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GatherBuddy.Plugin;
using Newtonsoft.Json;

namespace GatherBuddy.GatherGroup;

public class TimedGroup
{
	internal struct Config
	{
		public const byte CurrentVersion = 1;

		public string Name;

		public string Description;

		public TimedGroupNode.Config[] Nodes;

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
				if (cfg.Nodes == null || cfg.Name == null || cfg.Description == null)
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

	public string Name { get; set; }

	public string Description { get; set; } = string.Empty;

	public List<TimedGroupNode> Nodes { get; init; } = new List<TimedGroupNode>();

	public TimedGroup(string name)
	{
		Name = name;
	}

	public TimedGroupNode? CurrentNode(uint eorzeaMinuteOfDay)
	{
		return Nodes.FirstOrDefault((TimedGroupNode node) => node.IsUp(eorzeaMinuteOfDay));
	}

	public TimedGroup Clone(string newName)
	{
		return new TimedGroup(newName)
		{
			Description = Description,
			Nodes = Nodes.Select((TimedGroupNode n) => n.Clone()).ToList()
		};
	}

	internal static bool FromConfig(Config cfg, out TimedGroup group)
	{
		group = new TimedGroup(cfg.Name)
		{
			Description = cfg.Description
		};
		bool result = true;
		TimedGroupNode.Config[] nodes = cfg.Nodes;
		for (int i = 0; i < nodes.Length; i++)
		{
			if (!TimedGroupNode.FromConfig(nodes[i], out TimedGroupNode timedGroupNode))
			{
				result = false;
			}
			else
			{
				group.Nodes.Add(timedGroupNode);
			}
		}
		return result;
	}

	internal Config ToConfig()
	{
		return new Config
		{
			Name = Name,
			Description = Description,
			Nodes = Nodes.Select((TimedGroupNode n) => n.ToConfig()).ToArray()
		};
	}
}
