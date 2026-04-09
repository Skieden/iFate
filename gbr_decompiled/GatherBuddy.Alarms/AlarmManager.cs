using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Plugin.Services;
using ElliLib.Extensions;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.UI;
using GatherBuddy.Classes;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.Time;
using Newtonsoft.Json;

namespace GatherBuddy.Alarms;

public class AlarmManager : IDisposable
{
	private const string FileName = "alarms.json";

	internal bool Dirty = true;

	public List<AlarmGroup> Alarms { get; init; } = new List<AlarmGroup>();

	internal List<(Alarm, TimeStamp)> ActiveAlarms { get; init; } = new List<(Alarm, TimeStamp)>();

	public (Alarm, ILocation, TimeInterval)? LastItemAlarm { get; private set; }

	public (Alarm, ILocation, TimeInterval)? LastFishAlarm { get; private set; }

	public event Action? ActiveAlarmsChanged;

	public void ToggleAlarm(AlarmGroup group, int idx)
	{
		Alarm alarm = group.Alarms[idx];
		if (alarm.Enabled)
		{
			alarm.Enabled = false;
			if (group.Enabled)
			{
				RemoveActiveAlarm(alarm);
			}
		}
		else
		{
			alarm.Enabled = true;
			if (group.Enabled)
			{
				AddActiveAlarm(alarm);
			}
		}
		Save();
	}

	public void MoveAlarm(AlarmGroup group, int idx1, int idx2)
	{
		if (Functions.Move(group.Alarms, idx1, idx2))
		{
			Save();
		}
	}

	public void DeleteAlarm(AlarmGroup group, int idx)
	{
		Alarm alarm = group.Alarms[idx];
		if (group.Enabled && alarm.Enabled)
		{
			RemoveActiveAlarm(alarm);
		}
		group.Alarms.RemoveAt(idx);
		Save();
	}

	public void AddAlarm(AlarmGroup group, Alarm value)
	{
		group.Alarms.Add(value);
		if (group.Enabled && value.Enabled)
		{
			AddActiveAlarm(value);
			SetDirty();
		}
		Save();
	}

	public void ChangeAlarmName(AlarmGroup group, int idx, string name)
	{
		Alarm alarm = group.Alarms[idx];
		if (!(alarm.Name == name))
		{
			alarm.Name = name;
			Save();
		}
	}

	public void ChangeAlarmItem(AlarmGroup group, int idx, IGatherable item)
	{
		Alarm alarm = group.Alarms[idx];
		if (alarm.Item != item)
		{
			RemoveActiveAlarm(alarm);
			alarm.Item = item;
			if (alarm.PreferLocation != null && !alarm.PreferLocation.Gatherables.Contains(item))
			{
				alarm.PreferLocation = null;
			}
			if (group.Enabled && alarm.Enabled)
			{
				AddActiveAlarm(alarm);
			}
			Save();
		}
	}

	public void ChangeAlarmMessage(AlarmGroup group, int idx, bool printMessage)
	{
		Alarm alarm = group.Alarms[idx];
		if (alarm.PrintMessage != printMessage)
		{
			alarm.PrintMessage = printMessage;
			Save();
		}
	}

	public void ChangeAlarmSound(AlarmGroup group, int idx, Sounds soundId)
	{
		Alarm alarm = group.Alarms[idx];
		if (alarm.SoundId != soundId)
		{
			alarm.SoundId = soundId;
			Save();
		}
	}

	public void ChangeAlarmLocation(AlarmGroup group, int idx, ILocation? location)
	{
		Alarm alarm = group.Alarms[idx];
		if (alarm.PreferLocation != location)
		{
			RemoveActiveAlarm(alarm);
			alarm.PreferLocation = location;
			if (group.Enabled && alarm.Enabled)
			{
				AddActiveAlarm(alarm);
			}
			Save();
		}
	}

	public void ChangeAlarmOffset(AlarmGroup group, int idx, int secondOffset)
	{
		Alarm alarm = group.Alarms[idx];
		if (alarm.SecondOffset != secondOffset)
		{
			RemoveActiveAlarm(alarm);
			alarm.SecondOffset = secondOffset;
			if (group.Enabled && alarm.Enabled)
			{
				AddActiveAlarm(alarm);
			}
			Save();
		}
	}

	private void SortActiveAlarms()
	{
		if (Dirty)
		{
			ActiveAlarms.StableSort<(Alarm, TimeStamp)>(((Alarm, TimeStamp) a, (Alarm, TimeStamp) b) => a.Item2.CompareTo(b.Item2));
			Dirty = false;
		}
	}

