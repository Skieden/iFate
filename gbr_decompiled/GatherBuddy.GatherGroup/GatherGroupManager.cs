using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface.ImGuiNotification;
using ElliLib.Log;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using Newtonsoft.Json;

namespace GatherBuddy.GatherGroup;

public class GatherGroupManager
{
	public const string FileName = "gather_groups.json";

	public SortedList<string, TimedGroup> Groups { get; init; } = new SortedList<string, TimedGroup>();

	public TimedGroup? this[string value]
	{
		get
		{
			if (!TryGetValue(value, out TimedGroup ret))
			{
				return null;
			}
			return ret;
		}
	}

	public bool TryGetValue(string value, out TimedGroup ret)
	{
		return Groups.TryGetValue(value.ToLowerInvariant().Trim(), out ret);
	}

	public SeString CreateHelp()
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Expected O, but got Unknown
		SeStringBuilder val = new SeStringBuilder();
		val.AddText("Please use with ").ColoredText("/gathergroup ", GatherBuddy.Config.SeColorCommands).ColoredText("[Name] ", GatherBuddy.Config.SeColorNames)
			.ColoredText("[optional: Eorzea Minute Offset]\n", GatherBuddy.Config.SeColorArguments)
			.AddText("Available groups are:\n");
		foreach (TimedGroup value in Groups.Values)
		{
			val.ColoredText("          " + value.Name, GatherBuddy.Config.SeColorNames).AddText(" - " + value.Description + "\n");
		}
		return val.BuiltString;
	}

	public bool AddGroup(string name, TimedGroup group)
	{
		string text = name.ToLowerInvariant().Trim();
		if (text.Length == 0 || Groups.ContainsKey(text))
		{
			return false;
		}
		Groups.Add(text, group);
		return true;
	}

	public bool ChangeDescription(TimedGroup group, string description)
	{
		if (group.Description == description)
		{
			return false;
		}
		group.Description = description;
		return true;
	}

	public bool RenameGroup(TimedGroup group, string newName)
	{
		if (newName == group.Name)
		{
			return false;
		}
		string text = newName.ToLowerInvariant().Trim();
		if (text.Length == 0 || Groups.ContainsKey(text))
		{
			return false;
		}
		RemoveGroup(group);
		group.Name = newName;
		Groups.Add(text, group);
		return true;
	}

	public bool RemoveGroup(TimedGroup group)
	{
		return Groups.Remove(group.Name.ToLowerInvariant().Trim());
	}

	public bool ChangeGroupNodeLocation(TimedGroup group, int idx, ILocation? location)
	{
		if (group.Nodes[idx].PreferLocation == location || (location != null && !location.Gatherables.Contains(group.Nodes[idx].Item)))
		{
			return false;
		}
		group.Nodes[idx].PreferLocation = location;
		return true;
	}

	public bool ChangeGroupNode(TimedGroup group, int idx, IGatherable? item, int? start, int? end, string? annotation, bool delete)
	{
		if (idx < 0 || group.Nodes.Count < idx)
		{
			return false;
		}
		if (delete)
		{
			if (idx == group.Nodes.Count)
			{
				return false;
			}
			group.Nodes.RemoveAt(idx);
			return true;
		}
		if (group.Nodes.Count == idx && item != null && !delete)
		{
			TimedGroupNode item2 = new TimedGroupNode(item)
			{
				EorzeaStartMinute = (start.HasValue ? Math.Clamp(start.Value, 0, 1439) : 0),
				EorzeaEndMinute = (end.HasValue ? Math.Clamp(end.Value, 0, 1439) : 0),
				Annotation = (annotation ?? string.Empty)
			};
			group.Nodes.Add(item2);
			return true;
		}
		bool result = false;
		TimedGroupNode timedGroupNode = group.Nodes[idx];
		if (item != null)
		{
			if (timedGroupNode.Item != item)
			{
				result = true;
			}
			timedGroupNode.Item = item;
			if (timedGroupNode.PreferLocation != null && !timedGroupNode.PreferLocation.Gatherables.Contains<IGatherable>(item))
			{
				timedGroupNode.PreferLocation = null;
			}
		}
		if (start.HasValue)
		{
			start = Math.Clamp(start.Value, 0, 1439);
			if (start.Value != timedGroupNode.EorzeaStartMinute)
			{
				result = true;
			}
			timedGroupNode.EorzeaStartMinute = start.Value;
		}
		if (end.HasValue)
		{
			end = Math.Clamp(end.Value, 0, 1439);
			if (end.Value != timedGroupNode.EorzeaEndMinute)
			{
				result = true;
			}
			timedGroupNode.EorzeaEndMinute = end.Value;
		}
		if (annotation != null)
		{
			if (annotation != timedGroupNode.Annotation)
			{
				result = true;
			}
			timedGroupNode.Annotation = annotation;
		}
		return result;
	}

	public void MoveNode(TimedGroup group, int idx1, int idx2)
	{
		if (Functions.Move(group.Nodes, idx1, idx2))
		{
			Save();
		}
	}

	public void Save()
	{
		FileInfo fileInfo = Functions.ObtainSaveFile("gather_groups.json");
		if (fileInfo == null)
		{
			return;
		}
		try
		{
			string contents = JsonConvert.SerializeObject((object)Groups.Values.Select((TimedGroup g) => g.ToConfig()), (Formatting)1);
			File.WriteAllText(fileInfo.FullName, contents);
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(40, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Could not write gather groups to file ");
				builder.AppendFormatted(fileInfo.FullName);
				builder.AppendLiteral(":\n");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
		}
	}

	public bool SetDefaults(bool restore = false)
	{
		bool result = false;
		foreach (TimedGroup.Config defaultGroup in GroupData.DefaultGroups)
		{
			string key = defaultGroup.Name.ToLowerInvariant().Trim();
			if (Groups.ContainsKey(key))
			{
				if (!restore)
				{
					continue;
				}
				Groups.Remove(key);
			}
			TimedGroup.FromConfig(defaultGroup, out TimedGroup group);
			Groups.Add(key, group);
			result = true;
		}
		return result;
	}

	public static GatherGroupManager Load()
	{
		//IL_014d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0152: Unknown result type (might be due to invalid IL or missing references)
		//IL_015d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0168: Unknown result type (might be due to invalid IL or missing references)
		//IL_0173: Unknown result type (might be due to invalid IL or missing references)
		//IL_017f: Expected O, but got Unknown
		GatherGroupManager gatherGroupManager = new GatherGroupManager();
		FileInfo fileInfo = Functions.ObtainSaveFile("gather_groups.json");
		if (fileInfo == null || !fileInfo.Exists)
		{
			gatherGroupManager.SetDefaults();
			gatherGroupManager.Save();
			return gatherGroupManager;
		}
		bool isEnabled;
		try
		{
			List<TimedGroup.Config> list = JsonConvert.DeserializeObject<List<TimedGroup.Config>>(File.ReadAllText(fileInfo.FullName));
			bool flag = false;
			foreach (TimedGroup.Config item in list)
			{
				if (!TimedGroup.FromConfig(item, out TimedGroup group))
				{
					Logger log = GatherBuddy.Log;
					Logger logger = log;
					Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(39, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder.AppendLiteral("Invalid items in gather group ");
						builder.AppendFormatted(group.Name);
						builder.AppendLiteral(" skipped.");
					}
					logger.Error(builder);
					flag = true;
				}
				string text = group.Name.ToLowerInvariant().Trim();
				if (text.Length == 0)
				{
					flag = true;
					GatherBuddy.Log.Error("Gather group without name found, skipping.");
				}
				else if (!gatherGroupManager.Groups.TryAdd(text, group))
				{
					flag = true;
					Logger log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(70, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("Multiple gather groups with the same name ");
						builder2.AppendFormatted(text);
						builder2.AppendLiteral(" found, skipping later ones.");
					}
					logger2.Error(builder2);
				}
			}
			if (flag)
			{
				Dalamud.Notifications.AddNotification(new Notification
				{
					Title = "GatherBuddy Error",
					Content = "Failed to load some gather groups. See the plugin log for more details. This is not saved, if it keeps happening you need to manually change an Gather Group to cause a save.",
					MinimizedText = "Failed to load gather groups.",
					Type = (NotificationType)3
				});
			}
			if (gatherGroupManager.SetDefaults() && !flag)
			{
				gatherGroupManager.Save();
			}
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			Logger logger3 = log;
			Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(29, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder3.AppendLiteral("Error loading gather groups:\n");
				builder3.AppendFormatted(t);
			}
			logger3.Error(builder3);
			gatherGroupManager.Groups.Clear();
			gatherGroupManager.SetDefaults();
			gatherGroupManager.Save();
		}
		return gatherGroupManager;
	}
}
