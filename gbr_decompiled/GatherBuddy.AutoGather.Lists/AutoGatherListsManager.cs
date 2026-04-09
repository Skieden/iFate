using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using ElliLib.Filesystem;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.Classes;
using GatherBuddy.Enums;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GatherBuddy.AutoGather.Lists;

public class AutoGatherListsManager : IDisposable
{
	private const string FileName = "auto_gather_lists.json";

	private const string FileNameFallback = "gather_window.json";

	private readonly FileSystem<AutoGatherList> _fileSystem;

	private readonly List<(IGatherable Item, uint Quantity)> _activeItems = new List<(IGatherable, uint)>();

	private readonly List<(IGatherable Item, uint Quantity)> _fallbackItems = new List<(IGatherable, uint)>();

	public static ManualOrderSortMode SortMode { get; } = new ManualOrderSortMode();

	public FileSystem<AutoGatherList> FileSystem => _fileSystem;

	public IEnumerable<AutoGatherList> Lists => _fileSystem.Select<KeyValuePair<AutoGatherList, FileSystem<AutoGatherList>.Leaf>, AutoGatherList>((KeyValuePair<AutoGatherList, FileSystem<AutoGatherList>.Leaf> kvp) => kvp.Key);

	public ReadOnlyCollection<(IGatherable Item, uint Quantity)> ActiveItems => _activeItems.AsReadOnly();

	public ReadOnlyCollection<(IGatherable Item, uint Quantity)> FallbackItems => _fallbackItems.AsReadOnly();

	public event Action? ActiveItemsChanged;

	public event Action? ListOrderChanged;

	public AutoGatherListsManager()
	{
		_fileSystem = new FileSystem<AutoGatherList>();
		_fileSystem.Changed += OnFileSystemChanged;
	}

	private AutoGatherListsManager(AutoGatherList.Config[] configs)
	{
		_fileSystem = new FileSystem<AutoGatherList>();
		bool flag = false;
		foreach (AutoGatherList.Config cfg in configs)
		{
			flag |= AutoGatherList.FromConfig(cfg, out AutoGatherList list);
			string text = (string.IsNullOrEmpty(list.FolderPath) ? string.Empty : list.FolderPath);
			if (text == list.Name)
			{
				text = string.Empty;
				flag = true;
			}
			string[] array = text.Split('/', StringSplitOptions.RemoveEmptyEntries);
			FileSystem<AutoGatherList>.Folder parent = _fileSystem.Root;
			string[] array2 = array;
			foreach (string name in array2)
			{
				parent = _fileSystem.FindOrCreateFolder(parent, name).Item1;
			}
			try
			{
				_fileSystem.CreateLeaf(parent, list.Name, list);
			}
			catch
			{
				_fileSystem.CreateDuplicateLeaf(parent, list.Name, list);
				flag = true;
			}
		}
		if (flag)
		{
			Save();
		}
		_fileSystem.Changed += OnFileSystemChanged;
		SetActiveItems();
	}

	private void OnFileSystemChanged(FileSystemChangeType type, FileSystem<AutoGatherList>.IPath changedObject, FileSystem<AutoGatherList>.IPath? previousParent, FileSystem<AutoGatherList>.IPath? newParent)
	{
		if ((uint)(type - 3) > 1u)
		{
			return;
		}
		FileSystem<AutoGatherList>.Leaf newLeaf = changedObject as FileSystem<AutoGatherList>.Leaf;
		if (newLeaf != null)
		{
			newLeaf.Value.Order = (from leaf in newLeaf.Parent.GetLeaves()
				where leaf != newLeaf
				select leaf.Value.Order).DefaultIfEmpty().Max() + 1;
			Save();
		}
	}

	public void Dispose()
	{
	}