	public void SetWeatherAlarm(Sounds sound)
	{
		if (GatherBuddy.Config.WeatherAlarm != sound)
		{
			if (GatherBuddy.Config.WeatherAlarm == Sounds.None)
			{
				GatherBuddy.Time.WeatherChanged += TriggerWeatherAlarm;
			}
			else if (sound == Sounds.None)
			{
				GatherBuddy.Time.WeatherChanged -= TriggerWeatherAlarm;
			}
			GatherBuddy.Config.WeatherAlarm = sound;
			GatherBuddy.Config.Save();
		}
	}

	public void SetHourAlarm(Sounds sound)
	{
		if (GatherBuddy.Config.HourAlarm != sound)
		{
			if (GatherBuddy.Config.HourAlarm == Sounds.None)
			{
				GatherBuddy.Time.HourChanged += TriggerHourAlarm;
			}
			else if (sound == Sounds.None)
			{
				GatherBuddy.Time.HourChanged -= TriggerHourAlarm;
			}
			GatherBuddy.Config.HourAlarm = sound;
			GatherBuddy.Config.Save();
		}
	}

	private static void TriggerWeatherAlarm()
	{
		UIGlobals.PlaySoundEffect((uint)GatherBuddy.Config.WeatherAlarm, (IntPtr)0, (IntPtr)0, (byte)0);
	}

	private static void TriggerHourAlarm()
	{
		UIGlobals.PlaySoundEffect((uint)GatherBuddy.Config.HourAlarm, (IntPtr)0, (IntPtr)0, (byte)0);
	}

	public static void PreviewAlarm(Sounds id)
	{
		UIGlobals.PlaySoundEffect((uint)id, (IntPtr)0, (IntPtr)0, (byte)0);
	}

	public void AddActiveAlarm(Alarm alarm, bool trigger = true)
	{
		if (ActiveAlarms.FindIndex(((Alarm, TimeStamp) a) => a.Item1 == alarm) < 0)
		{
			TimeInterval item = GetUptime(alarm).Item2;
			TimeStamp item2 = item.Start.AddSeconds(-alarm.SecondOffset);
			ActiveAlarms.Add((alarm, item2));
			Dirty = true;
			if (trigger)
			{
				this.ActiveAlarmsChanged?.Invoke();
			}
		}
	}

	public void RemoveActiveAlarm(Alarm alarm)
	{
		if (alarm == LastFishAlarm?.Item1)
		{
			LastFishAlarm = null;
		}
		if (alarm == LastItemAlarm?.Item1)
		{
			LastItemAlarm = null;
		}
		int num = ActiveAlarms.FindIndex(((Alarm, TimeStamp) a) => a.Item1 == alarm);
		if (num >= 0)
		{
			ActiveAlarms.RemoveAt(num);
			this.ActiveAlarmsChanged?.Invoke();
		}
	}

	public AlarmManager()
	{
		if (GatherBuddy.Config.WeatherAlarm != Sounds.None)
		{
			GatherBuddy.Time.WeatherChanged += TriggerWeatherAlarm;
		}
		if (GatherBuddy.Config.HourAlarm != Sounds.None)
		{
			GatherBuddy.Time.HourChanged += TriggerHourAlarm;
		}
	}

	public void Enable()
	{
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Expected O, but got Unknown
		if (!GatherBuddy.Config.AlarmsEnabled)
		{
			GatherBuddy.Config.AlarmsEnabled = true;
			GatherBuddy.Config.Save();
			SetActiveAlarms();
			Dalamud.Framework.Update += new OnUpdateDelegate(OnUpdate);
			Dalamud.ClientState.Login += OnLogin;
		}
	}

	internal void ForceEnable()
	{
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Expected O, but got Unknown
		if (GatherBuddy.Config.AlarmsEnabled)
		{
			SetActiveAlarms();
			Dalamud.ClientState.Login -= OnLogin;
			Dalamud.Framework.Update += new OnUpdateDelegate(OnUpdate);
		}
	}

	public void Disable()
	{
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Expected O, but got Unknown
		if (GatherBuddy.Config.AlarmsEnabled)
		{
			GatherBuddy.Config.AlarmsEnabled = false;
			GatherBuddy.Config.Save();
			Dalamud.Framework.Update -= new OnUpdateDelegate(OnUpdate);
			SetActiveAlarms();
			LastItemAlarm = null;
			LastFishAlarm = null;
		}
	}

	public void SetDirty()
	{
		Dirty = true;
	}

	public void Dispose()
	{
		Disable();
	}

