using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dalamud.Interface.ImGuiNotification;
using ElliLib.Extensions;
using ElliLib.Log;
using GatherBuddy.Alarms;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.Time;
using Newtonsoft.Json;

namespace GatherBuddy.GatherHelper;

public class GatherWindowManager : IDisposable
{
	public const string FileName = "gather_window.json";

	public List<GatherWindowPreset> Presets = new List<GatherWindowPreset>();

	public List<IGatherable> ActiveItems = new List<IGatherable>();

	public List<IGatherable> SortedItems = new List<IGatherable>();

	private readonly AlarmManager _alarms;

	private bool _sortDirty = true;

	public GatherWindowManager(AlarmManager alarms)
	{
		_alarms = alarms;
		GatherBuddy.UptimeManager.UptimeChange += OnUptimeChange;
		SetShowGatherWindowAlarms(GatherBuddy.Config.ShowGatherWindowAlarms);
	}

	public void SetShowGatherWindowAlarms(bool value)
	{
		if (value)
		{
			_alarms.ActiveAlarmsChanged += OnActiveAlarmsChange;
		}
		else
		{
			_alarms.ActiveAlarmsChanged -= OnActiveAlarmsChange;
		}
		SetActiveItems();
	}

	public void Dispose()
	{
		GatherBuddy.UptimeManager.UptimeChange -= OnUptimeChange;
	}

	private void OnUptimeChange(IGatherable item)
	{
		_sortDirty = true;
	}

	private void OnActiveAlarmsChange()
	{
		SetActiveItems();
	}

	public void SetActiveItems()
	{
		ActiveItems.Clear();
		foreach (IGatherable item in from i in Presets.Where((GatherWindowPreset p) => p.Enabled).SelectMany((GatherWindowPreset p) => p.Items)
			where !ActiveItems.Contains(i)
			select i)
		{
			ActiveItems.Add(item);
		}
		if (GatherBuddy.Config.ShowGatherWindowAlarms && GatherBuddy.Config.AlarmsEnabled)
		{
			foreach (IGatherable item2 in from a in _alarms.ActiveAlarms
				select a.Item1.Item into i
				where !ActiveItems.Contains(i)
				select i)
			{
				ActiveItems.Add(item2);
			}
		}
		SortedItems.Clear();
		SortedItems.InsertRange(0, ActiveItems);
		_sortDirty = true;
	}

	public IList<IGatherable> GetList()
	{
		if (!GatherBuddy.Config.SortGatherWindowByUptime)
		{
			return ActiveItems;
		}
		if (_sortDirty)
		{
			SortedItems.StableSort((IGatherable lhs, IGatherable rhs) => GatherBuddy.UptimeManager.BestLocation(lhs).Interval.Compare(GatherBuddy.UptimeManager.BestLocation(rhs).Interval));
		}
		return SortedItems;
	}

	public void Save()
	{
		FileInfo fileInfo = Functions.ObtainSaveFile("gather_window.json");
		if (fileInfo == null)
		{
			return;
		}
		try
		{
			string contents = JsonConvert.SerializeObject((object)Presets.Select((GatherWindowPreset p) => new GatherWindowPreset.Config(p)), (Formatting)1);
			File.WriteAllText(fileInfo.FullName, contents);
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(38, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Error serializing gather window data:\n");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
		}
	}

	public static GatherWindowManager Load(AlarmManager alarms)
	{
		//IL_0089: Unknown result type (might be due to invalid IL or missing references)
		//IL_008e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00af: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bb: Expected O, but got Unknown
		GatherWindowManager gatherWindowManager = new GatherWindowManager(alarms);
		FileInfo fileInfo = Functions.ObtainSaveFile("gather_window.json");
		if (fileInfo == null || !fileInfo.Exists)
		{
			gatherWindowManager.Save();
			return gatherWindowManager;
		}
		try
		{
			GatherWindowPreset.Config[] array = JsonConvert.DeserializeObject<GatherWindowPreset.Config[]>(File.ReadAllText(fileInfo.FullName));
			gatherWindowManager.Presets.Capacity = array.Length;
			bool flag = false;
			GatherWindowPreset.Config[] array2 = array;
			foreach (GatherWindowPreset.Config cfg in array2)
			{
				flag |= GatherWindowPreset.FromConfig(cfg, out GatherWindowPreset ret);
				gatherWindowManager.Presets.Add(ret);
			}
			if (flag)
			{
				Dalamud.Notifications.AddNotification(new Notification
				{
					Title = "GatherBuddy Error",
					Content = "Failed to load some gather window presets. See the plugin log for more details. This is not saved, if it keeps happening you need to manually change a preset to cause a save.",
					MinimizedText = "Failed to load gather window presets.",
					Type = (NotificationType)3
				});
			}
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(40, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Error deserializing gather window data:\n");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
			gatherWindowManager.Save();
		}
		gatherWindowManager.SetActiveItems();
		return gatherWindowManager;
	}

	public void AddPreset(GatherWindowPreset preset)
	{
		Presets.Add(preset);
		Save();
		if (preset.HasItems())
		{
			SetActiveItems();
		}
	}

	public void DeletePreset(int idx)
	{
		if (idx >= 0 && idx < Presets.Count)
		{
			bool num = Presets[idx].HasItems();
			Presets.RemoveAt(idx);
			Save();
			if (num)
			{
				SetActiveItems();
			}
		}
	}

	public void MovePreset(int idx1, int idx2)
	{
		if (Functions.Move(Presets, idx1, idx2))
		{
			Save();
		}
	}

	public void ChangeName(GatherWindowPreset preset, string newName)
	{
		if (!(newName == preset.Name))
		{
			preset.Name = newName;
			Save();
		}
	}

	public void ChangeDescription(GatherWindowPreset preset, string newDescription)
	{
		if (!(newDescription == preset.Description))
		{
			preset.Description = newDescription;
			Save();
		}
	}

	public void TogglePreset(GatherWindowPreset preset)
	{
		preset.Enabled = !preset.Enabled;
		Save();
		if (preset.Items.Count > 0)
		{
			SetActiveItems();
		}
	}

	public void AddItem(GatherWindowPreset preset, IGatherable item)
	{
		if (preset.Add(item))
		{
			Save();
			if (preset.Enabled)
			{
				SetActiveItems();
			}
		}
	}

	public void RemoveItem(GatherWindowPreset preset, int idx)
	{
		if (idx >= 0 && idx < preset.Items.Count)
		{
			preset.Items.RemoveAt(idx);
			Save();
			if (preset.Enabled)
			{
				SetActiveItems();
			}
		}
	}

	public void ChangeItem(GatherWindowPreset preset, IGatherable item, int idx)
	{
		if (idx >= 0 && idx < preset.Items.Count && preset.Items[idx] != item)
		{
			preset.Items[idx] = item;
			Save();
			if (preset.Enabled)
			{
				SetActiveItems();
			}
		}
	}

	public void MoveItem(GatherWindowPreset preset, int idx1, int idx2)
	{
		if (Functions.Move(preset.Items, idx1, idx2))
		{
			Save();
			if (preset.Enabled)
			{
				SetActiveItems();
			}
		}
	}
}