	public void SetActiveItems()
	{
		_activeItems.Clear();
		_fallbackItems.Clear();
		foreach (var item3 in from i in (from leaf in _fileSystem.Root.GetAllDescendants(SortMode).OfType<FileSystem<AutoGatherList>.Leaf>()
				select leaf.Value into l
				where l.Enabled
				select l).SelectMany((AutoGatherList l) => l.Items.Select((IGatherable i) => (Item: i, Quantity: l.Quantities[i], Fallback: l.Fallback, ItemEnabled: l.EnabledItems[i])))
			where i.ItemEnabled
			group i by (Item: i.Item, Fallback: i.Fallback) into x
			select (Item: x.Key.Item, Quantity: (uint)Math.Min(x.Sum(((IGatherable Item, uint Quantity, bool Fallback, bool ItemEnabled) g) => g.Quantity), 4294967295L), Fallback: x.Key.Fallback))
		{
			var (item, item2, _) = item3;
			if (item3.Fallback)
			{
				_fallbackItems.Add((item, item2));
			}
			else
			{
				_activeItems.Add((item, item2));
			}
		}
		this.ActiveItemsChanged?.Invoke();
	}

	public void Save()
	{
		FileInfo fileInfo = Functions.ObtainSaveFile("auto_gather_lists.json");
		if (fileInfo == null)
		{
			GatherBuddy.Log.Error("Failed to obtain save file for auto-gather lists");
			return;
		}
		try
		{
			List<AutoGatherList> list = _fileSystem.Select<KeyValuePair<AutoGatherList, FileSystem<AutoGatherList>.Leaf>, AutoGatherList>((KeyValuePair<AutoGatherList, FileSystem<AutoGatherList>.Leaf> kvp) => kvp.Key).ToList();
			foreach (AutoGatherList item in list)
			{
				if (_fileSystem.TryGetValue(item, out FileSystem<AutoGatherList>.Leaf value))
				{
					item.FolderPath = (value.Parent.IsRoot ? string.Empty : value.Parent.FullName());
				}
			}
			string contents = JsonConvert.SerializeObject((object)list.Select((AutoGatherList p) => new AutoGatherList.Config(p)), (Formatting)1);
			File.WriteAllText(fileInfo.FullName, contents);
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(42, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Error serializing auto-gather lists data:\n");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
		}
	}

	public static AutoGatherListsManager Load()
	{
		FileInfo fileInfo = Functions.ObtainSaveFile("auto_gather_lists.json");
		if (fileInfo == null || !fileInfo.Exists)
		{
			fileInfo = Functions.ObtainSaveFile("gather_window.json");
		}
		if (fileInfo != null && fileInfo.Exists)
		{
			try
			{
				AutoGatherList.Config[] array = JsonConvert.DeserializeObject<AutoGatherList.Config[]>(File.ReadAllText(fileInfo.FullName));
				if (array != null)
				{
					return new AutoGatherListsManager(array);
				}
			}
			catch (Exception t)
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(39, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Error deserializing auto gather lists:\n");
					builder.AppendFormatted(t);
				}
				log.Error(builder);
				Communicator.PrintError("[GatherBuddy Reborn] Auto gather lists failed to load and have been reset.");
			}
		}
		return new AutoGatherListsManager();
	}

	public void AddList(AutoGatherList list, FileSystem<AutoGatherList>.Folder? folder = null)
	{
		if (folder == null)
		{
			folder = _fileSystem.Root;
		}
		try
		{
			_fileSystem.CreateLeaf(folder, list.Name, list);
		}
		catch
		{
			_fileSystem.CreateDuplicateLeaf(folder, list.Name, list);
		}
		Save();
		if (list.HasItems())
		{
			SetActiveItems();
		}
	}

	public void DeleteList(AutoGatherList list)
	{
		if (_fileSystem.TryGetValue(list, out FileSystem<AutoGatherList>.Leaf value))
		{
			bool num = list.HasItems();
			_fileSystem.Delete(value);
			Save();
			if (num)
			{
				SetActiveItems();
			}
		}
	}

	public void CreateFolder(string name, FileSystem<AutoGatherList>.Folder? parent = null)
	{
		if (parent == null)
		{
			parent = _fileSystem.Root;
		}
		try
		{
			_fileSystem.CreateFolder(parent, name);
			Save();
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(25, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Failed to create folder: ");
				builder.AppendFormatted(ex.Message);
			}
			log.Warning(builder);
		}
	}