	private void SetActiveAlarms()
	{
		ActiveAlarms.Clear();
		if (!GatherBuddy.Config.AlarmsEnabled)
		{
			this.ActiveAlarmsChanged?.Invoke();
			return;
		}
		foreach (Alarm item in from a in Alarms.Where((AlarmGroup g) => g.Enabled).SelectMany((AlarmGroup g) => g.Alarms)
			where a.Enabled
			select a)
		{
			AddActiveAlarm(item);
		}
		this.ActiveAlarmsChanged?.Invoke();
	}

	private void OnLogin()
	{
		SetActiveAlarms();
	}

	public static (ILocation, TimeInterval) GetUptime(Alarm alarm)
	{
		if (alarm.PreferLocation == null)
		{
			return GatherBuddy.UptimeManager.BestLocation(alarm.Item);
		}
		ILocation preferLocation = alarm.PreferLocation;
		if (!(preferLocation is GatheringNode gatheringNode))
		{
			if (preferLocation is FishingSpot fishingSpot && alarm.Item is Fish fish)
			{
				return (fishingSpot, GatherBuddy.UptimeManager.NextUptime(fish, fishingSpot.Territory, GatherBuddy.Time.ServerTime));
			}
			return (alarm.PreferLocation, TimeInterval.Never);
		}
		return (gatheringNode, gatheringNode.Times.NextUptime(GatherBuddy.Time.ServerTime));
	}

	public static (ILocation?, TimeInterval) GetUptime(Alarm alarm, TimeStamp now)
	{
		if (alarm.PreferLocation == null)
		{
			return GatherBuddy.UptimeManager.NextUptime(alarm.Item, now);
		}
		ILocation preferLocation = alarm.PreferLocation;
		if (!(preferLocation is GatheringNode gatheringNode))
		{
			if (preferLocation is FishingSpot fishingSpot && alarm.Item is Fish fish)
			{
				return (fishingSpot, GatherBuddy.UptimeManager.NextUptime(fish, fishingSpot.Territory, now));
			}
			return (alarm.PreferLocation, TimeInterval.Never);
		}
		return (gatheringNode, gatheringNode.Times.NextUptime(now));
	}

	public void OnUpdate(IFramework _)
	{
		TimeStamp serverTime = GatherBuddy.Time.ServerTime;
		if (LastFishAlarm.HasValue && LastFishAlarm.Value.Item3.End < serverTime)
		{
			LastFishAlarm = null;
		}
		if (LastItemAlarm.HasValue && LastItemAlarm.Value.Item3.End < serverTime)
		{
			LastItemAlarm = null;
		}
		if (ActiveAlarms.Count == 0 || Functions.BetweenAreas() || (GatherBuddy.Config.AlarmsOnlyWhenLoggedIn && !Dalamud.ClientState.IsLoggedIn) || (!GatherBuddy.Config.AlarmsInDuty && Functions.BoundByDuty()))
		{
			return;
		}
		SortActiveAlarms();
		(Alarm, TimeStamp) tuple = ActiveAlarms[0];
		var (alarm, _) = tuple;
		if (!(tuple.Item2 >= serverTime))
		{
			ILocation location;
			TimeInterval timeInterval;
			(location, timeInterval) = GetUptime(alarm);
			if (alarm.Item.Type == ObjectType.Fish)
			{
				LastFishAlarm = (alarm, location, timeInterval);
			}
			else if (alarm.Item.Type == ObjectType.Gatherable)
			{
				LastItemAlarm = (alarm, location, timeInterval);
			}
			if ((int)alarm.SoundId > 1)
			{
				UIGlobals.PlaySoundEffect((uint)alarm.SoundId, (IntPtr)0, (IntPtr)0, (byte)0);
			}
			TimeInterval timeInterval2 = timeInterval;
			timeInterval = timeInterval.Extend(500L);
			alarm.SendMessage(location, timeInterval);
			TimeStamp timeStamp = TimeStamp.MinValue;
			while (timeStamp <= serverTime)
			{
				timeInterval2 = GetUptime(alarm, timeInterval2.End + 1L).Item2;
				timeStamp = timeInterval2.Start.AddSeconds(-alarm.SecondOffset);
			}
			ActiveAlarms[0] = (alarm, timeStamp);
			Dirty = true;
		}
	}

