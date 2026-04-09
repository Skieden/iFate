using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dalamud.Configuration;
using Dalamud.Game;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.Text;
using ElliLib;
using ElliLib.Classes;
using ElliLib.Log;
using GatherBuddy.Alarms;
using GatherBuddy.AutoGather;
using GatherBuddy.AutoGather.Collectables;
using GatherBuddy.Enums;
using Lumina.Excel.Sheets;

namespace GatherBuddy.Config;

public class Configuration : IPluginConfiguration
{
	public int SeColorNames = 504;

	public int SeColorCommands = 31;

	public int SeColorArguments = 546;

	public int SeColorAlarm = 518;

	public static readonly VirtualKey[] ValidKeys = Dalamud.Keys.GetValidVirtualKeys().Prepend((VirtualKey)0).ToArray();

	public const string DefaultIdentifiedGatherableFormat = "Identified {Item} for \"{Input}\".";

	public const string DefaultAlarmFormat = "{Alarm} {Item} {DelayString} at {Location}.";

	public static readonly Dictionary<int, uint> ForegroundColors = ((IEnumerable<UIColor>)Dalamud.GameData.GetExcelSheet<UIColor>((ClientLanguage?)null, (string)null)).Where((UIColor c) => (((UIColor)(ref c)).Dark & 0xFF) != 0).ToDictionary((UIColor c) => (int)((UIColor)(ref c)).RowId, (UIColor c) => Functions.ReorderColor(((UIColor)(ref c)).Dark));

	public const int DefaultSeColorNames = 504;

	public const int DefaultSeColorCommands = 31;

	public const int DefaultSeColorArguments = 546;

	public const int DefaultSeColorAlarm = 518;

	public int Version { get; set; } = 9;

	public string BotanistSetName { get; set; } = "Botanist";

	public string MinerSetName { get; set; } = "Miner";

	public string FisherSetName { get; set; } = "Fisher";

	public string IdentifiedGatherableFormat { get; set; } = "Identified {Item} for \"{Input}\".";

	public string AlarmFormat { get; set; } = "{Alarm} {Item} {DelayString} at {Location}.";

	public AetherytePreference AetherytePreference { get; set; } = AetherytePreference.Distance;

	public ItemFilter ShowItems { get; set; } = ItemFilter.All;

	public FishFilter ShowFish { get; set; } = FishFilter.All;

	public PatchFlag HideFishPatch { get; set; }

	public JobFlags LocationFilter { get; set; } = JobFlags.Logging | JobFlags.Harvesting | JobFlags.Mining | JobFlags.Quarrying | JobFlags.Fishing | JobFlags.Spearfishing;

	public bool OpenOnStart { get; set; }

	public bool MainWindowLockPosition { get; set; }

	public bool MainWindowLockResize { get; set; }

	public bool CloseOnEscape { get; set; } = true;

	public bool UseGearChange { get; set; } = true;

	public bool UseTeleport { get; set; } = true;

	public bool UseCoordinates { get; set; } = true;

	public bool UseFlag { get; set; } = true;

	public bool WriteCoordinates { get; set; } = true;

	public bool PrintUptime { get; set; } = true;

	public bool SkipTeleportIfClose { get; set; } = true;

	public XivChatType ChatTypeMessage { get; set; } = (XivChatType)56;

	public XivChatType ChatTypeError { get; set; } = (XivChatType)60;

	public bool AddIngameContextMenus { get; set; } = true;

	public bool StoreFishRecords { get; set; } = true;

	public bool UseUnixTimeFishRecords { get; set; } = true;

	public bool PrintClipboardMessages { get; set; } = true;

	public bool HideClippy { get; set; }

	public bool ShowStatusLine { get; set; } = true;

	public ModifiableHotkey MainInterfaceHotkey { get; set; } = new ModifiableHotkey();

	public bool PlaceCustomWaymarks { get; set; } = true;

	public GatheringType PreferredGatheringType { get; set; } = GatheringType.Multiple;

	public AutoGatherConfig AutoGatherConfig { get; set; } = new AutoGatherConfig();

	public float AutoGatherListSelectorWidth { get; set; } = 225f;

	public CollectableConfig CollectableConfig { get; set; } = new CollectableConfig();

	public bool ShowWeatherNames { get; set; } = true;

	public bool AlarmsEnabled { get; set; }

	public bool AlarmsInDuty { get; set; } = true;

	public bool AlarmsOnlyWhenLoggedIn { get; set; }

	public Sounds WeatherAlarm { get; set; }

	public Sounds HourAlarm { get; set; }

	public Dictionary<ColorId, uint> Colors { get; set; } = Enum.GetValues<ColorId>().ToDictionary((ColorId c) => c, (ColorId c) => c.Data().DefaultColor);

	public bool ShowFishTimer { get; set; } = true;

	public bool FishTimerEdit { get; set; } = true;

	public bool FishTimerClickthrough { get; set; }

	public bool HideUncaughtFish { get; set; }

	public bool HideUnavailableFish { get; set; }

	public bool ShowFishTimerUptimes { get; set; } = true;

	public bool HideFishSizePopup { get; set; }