	public void DeleteFolder(FileSystem<AutoGatherList>.Folder folder)
	{
		if (folder.IsRoot)
		{
			return;
		}
		try
		{
			_fileSystem.Delete(folder);
			Save();
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(25, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Failed to delete folder: ");
				builder.AppendFormatted(ex.Message);
			}
			log.Warning(builder);
		}
	}

	public void ChangeName(AutoGatherList list, string newName)
	{
		if (newName == list.Name || !_fileSystem.TryGetValue(list, out FileSystem<AutoGatherList>.Leaf value))
		{
			return;
		}
		try
		{
			_fileSystem.Rename(value, newName);
			list.Name = newName;
			Save();
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(23, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Failed to rename list: ");
				builder.AppendFormatted(ex.Message);
			}
			log.Warning(builder);
		}
	}

	public void ChangeDescription(AutoGatherList list, string newDescription)
	{
		if (!(newDescription == list.Description))
		{
			list.Description = newDescription;
			Save();
		}
	}

	public void ToggleList(AutoGatherList list)
	{
		if ((list.Enabled || ValidateFishingBait(list)) && (list.Enabled || ValidateGatherablePerception(list)))
		{
			list.Enabled = !list.Enabled;
			Save();
			if (list.Items.Count > 0)
			{
				SetActiveItems();
			}
		}
	}

	private bool ValidateFishingBait(AutoGatherList list)
	{
		bool isEnabled;
		try
		{
			bool value = default(bool);
			List<Fish> list2 = (from f in list.Items.OfType<Fish>()
				where !f.IsSpearFish && list.EnabledItems.TryGetValue(f, out value) && value
				select f).ToList();
			if (list2.Count == 0)
			{
				return true;
			}
			HashSet<uint> hashSet = new HashSet<uint>();
			foreach (Fish item in list2)
			{
				uint num = item.InitialBait?.Id ?? 0;
				if (num == 0)
				{
					continue;
				}
				if (GatherBuddy.Config.AutoGatherConfig.UseExistingAutoHookPresets)
				{
					uint? customPresetBaitId = GetCustomPresetBaitId(item.ItemId);
					if (customPresetBaitId.HasValue)
					{
						num = customPresetBaitId.Value;
						Logger log = GatherBuddy.Log;
						Logger logger = log;
						Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(52, 2, log, out isEnabled);
						if (isEnabled)
						{
							builder.AppendLiteral("[Auto-Gather] Using custom preset bait ID ");
							builder.AppendFormatted(num);
							builder.AppendLiteral(" for fish ");
							builder.AppendFormatted(item.ItemId);
						}
						logger.Debug(builder);
					}
				}
				if (GetInventoryItemCount(num) == 0 && GetInventoryItemCount(29717u) == 0)
				{
					hashSet.Add(num);
				}
			}
			if (hashSet.Count > 0)
			{
				string text = string.Join(", ", hashSet);
				Communicator.PrintError("[Auto-Gather] Cannot enable list '" + list.Name + "': Missing required bait IDs (and no Versatile Lure): " + text);
				Logger log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(74, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("[Auto-Gather] List '");
					builder2.AppendFormatted(list.Name);
					builder2.AppendLiteral("' not enabled: Missing bait IDs ");
					builder2.AppendFormatted(text);
					builder2.AppendLiteral(" and no Versatile Lure");
				}
				logger2.Error(builder2);
				return false;
			}
			return true;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger3 = log;
			Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(46, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder3.AppendLiteral("[Auto-Gather] Error validating fishing bait: ");
				builder3.AppendFormatted(ex.Message);
				builder3.AppendLiteral("\n");
				builder3.AppendFormatted(ex.StackTrace);
			}
			logger3.Error(builder3);
			return true;
		}
		unsafe static uint GetInventoryItemCount(uint itemRowId)
		{
			return (uint)((InventoryManager)InventoryManager.Instance()).GetInventoryItemCount((itemRowId < 100000) ? itemRowId : (itemRowId - 100000), itemRowId >= 100000, true, true, (short)0);
		}
	}

