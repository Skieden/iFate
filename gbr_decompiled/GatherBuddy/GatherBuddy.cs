using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.Toast;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ElliLib.Classes;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using GatherBuddy.Alarms;
using GatherBuddy.AutoGather;
using GatherBuddy.AutoGather.Collectables;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.AutoHookIntegration;
using GatherBuddy.Config;
using GatherBuddy.CustomInfo;
using GatherBuddy.Enums;
using GatherBuddy.FishTimer;
using GatherBuddy.GatherGroup;
using GatherBuddy.GatherHelper;
using GatherBuddy.Gui;
using GatherBuddy.Plugin;
using GatherBuddy.SeFunctions;
using GatherBuddy.Spearfishing;
using GatherBuddy.Weather;

namespace GatherBuddy;

public class GatherBuddy : IDalamudPlugin, IDisposable
{
	[CompilerGenerated]
	private static class _003C_003EO
	{
		public static HandlerDelegate _003C0_003E__OnGatherDebug;
	}

	public const string IdentifyCommand = "identify";

	public const string GearChangeCommand = "gearchange";

	public const string TeleportCommand = "teleport";

	public const string MapMarkerCommand = "mapmarker";

	public const string AdditionalInfoCommand = "information";

	public const string SetWaymarksCommand = "waymarks";

	public const string AutoCommand = "auto";

	public const string AutoOnCommand = "auto on";

	public const string AutoOffCommand = "auto off";

	public const string FullIdentify = "/gatherbuddy identify";

	public const string FullGearChange = "/gatherbuddy gearchange";

	public const string FullTeleport = "/gatherbuddy teleport";

	public const string FullMapMarker = "/gatherbuddy mapmarker";

	public const string FullAdditionalInfo = "/gatherbuddy information";

	public const string FullSetWaymarks = "/gatherbuddy waymarks";

	public const string FullAuto = "/gatherbuddy auto";

	public const string FullAutoOn = "/gatherbuddy auto on";

	public const string FullAutoOff = "/gatherbuddy auto off";

	private readonly Dictionary<string, CommandInfo> _commands = new Dictionary<string, CommandInfo>();

	public const string InternalName = "GatherBuddyReborn";

	public static string Version = string.Empty;

	public static readonly HttpClient HttpClient = new HttpClient
	{
		Timeout = TimeSpan.FromMilliseconds(1500L)
	};

	internal readonly GatherGroupManager GatherGroupManager;

	internal readonly LocationManager LocationManager;

	internal readonly AlarmManager AlarmManager;

	internal readonly GatherWindowManager GatherWindowManager;

	internal readonly AutoGatherListsManager AutoGatherListsManager;

	internal readonly WindowSystem WindowSystem;

	internal readonly Interface Interface;

	internal readonly Executor Executor;

	internal readonly ContextMenu ContextMenu;

	internal readonly FishRecorder FishRecorder;

	internal readonly GatherBuddyIpc Ipc;

	private int LastObjectsLength;

	private DateTime LastObjectsScan = DateTime.Now;

	public string Name => "GatherBuddyReborn";

	public static Configuration Config { get; private set; } = null;

	public static GameData GameData { get; private set; } = null;

	public static Logger Log { get; private set; } = null;

	public static ClientLanguage Language { get; private set; } = (ClientLanguage)1;

	public static SeTime Time { get; private set; } = null;

	public static bool DebugMode { get; private set; } = false;

	public static WeatherManager WeatherManager { get; private set; } = null;

	public static UptimeManager UptimeManager { get; private set; } = null;

	public static FishLog FishLog { get; private set; } = null;

	public static EventFramework EventFramework { get; private set; } = null;

	public static CurrentBait CurrentBait { get; private set; } = null;

	public static CurrentWeather CurrentWeather { get; private set; } = null;

	public static SeTugType TugType { get; private set; } = null;

	public static WaymarkManager WaymarkManager { get; private set; } = null;

	public static global::GatherBuddy.AutoGather.AutoGather AutoGather { get; private set; } = null;

	public static BiteTimerService BiteTimerService { get; private set; } = null;

	public static CollectableManager CollectableManager { get; private set; } = null;