	public void Save()
	{
		FileInfo fileInfo = Functions.ObtainSaveFile("alarms.json");
		if (fileInfo == null)
		{
			return;
		}
		try
		{
			string contents = JsonConvert.SerializeObject((object)Alarms.Select((AlarmGroup a) => new AlarmGroup.Config(a)), (Formatting)1);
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

	public static AlarmManager Load()
	{
		//IL_012e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0133: Unknown result type (might be due to invalid IL or missing references)
		//IL_013e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0149: Unknown result type (might be due to invalid IL or missing references)
		//IL_0154: Unknown result type (might be due to invalid IL or missing references)
		//IL_0160: Expected O, but got Unknown
		AlarmManager alarmManager = new AlarmManager();
		FileInfo fileInfo = Functions.ObtainSaveFile("alarms.json");
		if (fileInfo == null || !fileInfo.Exists)
		{
			alarmManager.Save();
			return alarmManager;
		}
		bool isEnabled;
		try
		{
			AlarmGroup.Config[] array = JsonConvert.DeserializeObject<AlarmGroup.Config[]>(File.ReadAllText(fileInfo.FullName));
			bool flag = false;
			AlarmGroup.Config[] array2 = array;
			for (int i = 0; i < array2.Length; i++)
			{
				AlarmGroup.Config config = array2[i];
				AlarmGroup alarmGroup = new AlarmGroup
				{
					Name = config.Name,
					Description = config.Description,
					Enabled = config.Enabled
				};
				foreach (Alarm.Config alarm2 in config.Alarms)
				{
					if (!Alarm.FromConfig(alarm2, out Alarm alarm))
					{
						Logger log = GatherBuddy.Log;
						Logger logger = log;
						Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(24, 1, log, out isEnabled);
						if (isEnabled)
						{
							builder.AppendLiteral("Could not add alarm to ");
							builder.AppendFormatted(alarmGroup.Name);
							builder.AppendLiteral(".");
						}
						logger.Error(builder);
						flag = true;
					}
					else
					{
						alarmGroup.Alarms.Add(alarm);
					}
				}
				alarmManager.Alarms.Add(alarmGroup);
			}
			if (flag)
			{
				Dalamud.Notifications.AddNotification(new Notification
				{
					Title = "GatherBuddy Error",
					Content = "Failed to load some Alarm groups. See the plugin log for more details. This is not saved, if it keeps happening you need to manually change an Alarm Group to cause a save.",
					MinimizedText = "Failed to load Alarm groups.",
					Type = (NotificationType)3
				});
			}
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(29, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("Error loading gather groups:\n");
				builder2.AppendFormatted(t);
			}
			logger2.Error(builder2);
			alarmManager.Save();
		}
		return alarmManager;
	}

	public void ToggleGroup(int idx)
	{
		AlarmGroup alarmGroup = Alarms[idx];
		if (alarmGroup.Enabled)
		{
			alarmGroup.Enabled = false;
			foreach (Alarm item in alarmGroup.Alarms.Where((Alarm a) => a.Enabled))
			{
				RemoveActiveAlarm(item);
			}
		}
		else
		{
			alarmGroup.Enabled = true;
			foreach (Alarm item2 in alarmGroup.Alarms.Where((Alarm a) => a.Enabled))
			{
				AddActiveAlarm(item2);
			}
		}
		Save();
	}

	public void AddGroup(string name)
	{
		AddGroup(new AlarmGroup
		{
			Name = name,
			Description = string.Empty,
			Enabled = false,
			Alarms = new List<Alarm>()
		});
	}

	public void AddGroup(AlarmGroup group)
	{
		Alarms.Add(group);
		if (group.Enabled)
		{
			foreach (Alarm item in group.Alarms.Where((Alarm a) => a.Enabled))
			{
				AddActiveAlarm(item);
			}
		}
		Save();
	}

	public void MoveGroup(int idx1, int idx2)
	{
		if (Functions.Move(Alarms, idx1, idx2))
		{
			Save();
		}
	}

	public void DeleteGroup(int idx)
	{
		AlarmGroup alarmGroup = Alarms[idx];
		if (alarmGroup.Enabled)
		{
			foreach (Alarm item in alarmGroup.Alarms.Where((Alarm a) => a.Enabled))
			{
				RemoveActiveAlarm(item);
			}
		}
		Alarms.RemoveAt(idx);
		Save();
	}

	public void ChangeGroupName(int idx, string newName)
	{
		AlarmGroup alarmGroup = Alarms[idx];
		if (!(alarmGroup.Name == newName))
		{
			alarmGroup.Name = newName;
			Save();
		}
	}

	public void ChangeGroupDescription(int idx, string newDesc)
	{
		AlarmGroup alarmGroup = Alarms[idx];
		if (!(alarmGroup.Description == newDesc))
		{
			alarmGroup.Description = newDesc;
			Save();
		}
	}
}