	private bool ValidateSingleFishBait(IGatherable item)
	{
		//IL_009d: Unknown result type (might be due to invalid IL or missing references)
		if (!(item is Fish { IsSpearFish: false } fish))
		{
			return true;
		}
		bool isEnabled;
		try
		{
			uint num = fish.InitialBait?.Id ?? 0;
			if (num == 0)
			{
				return true;
			}
			if (GatherBuddy.Config.AutoGatherConfig.UseExistingAutoHookPresets)
			{
				uint? customPresetBaitId = GetCustomPresetBaitId(fish.ItemId);
				if (customPresetBaitId.HasValue)
				{
					num = customPresetBaitId.Value;
				}
			}
			if (GetInventoryItemCount(num) == 0 && GetInventoryItemCount(29717u) == 0)
			{
				Communicator.PrintError($"[Auto-Gather] Cannot add/enable {fish.Name[GatherBuddy.Language]}: Missing bait ID {num} and no Versatile Lure");
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(71, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[Auto-Gather] Fish ");
					builder.AppendFormatted(fish.ItemId);
					builder.AppendLiteral(" not enabled: Missing bait ID ");
					builder.AppendFormatted(num);
					builder.AppendLiteral(" and no Versatile Lure");
				}
				logger.Error(builder);
				return false;
			}
			return true;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(49, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[Auto-Gather] Error validating single fish bait: ");
				builder2.AppendFormatted(ex.Message);
			}
			logger2.Error(builder2);
			return true;
		}
		unsafe static uint GetInventoryItemCount(uint itemRowId)
		{
			return (uint)((InventoryManager)InventoryManager.Instance()).GetInventoryItemCount((itemRowId < 100000) ? itemRowId : (itemRowId - 100000), itemRowId >= 100000, true, true, (short)0);
		}
	}

	private bool ValidateGatherablePerception(AutoGatherList list)
	{
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_0158: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b7: Unknown result type (might be due to invalid IL or missing references)
		bool isEnabled;
		try
		{
			bool value2;
			List<Gatherable> list2 = (from g in list.Items.OfType<Gatherable>()
				where list.EnabledItems.TryGetValue(g, out value2) && value2
				select g).ToList();
			if (list2.Count == 0)
			{
				return true;
			}
			IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
			uint num = ((localPlayer != null) ? ((ICharacter)localPlayer).ClassJob.RowId : 0u);
			bool flag = num == 16;
			bool flag2 = num == 17;
			if (!flag && !flag2)
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(94, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[Auto-Gather] Skipping perception validation - player not on Miner or Botanist (current job: ");
					builder.AppendFormatted(num);
					builder.AppendLiteral(")");
				}
				logger.Debug(builder);
				return true;
			}
			int perception = DiscipleOfLand.Perception;
			List<(string, int, int)> list3 = new List<(string, int, int)>();
			foreach (Gatherable item in list2)
			{
				GatheringItem gatheringData = item.GatheringData;
				int perceptionReq = ((GatheringItem)(ref gatheringData)).PerceptionReq;
				if (perceptionReq == 0)
				{
					continue;
				}
				GatheringType gatheringType = item.GatheringType.ToGroup();
				if ((!flag || gatheringType == GatheringType.Miner) && (!flag2 || gatheringType == GatheringType.Botanist))
				{
					Logger log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(59, 3, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("[Auto-Gather] Validating ");
						builder2.AppendFormatted(item.Name[GatherBuddy.Language]);
						builder2.AppendLiteral(": requires ");
						builder2.AppendFormatted(perceptionReq);
						builder2.AppendLiteral(" perception (current: ");
						builder2.AppendFormatted(perception);
						builder2.AppendLiteral(")");
					}
					logger2.Debug(builder2);
					if (perception < perceptionReq)
					{
						list3.Add((item.Name[GatherBuddy.Language], perceptionReq, perception));
					}
				}
			}
			if (list3.Count > 0)
			{
				string value = string.Join(", ", list3.Select<(string, int, int), string>(((string Name, int Required, int Current) x) => $"{x.Name} (needs {x.Required})"));
				Communicator.PrintError($"[Auto-Gather] Cannot enable list '{list.Name}': Insufficient perception (current: {perception}): {value}");
				Logger log = GatherBuddy.Log;
				Logger logger3 = log;
				Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(59, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder3.AppendLiteral("[Auto-Gather] List '");
					builder3.AppendFormatted(list.Name);
					builder3.AppendLiteral("' not enabled: Insufficient perception ");
					builder3.AppendFormatted(perception);
				}
				logger3.Error(builder3);
				return false;
			}
			return true;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger4 = log;
			Logger.ErrorInterpolatedStringHandler builder4 = new Logger.ErrorInterpolatedStringHandler(55, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder4.AppendLiteral("[Auto-Gather] Error validating gatherable perception: ");
				builder4.AppendFormatted(ex.Message);
				builder4.AppendLiteral("\n");
				builder4.AppendFormatted(ex.StackTrace);
			}
			logger4.Error(builder4);
			return true;
		}
	}