	public static ScripShopItemManager ScripShopItemManager { get; private set; } = null;

	private void InitializeCommands()
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Expected O, but got Unknown
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Expected O, but got Unknown
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Expected O, but got Unknown
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Expected O, but got Unknown
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Expected O, but got Unknown
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Unknown result type (might be due to invalid IL or missing references)
		//IL_008d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0099: Expected O, but got Unknown
		//IL_00ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b5: Expected O, but got Unknown
		//IL_00b0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cc: Expected O, but got Unknown
		//IL_00de: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e8: Expected O, but got Unknown
		//IL_00e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ff: Expected O, but got Unknown
		//IL_0111: Unknown result type (might be due to invalid IL or missing references)
		//IL_011b: Expected O, but got Unknown
		//IL_0116: Unknown result type (might be due to invalid IL or missing references)
		//IL_011b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0126: Unknown result type (might be due to invalid IL or missing references)
		//IL_0132: Expected O, but got Unknown
		//IL_0144: Unknown result type (might be due to invalid IL or missing references)
		//IL_014e: Expected O, but got Unknown
		//IL_0149: Unknown result type (might be due to invalid IL or missing references)
		//IL_014e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0159: Unknown result type (might be due to invalid IL or missing references)
		//IL_0165: Expected O, but got Unknown
		//IL_0177: Unknown result type (might be due to invalid IL or missing references)
		//IL_0181: Expected O, but got Unknown
		//IL_017c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0181: Unknown result type (might be due to invalid IL or missing references)
		//IL_018c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0198: Expected O, but got Unknown
		//IL_01be: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01cf: Expected O, but got Unknown
		//IL_01b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_01be: Expected O, but got Unknown
		_commands["/gatherbuddy"] = new CommandInfo(new HandlerDelegate(OnGatherBuddy))
		{
			HelpMessage = "Use to open the GatherBuddy interface.",
			ShowInHelp = false
		};
		_commands["/gbr"] = new CommandInfo(new HandlerDelegate(OnGatherBuddy))
		{
			HelpMessage = "Use to open the GatherBuddy interface.",
			ShowInHelp = true
		};
		_commands["/gather"] = new CommandInfo(new HandlerDelegate(OnGather))
		{
			HelpMessage = "Mark the nearest node containing the item supplied, teleport to the nearest aetheryte, equip appropriate gear.\nYou can use 'alarm' to gather the last triggered alarm or 'next' to gather the same item as before, but in the next-best location.",
			ShowInHelp = true
		};
		_commands["/gatherbtn"] = new CommandInfo(new HandlerDelegate(OnGatherBtn))
		{
			HelpMessage = "Mark the nearest botanist node containing the item supplied, teleport to the nearest aetheryte, equip appropriate gear.",
			ShowInHelp = true
		};
		_commands["/gathermin"] = new CommandInfo(new HandlerDelegate(OnGatherMin))
		{
			HelpMessage = "Mark the nearest miner node containing the item supplied, teleport to the nearest aetheryte, equip appropriate gear.",
			ShowInHelp = true
		};
		_commands["/gatherfish"] = new CommandInfo(new HandlerDelegate(OnGatherFish))
		{
			HelpMessage = "Mark the nearest fishing spot containing the fish supplied, teleport to the nearest aetheryte and equip fishing gear.",
			ShowInHelp = true
		};
		_commands["/gathergroup"] = new CommandInfo(new HandlerDelegate(OnGatherGroup))
		{
			HelpMessage = "Teleport to the node of a group corresponding to current time. Use /gathergroup for more details.",
			ShowInHelp = true
		};
		_commands["/gbc"] = new CommandInfo(new HandlerDelegate(OnGatherBuddyShort))
		{
			HelpMessage = "Some quick toggles for config options. Use without argument for help.",
			ShowInHelp = true
		};
		Dictionary<string, CommandInfo> commands = _commands;
		object obj = _003C_003EO._003C0_003E__OnGatherDebug;
		if (obj == null)
		{
			HandlerDelegate val = OnGatherDebug;
			_003C_003EO._003C0_003E__OnGatherDebug = val;
			obj = (object)val;
		}
		commands["/gatherdebug"] = new CommandInfo((HandlerDelegate)obj)
		{
			ShowInHelp = false
		};
		foreach (var (text2, val3) in _commands)
		{
			Dalamud.Commands.AddHandler(text2, val3);
		}
	}

	private void DisposeCommands()
	{
		foreach (string key in _commands.Keys)
		{
			Dalamud.Commands.RemoveHandler(key);
		}
	}

	private void OnGatherBuddy(string command, string arguments)
	{
		if (!Executor.DoCommand(arguments))
		{
			((Window)Interface).Toggle();
		}
	}

	private void OnGather(string command, string arguments)
	{
		if (arguments.Length == 0)
		{
			Communicator.NoItemName(command, "item");
		}
		else
		{
			Executor.GatherItemByName(arguments);
		}
	}

	private void OnGatherBtn(string command, string arguments)
	{
		if (arguments.Length == 0)
		{
			Communicator.NoItemName(command, "item");
		}
		else
		{
			Executor.GatherItemByName(arguments, GatheringType.Botanist);
		}
	}

	private void OnGatherMin(string command, string arguments)
	{
		if (arguments.Length == 0)
		{
			Communicator.NoItemName(command, "item");
		}
		else
		{
			Executor.GatherItemByName(arguments, GatheringType.Miner);
		}
	}

	private void OnGatherFish(string command, string arguments)
	{
		if (arguments.Length == 0)
		{
			Communicator.NoItemName(command, "fish");
		}
		else
		{
			Executor.GatherFishByName(arguments);
		}
	}

	private void OnGatherGroup(string command, string arguments)
	{
		if (arguments.Length == 0)
		{
			Communicator.Print(GatherGroupManager.CreateHelp());
			return;
		}
		string[] array = arguments.Split(default(ReadOnlySpan<char>));
		int result;
		int num = (Time.EorzeaMinuteOfDay + ((array.Length >= 2) ? (int.TryParse(array[1], out result) ? result : 0) : 0)) % 1440;
		if (!GatherGroupManager.TryGetValue(array[0], out TimedGroup ret))
		{
			Communicator.NoGatherGroup(array[0]);
			return;
		}
		TimedGroupNode timedGroupNode = ret.CurrentNode((uint)num);
		if (timedGroupNode == null)
		{
			Communicator.NoGatherGroupItem(array[0], num);
			return;
		}
		if (timedGroupNode.Annotation.Any())
		{
			Communicator.Print(timedGroupNode.Annotation);
		}
		if (timedGroupNode.PreferLocation == null)
		{
			Executor.GatherItem(timedGroupNode.Item);
		}
		else
		{
			Executor.GatherLocation(timedGroupNode.PreferLocation);
		}
	}

	private void OnGatherBuddyShort(string command, string arguments)
	{
		//IL_0216: Unknown result type (might be due to invalid IL or missing references)
		switch (arguments.ToLowerInvariant())
		{
		case "window":
			Config.ShowGatherWindow = !Config.ShowGatherWindow;
			break;
		case "alarm":
			if (Config.AlarmsEnabled)
			{
				AlarmManager.Disable();
			}
			else
			{
				AlarmManager.Enable();
			}
			break;
		case "spear":
			Config.ShowSpearfishHelper = !Config.ShowSpearfishHelper;
			break;
		case "fish":
			Config.ShowFishTimer = !Config.ShowFishTimer;
			break;
		case "edit":
			if (!Config.FishTimerEdit)
			{
				Config.ShowFishTimer = true;
				Config.FishTimerEdit = true;
			}
			else
			{
				Config.FishTimerEdit = false;
			}
			break;
		case "unlock":
			Config.MainWindowLockPosition = false;
			Config.MainWindowLockResize = false;
			break;
		case "collect":
			CollectableManager.Start();
			return;
		case "collectstop":
			CollectableManager.Stop();
			return;
		default:
			Communicator.Print(new SeStringBuilder().AddText("Use ").AddColoredText(command, Config.SeColorCommands).AddText(" with one of the following arguments:\n")
				.AddColoredText("        window", Config.SeColorArguments)
				.AddText(" - Toggle the Gather Window on or off.\n")
				.AddColoredText("        alarm", Config.SeColorArguments)
				.AddText(" - Toggle Alarms on or off.\n")
				.AddColoredText("        spear", Config.SeColorArguments)
				.AddText(" - Toggle the Spearfishing Helper on or off.\n")
				.AddColoredText("        fish", Config.SeColorArguments)
				.AddText(" - Toggle the Fish Timer window on or off.\n")
				.AddColoredText("        edit", Config.SeColorArguments)
				.AddText(" - Toggle edit mode for the fish timer.\n")
				.AddColoredText("        unlock", Config.SeColorArguments)
				.AddText(" - Unlock the main window position and size.")
				.BuiltString);
				return;
			}
			Config.Save();
		}

		private static void OnGatherDebug(string command, string arguments)
		{
			switch (arguments.ToLowerInvariant())
			{
			case "wary":
				Dalamud.ToastGui.ShowQuest("The fish have become wary of your presence. It might be time to shift your position...", (QuestToastOptions)null);
				Communicator.Print("Debug: Triggered 'wary' quest toast [EN] (ID 5517)");
				break;
			case "amiss":
				Dalamud.ToastGui.ShowQuest("The fish sense something amiss. Perhaps it is time to try another location.", (QuestToastOptions)null);
				Communicator.Print("Debug: Triggered 'amiss' quest toast [EN] (ID 3516)");
				break;
			case "wary-de":
				Dalamud.ToastGui.ShowQuest("Die Fische in der Umgebung sind auf dich aufmerksam geworden. Besser, du wechselst den Ort ...", (QuestToastOptions)null);
				Communicator.Print("Debug: Triggered 'wary' quest toast [DE] (ID 5517)");
				break;
			case "amiss-de":
				Dalamud.ToastGui.ShowQuest("Die Fische sind misstrauisch und kommen keinen Ilm näher. Versuch es lieber an einer anderen Stelle.", (QuestToastOptions)null);
				Communicator.Print("Debug: Triggered 'amiss' quest toast [DE] (ID 3516)");
				break;
			case "wary-fr":
				Dalamud.ToastGui.ShowQuest("Les poissons des environs commencent à se méfier de vous. Il est temps d'aller voir ailleurs...", (QuestToastOptions)null);
				Communicator.Print("Debug: Triggered 'wary' quest toast [FR] (ID 5517)");
				break;
			case "amiss-fr":
				Dalamud.ToastGui.ShowQuest("Les poissons sont devenus méfiants. Vous devriez aller pêcher dans un autre endroit.", (QuestToastOptions)null);
				Communicator.Print("Debug: Triggered 'amiss' quest toast [FR] (ID 3516)");
				break;
			case "wary-jp":
				Dalamud.ToastGui.ShowQuest("周辺の魚が警戒し始めている。そろそろ移動した方が良さそうだ……", (QuestToastOptions)null);
				Communicator.Print("Debug: Triggered 'wary' quest toast [JP] (ID 5517)");
				break;
			case "amiss-jp":
				Dalamud.ToastGui.ShowQuest("魚たちに警戒されてしまったようだ……。少し場所を変えたほうがいいだろう。", (QuestToastOptions)null);
				Communicator.Print("Debug: Triggered 'amiss' quest toast [JP] (ID 3516)");
				break;
			default:
				DebugMode = !DebugMode;
				break;
			}
		}

		public GatherBuddy(IDalamudPluginInterface pluginInterface)
		{
			//IL_0310: Unknown result type (might be due to invalid IL or missing references)
			//IL_031a: Expected O, but got Unknown
			//IL_03df: Unknown result type (might be due to invalid IL or missing references)
			//IL_03e9: Expected O, but got Unknown
			//IL_0088: Unknown result type (might be due to invalid IL or missing references)
			try
			{
				Dalamud.Initialize(pluginInterface);
				Icons.Init(Dalamud.GameData, Dalamud.Textures);
				Log = new Logger();
				Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "";
				Backup.CreateAutomaticBackup(Log, pluginInterface.ConfigDirectory, GatherBuddyBackupFiles());
				Config = Configuration.Load();
				Language = Dalamud.ClientState.ClientLanguage;
				GameData = new GameData(Dalamud.GameData, Log, WorldData.WorldLocationsByNodeId, "fish_overrides.json");
				Time = new SeTime();
				WaymarkManager = new WaymarkManager();
				WeatherManager = new WeatherManager(GameData);
				UptimeManager = new UptimeManager(GameData);
				SigScannerWrapper sigScanner = new SigScannerWrapper(Dalamud.Interop);
				bool isEnabled;
				try
				{
					FishLog = new FishLog(sigScanner, Dalamud.GameData);
				}
				catch (Exception ex)
				{
					Logger log = Log;
					Logger logger = log;
					Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(30, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder.AppendLiteral("Failed to initialize FishLog: ");
						builder.AppendFormatted(ex.Message);
					}
					logger.Warning(builder);
					FishLog = null;
				}
				EventFramework = new EventFramework();
				try
				{
					CurrentBait = new CurrentBait(sigScanner);
				}
				catch (Exception ex2)
				{
					Logger log = Log;
					Logger logger2 = log;
					Logger.WarningInterpolatedStringHandler builder2 = new Logger.WarningInterpolatedStringHandler(34, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("Failed to initialize CurrentBait: ");
						builder2.AppendFormatted(ex2.Message);
					}
					logger2.Warning(builder2);
					CurrentBait = null;
				}
				try
				{
					CurrentWeather = new CurrentWeather(sigScanner);
				}
				catch (Exception ex3)
				{
					Logger log = Log;
					Logger logger3 = log;
					Logger.WarningInterpolatedStringHandler builder3 = new Logger.WarningInterpolatedStringHandler(37, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder3.AppendLiteral("Failed to initialize CurrentWeather: ");
						builder3.AppendFormatted(ex3.Message);
					}
					logger3.Warning(builder3);
					CurrentWeather = null;
				}
				try
				{
					TugType = new SeTugType(sigScanner);
				}
				catch (Exception ex4)
				{
					Logger log = Log;
					Logger logger4 = log;
					Logger.WarningInterpolatedStringHandler builder4 = new Logger.WarningInterpolatedStringHandler(30, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder4.AppendLiteral("Failed to initialize TugType: ");
						builder4.AppendFormatted(ex4.Message);
					}
					logger4.Warning(builder4);
					TugType = null;
				}
				Executor = new Executor(this);
				ContextMenu = new ContextMenu(this, Dalamud.ContextMenu, Executor);
				GatherGroupManager = global::GatherBuddy.GatherGroup.GatherGroupManager.Load();
				LocationManager = global::GatherBuddy.CustomInfo.LocationManager.Load();
				AlarmManager = global::GatherBuddy.Alarms.AlarmManager.Load();
				AutoGatherListsManager = global::GatherBuddy.AutoGather.Lists.AutoGatherListsManager.Load();
				GatherWindowManager = global::GatherBuddy.GatherHelper.GatherWindowManager.Load(AlarmManager);
				AlarmManager.ForceEnable();
				InitializeCommands();
				FishRecorder = new FishRecorder(Dalamud.Interop);
				FishRecorder.Enable();
				BiteTimerService = new BiteTimerService(pluginInterface.ConfigDirectory.FullName);
				AutoGather = new global::GatherBuddy.AutoGather.AutoGather(this);
				ScripShopItemManager = new ScripShopItemManager();
				CollectableManager = new CollectableManager(Dalamud.Framework, Dalamud.Conditions, Config);
				WindowSystem = new WindowSystem(Name);
				Interface = new Interface(this);
				WindowSystem.AddWindow((Window)(object)Interface);
				WindowSystem.AddWindow((Window)(object)new GatherWindow(this));
				WindowSystem.AddWindow((Window)(object)new FishTimerWindow(FishRecorder));
				WindowSystem.AddWindow((Window)(object)new SpearfishingHelper(GameData));
				Dalamud.PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
				Dalamud.PluginInterface.UiBuilder.OpenConfigUi += ((Window)Interface).Toggle;
				Dalamud.PluginInterface.UiBuilder.OpenMainUi += ((Window)Interface).Toggle;
				Dalamud.Framework.Update += new OnUpdateDelegate(Update);
				Ipc = new GatherBuddyIpc(this);
				CheckForOGGB();
			}
			catch
			{
				((IDisposable)this).Dispose();
				throw;
			}
		}

		private void CheckForOGGB()
		{
			foreach (IExposedPlugin installedPlugin in Dalamud.PluginInterface.InstalledPlugins)
			{
				if (installedPlugin.Name == "GatherBuddy" && installedPlugin.IsLoaded)
				{
					Log.Error("First Party GatherBuddy detected. Please uninstall it to use this version.");
					Communicator.PrintError("[GatherBuddy Reborn] First Party GatherBuddy detected. Please uninstall it and restart your game to use this version.");
					break;
				}
			}
		}

		private unsafe void Update(IFramework framework)
		{
			//IL_0067: Unknown result type (might be due to invalid IL or missing references)
			//IL_006d: Invalid comparison between Unknown and I4
			//IL_009c: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a2: Invalid comparison between Unknown and I4
			//IL_00a6: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ac: Invalid comparison between Unknown and I4
			//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
			//IL_00c2: Invalid comparison between Unknown and I4
			int lastObjectsLength = LastObjectsLength;
			LastObjectsLength = Dalamud.Objects.Length;
			if (lastObjectsLength != LastObjectsLength || (DateTime.Now - LastObjectsScan).TotalSeconds >= 5.0)
			{
				LastObjectsScan = DateTime.Now;
				foreach (IGameObject item in (IEnumerable<IGameObject>)Dalamud.Objects)
				{
					if ((int)item.ObjectKind == 6)
					{
						WorldData.AddLocation(item.BaseId, item.Position);
						continue;
					}
					IPlayerCharacter val = (IPlayerCharacter)(object)((item is IPlayerCharacter) ? item : null);
					if (val == null)
					{
						continue;
					}
					Character* address = (Character*)((IGameObject)val).Address;
					if (address != null && (int)((Character)address).Mode == 6 && (int)((Character)address).MovementState != 1)
					{
						IGameObject targetObject = ((IGameObject)val).TargetObject;
						if (targetObject != null && (int)targetObject.ObjectKind == 6)
						{
							AutoOffsets.AddOffset(targetObject.BaseId, targetObject.Position, ((IGameObject)val).Position);
						}
					}
				}
			}
			try
			{
				AutoGather.DoAutoGather();
			}
			catch (Exception t)
			{
				Logger log = Log;
				bool isEnabled;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(33, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Error while running auto gather: ");
					builder.AppendFormatted(t);
				}
				log.Error(builder);
			}
		}

		void IDisposable.Dispose()
		{
			//IL_0013: Unknown result type (might be due to invalid IL or missing references)
			//IL_001d: Expected O, but got Unknown
			if (Dalamud.Framework != null)
			{
				Dalamud.Framework.Update -= new OnUpdateDelegate(Update);
			}
			FishRecorder?.Dispose();
			ContextMenu?.Dispose();
			UptimeManager?.Dispose();
			AutoGather?.Dispose();
			CollectableManager?.Dispose();
			Ipc?.Dispose();
			if (Interface != null)
			{
				Dalamud.PluginInterface.UiBuilder.OpenConfigUi -= ((Window)Interface).Toggle;
			}
			if (WindowSystem != null)
			{
				Dalamud.PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
			}
			Interface?.Dispose();
			WindowSystem windowSystem = WindowSystem;
			if (windowSystem != null)
			{
				windowSystem.RemoveAllWindows();
			}
			DisposeCommands();
			Time?.Dispose();
			HttpClient?.Dispose();
			EzIPC.Dispose();
		}

		private static IReadOnlyList<FileInfo> GatherBuddyBackupFiles()
		{
			List<FileInfo> obj = (Directory.Exists(Dalamud.PluginInterface.GetPluginConfigDirectory()) ? Dalamud.PluginInterface.ConfigDirectory.EnumerateFiles("*.*").ToList() : new List<FileInfo>());
			obj.Add(Dalamud.PluginInterface.ConfigFile);
			return obj;
		}
	}