	public ushort FishTimerScale { get; set; } = 40000;

	public byte ShowSecondIntervals { get; set; } = 7;

	public int SecondIntervalsRounding { get; set; } = 1;

	public bool ShowCollectableHints { get; set; } = true;

	public bool ShowMultiHookHints { get; set; } = true;

	public bool EnableFishStats { get; set; }

	public bool EnableReportTime { get; set; } = true;

	public bool EnableReportSize { get; set; } = true;

	public bool EnableReportMulti { get; set; } = true;

	public bool EnableFishStatsGraphs { get; set; }

	public int FishStatsSelectedIdx { get; set; }

	public bool ShowSpearfishHelper { get; set; } = true;

	public bool ShowSpearfishNames { get; set; } = true;

	public bool ShowAvailableSpearfish { get; set; } = true;

	public bool ShowSpearfishSpeed { get; set; }

	public bool ShowSpearfishCenterLine { get; set; } = true;

	public bool ShowSpearfishListIconsAsText { get; set; }

	public bool FixNamesOnPosition { get; set; }

	public byte FixNamesPercentage { get; set; } = 55;

	public bool ShowGatherWindow { get; set; } = true;

	public bool ShowGatherWindowTimers { get; set; } = true;

	public bool ShowGatherWindowAlarms { get; set; } = true;

	public bool SortGatherWindowByUptime { get; set; }

	public bool ShowGatherWindowOnlyAvailable { get; set; }

	public bool HideGatherWindowCompletedItems { get; set; }

	public bool HideGatherWindowInDuty { get; set; } = true;

	public bool OnlyShowGatherWindowHoldingKey { get; set; }

	public bool LockGatherWindow { get; set; }

	public bool GatherWindowBottomAnchor { get; set; }

	public ModifiableHotkey GatherWindowHotkey { get; set; } = new ModifiableHotkey((VirtualKey)71, (VirtualKey)17);

	public ModifierHotkey GatherWindowDeleteModifier { get; set; } = (VirtualKey)17;

	public VirtualKey GatherWindowHoldKey { get; set; } = (VirtualKey)18;

	public void Save()
	{
		Dalamud.PluginInterface.SavePluginConfig((IPluginConfiguration)(object)this);
	}

	private void AddColors()
	{
		bool flag = false;
		ColorId[] values = Enum.GetValues<ColorId>();
		foreach (ColorId colorId in values)
		{
			flag |= Colors.TryAdd(colorId, colorId.Data().DefaultColor);
		}
		if (flag)
		{
			Save();
		}
	}

	public static Configuration Load()
	{
		try
		{
			if (Dalamud.PluginInterface.GetPluginConfig() is Configuration configuration)
			{
				configuration.AddColors();
				configuration.Migrate4To5();
				configuration.Migrate5To6();
				configuration.Migrate6To7();
				configuration.Migrate7To8();
				configuration.Migrate8To9();
				return configuration;
			}
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(48, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Failed to load configuration, creating new one: ");
				builder.AppendFormatted(t);
			}
			logger.Error(builder);
			try
			{
				string fullName = Dalamud.PluginInterface.ConfigFile.FullName;
				string text = $"{fullName}.backup_{DateTime.Now:yyyyMMdd_HHmmss}";
				if (File.Exists(fullName))
				{
					File.Copy(fullName, text);
					log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.WarningInterpolatedStringHandler builder2 = new Logger.WarningInterpolatedStringHandler(31, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("Corrupted config backed up to: ");
						builder2.AppendFormatted(text);
					}
					logger2.Warning(builder2);
				}
			}
			catch (Exception t2)
			{
				log = GatherBuddy.Log;
				Logger logger3 = log;
				Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(35, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder3.AppendLiteral("Failed to backup corrupted config: ");
					builder3.AppendFormatted(t2);
				}
				logger3.Error(builder3);
			}
		}
		Configuration configuration2 = new Configuration();
		configuration2.Save();
		return configuration2;
	}

	public void Migrate4To5()
	{
		if (Version < 5)
		{
			ShowFish |= FishFilter.Collectible | FishFilter.NotCollectible;
			Version = 5;
			Save();
		}
	}

	public void Migrate5To6()
	{
		if (Version < 6)
		{
			ShowItems |= ItemFilter.Dawntrail;
			Version = 6;
			Save();
		}
	}

	public void Migrate6To7()
	{
		if (Version < 7)
		{
			if (AutoGatherConfig == null)
			{
				AutoGatherConfig = new AutoGatherConfig();
			}
			Version = 7;
			Save();
		}
	}

	public void Migrate7To8()
	{
		if (Version < 8)
		{
			if (CollectableConfig == null)
			{
				CollectableConfig = new CollectableConfig();
			}
			Version = 8;
			Save();
		}
	}

	public void Migrate8To9()
	{
		if (Version < 9)
		{
			if (CollectableConfig.PreferredCollectableShop == null || string.IsNullOrEmpty(CollectableConfig.PreferredCollectableShop.Name))
			{
				CollectableConfig.PreferredCollectableShop = CollectableNpcLocations.GetDefaultShop();
			}
			Version = 9;
			Save();
		}
	}
}