	private bool ValidateSingleGatherablePerception(IGatherable item)
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_009d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0182: Unknown result type (might be due to invalid IL or missing references)
		//IL_011e: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f7: Unknown result type (might be due to invalid IL or missing references)
		if (!(item is Gatherable gatherable))
		{
			return true;
		}
		bool isEnabled;
		try
		{
			GatheringItem gatheringData = gatherable.GatheringData;
			int perceptionReq = ((GatheringItem)(ref gatheringData)).PerceptionReq;
			if (perceptionReq == 0)
			{
				return true;
			}
			IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
			uint num = ((localPlayer != null) ? ((ICharacter)localPlayer).ClassJob.RowId : 0u);
			GatheringType gatheringType = gatherable.GatheringType.ToGroup();
			bool flag = num == 16;
			bool flag2 = num == 17;
			Logger log;
			if (!flag && !flag2)
			{
				log = GatherBuddy.Log;
				Logger logger = log;
				Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(99, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[Auto-Gather] Skipping perception validation for ");
					builder.AppendFormatted(gatherable.Name[GatherBuddy.Language]);
					builder.AppendLiteral(" - player not on Miner or Botanist (current job: ");
					builder.AppendFormatted(num);
					builder.AppendLiteral(")");
				}
				logger.Debug(builder);
				return true;
			}
			if ((flag && gatheringType != GatheringType.Miner) || (flag2 && gatheringType != GatheringType.Botanist))
			{
				log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(87, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("[Auto-Gather] Skipping perception validation for ");
					builder2.AppendFormatted(gatherable.Name[GatherBuddy.Language]);
					builder2.AppendLiteral(" - item is for different gathering job");
				}
				logger2.Debug(builder2);
				return true;
			}
			int perception = DiscipleOfLand.Perception;
			log = GatherBuddy.Log;
			Logger logger3 = log;
			Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(59, 3, log, out isEnabled);
			if (isEnabled)
			{
				builder3.AppendLiteral("[Auto-Gather] Validating ");
				builder3.AppendFormatted(gatherable.Name[GatherBuddy.Language]);
				builder3.AppendLiteral(": requires ");
				builder3.AppendFormatted(perceptionReq);
				builder3.AppendLiteral(" perception (current: ");
				builder3.AppendFormatted(perception);
				builder3.AppendLiteral(")");
			}
			logger3.Debug(builder3);
			if (perception < perceptionReq)
			{
				Communicator.PrintError($"[Auto-Gather] Cannot add/enable {gatherable.Name[GatherBuddy.Language]}: Insufficient perception (needs {perceptionReq}, current: {perception})");
				log = GatherBuddy.Log;
				Logger logger4 = log;
				Logger.ErrorInterpolatedStringHandler builder4 = new Logger.ErrorInterpolatedStringHandler(67, 3, log, out isEnabled);
				if (isEnabled)
				{
					builder4.AppendLiteral("[Auto-Gather] Gatherable ");
					builder4.AppendFormatted(gatherable.ItemId);
					builder4.AppendLiteral(" not enabled: Needs ");
					builder4.AppendFormatted(perceptionReq);
					builder4.AppendLiteral(" perception, current: ");
					builder4.AppendFormatted(perception);
				}
				logger4.Error(builder4);
				return false;
			}
			return true;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger5 = log;
			Logger.ErrorInterpolatedStringHandler builder5 = new Logger.ErrorInterpolatedStringHandler(61, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder5.AppendLiteral("[Auto-Gather] Error validating single gatherable perception: ");
				builder5.AppendFormatted(ex.Message);
			}
			logger5.Error(builder5);
			return true;
		}
	}

	private uint? GetCustomPresetBaitId(uint fishId)
	{
		bool isEnabled;
		try
		{
			string text = Dalamud.PluginInterface.ConfigDirectory.Parent?.FullName;
			if (string.IsNullOrEmpty(text))
			{
				return null;
			}
			string path = Path.Combine(text, "AutoHook.json");
			if (!File.Exists(path))
			{
				return null;
			}
			JToken obj = JObject.Parse(File.ReadAllText(path))["HookPresets"];
			JToken obj2 = ((obj != null) ? obj[(object)"CustomPresets"] : null);
			JArray val = (JArray)(object)((obj2 is JArray) ? obj2 : null);
			if (val == null)
			{
				return null;
			}
			foreach (JToken item in val)
			{
				string text2 = ((item == null) ? null : ((object)item[(object)"PresetName"])?.ToString());
				if (text2 == null || !text2.Equals(fishId.ToString(), StringComparison.Ordinal))
				{
					continue;
				}
				object obj3;
				if (item == null)
				{
					obj3 = null;
				}
				else
				{
					JToken obj4 = item[(object)"ExtraCfg"];
					obj3 = ((obj4 != null) ? obj4[(object)"ForcedBaitId"] : null);
				}
				JToken val2 = (JToken)obj3;
				if (val2 == null)
				{
					continue;
				}
				uint num = val2.ToObject<uint>();
				if (num != 0)
				{
					Logger log = GatherBuddy.Log;
					Logger logger = log;
					Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(57, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder.AppendLiteral("[Auto-Gather] Found custom preset for fish ");
						builder.AppendFormatted(fishId);
						builder.AppendLiteral(" with bait ID ");
						builder.AppendFormatted(num);
					}
					logger.Debug(builder);
					return num;
				}
			}
			return null;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(65, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[Auto-Gather] Error reading AutoHook config for bait validation: ");
				builder2.AppendFormatted(ex.Message);
			}
			logger2.Error(builder2);
			return null;
		}
	}

	public void SetFallback(AutoGatherList list, bool value)
	{
		list.Fallback = value;
		Save();
		if (list.Items.Count > 0)
		{
			SetActiveItems();
		}
	}

	public void AddItem(AutoGatherList list, IGatherable item)
	{
		if (list.Add(item))
		{
			if (list.Enabled && !ValidateSingleFishBait(item))
			{
				list.SetEnabled(item, enabled: false);
			}
			if (list.Enabled && !ValidateSingleGatherablePerception(item))
			{
				list.SetEnabled(item, enabled: false);
			}
			Save();
			if (list.Enabled)
			{
				SetActiveItems();
			}
		}
	}

	public void RemoveItem(AutoGatherList list, int idx)
	{
		if (idx >= 0 && idx < list.Items.Count)
		{
			list.RemoveAt(idx);
			Save();
			if (list.Enabled)
			{
				SetActiveItems();
			}
		}
	}

	public void ChangeItem(AutoGatherList list, IGatherable item, int idx)
	{
		if (idx >= 0 && idx < list.Items.Count && list.Replace(idx, item))
		{
			Save();
			if (list.Enabled)
			{
				SetActiveItems();
			}
		}
	}

	public void ChangeQuantity(AutoGatherList list, IGatherable item, uint quantity)
	{
		if (list.SetQuantity(item, quantity))
		{
			Save();
			if (list.Enabled)
			{
				SetActiveItems();
			}
		}
	}

	public void ChangeEnabled(AutoGatherList list, IGatherable item, bool enabled)
	{
		if ((!enabled || !list.Enabled || ValidateSingleFishBait(item)) && (!enabled || !list.Enabled || ValidateSingleGatherablePerception(item)) && list.SetEnabled(item, enabled))
		{
			Save();
			if (list.Enabled)
			{
				SetActiveItems();
			}
		}
	}

	public void MoveItem(AutoGatherList list, int idx1, int idx2)
	{
		if (list.Move(idx1, idx2))
		{
			Save();
			if (list.Enabled)
			{
				SetActiveItems();
			}
		}
	}

	public void MoveItem(AutoGatherList source, AutoGatherList destination, int idx)
	{
		IGatherable gatherable = source.Items[idx];
		uint num = source.Quantities[gatherable];
		if (destination.Add(gatherable, num))
		{
			destination.SetEnabled(gatherable, source.EnabledItems[gatherable]);
			destination.SetPreferredLocation(gatherable, source.PreferredLocations.GetValueOrDefault(gatherable));
		}
		else
		{
			destination.SetQuantity(gatherable, destination.Quantities[gatherable] + num);
		}
		source.RemoveAt(idx);
		Save();
		if (source.Enabled || destination.Enabled)
		{
			SetActiveItems();
		}
	}

	public void ChangePreferredLocation(AutoGatherList list, IGatherable? item, ILocation? location)
	{
		if (item != null && list.SetPreferredLocation(item, location))
		{
			Save();
		}
	}

	public void MoveList(FileSystem<AutoGatherList>.Leaf movedList, FileSystem<AutoGatherList>.Leaf insertAt, bool movedFromUpperPart)
	{
		if (movedList.Parent != insertAt.Parent)
		{
			throw new InvalidOperationException();
		}
		int num = insertAt.Value.Order;
		if (movedFromUpperPart || movedList.Value.Order < num)
		{
			num++;
		}
		foreach (FileSystem<AutoGatherList>.Leaf leaf in movedList.Parent.GetLeaves())
		{
			if (leaf.Value.Order >= num)
			{
				leaf.Value.Order++;
			}
		}
		movedList.Value.Order = num;
		Save();
		this.ListOrderChanged?.Invoke();
	}

	public void MoveListUp(FileSystem<AutoGatherList>.Leaf list)
	{
		MoveListOnce(list, down: false);
	}

	public void MoveListDown(FileSystem<AutoGatherList>.Leaf list)
	{
		MoveListOnce(list, down: true);
	}

	private void MoveListOnce(FileSystem<AutoGatherList>.Leaf list, bool down)
	{
		FileSystem<AutoGatherList>.Leaf leaf = null;
		foreach (FileSystem<AutoGatherList>.Leaf leaf2 in list.Parent.GetLeaves())
		{
			if (leaf2 != list && ((leaf2.Value.Order < list.Value.Order) ^ down) && (leaf == null || ((leaf.Value.Order < leaf2.Value.Order) ^ down)))
			{
				leaf = leaf2;
			}
		}
		if (leaf != null)
		{
			AutoGatherList value = list.Value;
			AutoGatherList value2 = leaf.Value;
			int order = leaf.Value.Order;
			int order2 = list.Value.Order;
			value.Order = order;
			value2.Order = order2;
			Save();
			this.ListOrderChanged?.Invoke();
		}
	}

	public ILocation? GetPreferredLocation(IGatherable item)
	{
		foreach (AutoGatherList item2 in _fileSystem.Select<KeyValuePair<AutoGatherList, FileSystem<AutoGatherList>.Leaf>, AutoGatherList>((KeyValuePair<AutoGatherList, FileSystem<AutoGatherList>.Leaf> kvp) => kvp.Key))
		{
			if (item2.Enabled && !item2.Fallback && item2.PreferredLocations.TryGetValue(item, out ILocation value))
			{
				return value;
			}
		}
		return null;
	}
}
