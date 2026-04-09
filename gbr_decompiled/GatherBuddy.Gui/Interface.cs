using System;
using System.CodeDom.Compiler;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.NativeWrapper;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using ElliLib;
using ElliLib.Classes;
using ElliLib.Extensions;
using ElliLib.Filesystem;
using ElliLib.Filesystem.Selector;
using ElliLib.Log;
using ElliLib.Raii;
using ElliLib.Table;
using ElliLib.Text;
using ElliLib.Text.EndObjects;
using ElliLib.Text.HelperObjects;
using ElliLib.Widgets;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.System.Timer;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Common;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GatherBuddy.Alarms;
using GatherBuddy.AutoGather;
using GatherBuddy.AutoGather.AtkReaders;
using GatherBuddy.AutoGather.Collectables;
using GatherBuddy.AutoGather.Collectables.Data;
using GatherBuddy.AutoGather.Extensions;
using GatherBuddy.AutoGather.Helpers;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.AutoHookIntegration;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.CustomInfo;
using GatherBuddy.Enums;
using GatherBuddy.FishTimer;
using GatherBuddy.GatherGroup;
using GatherBuddy.GatherHelper;
using GatherBuddy.Interfaces;
using GatherBuddy.Levenshtein;
using GatherBuddy.Models;
using GatherBuddy.Plugin;
using GatherBuddy.SeFunctions;
using GatherBuddy.Structs;
using GatherBuddy.Time;
using GatherBuddy.Utility;
using GatherBuddy.Weather;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using Newtonsoft.Json;

namespace GatherBuddy.Gui;

public class Interface : Window, IDisposable
{
	private class AlarmWindowDragDropData
	{
		public AlarmGroup Group;

		public Alarm Alarm;

		public int AlarmIdx;

		public AlarmWindowDragDropData(AlarmGroup group, Alarm alarm, int idx)
		{
			Group = group;
			Alarm = alarm;
			AlarmIdx = idx;
		}
	}

	private class AlarmCache
	{
		public sealed class TimedItemCombo : ClippedSelectableCombo<IGatherable>
		{
			public TimedItemCombo(string label)
				: base("##TimedItem", label, 200f, (IList<IGatherable>)GatherBuddy.UptimeManager.TimedGatherables, (Func<IGatherable, string>)((IGatherable i) => i.Name[GatherBuddy.Language]))
			{
			}
		}

		public sealed class AlarmSelector : ItemSelector<AlarmGroup>
		{
			private readonly AlarmManager _manager;

			public AlarmSelector(AlarmManager manager)
				: base((IList<AlarmGroup>)manager.Alarms, ItemSelector<AlarmGroup>.Flags.All)
			{
				_manager = manager;
			}

			protected override bool Filtered(int idx)
			{
				if (Filter.Length != 0)
				{
					return !Items[idx].Name.Contains(Filter, StringComparison.InvariantCultureIgnoreCase);
				}
				return false;
			}

			protected override bool OnDraw(int idx)
			{
				//IL_003f: Unknown result type (might be due to invalid IL or missing references)
				using (ImRaii.PushId(idx))
				{
					using (ImRaii.PushColor((ImGuiCol)0, ColorId.DisabledText.Value(), !Items[idx].Enabled))
					{
						return ImGui.Selectable(ImU8String.op_Implicit(CheckUnnamed(Items[idx].Name)), idx == CurrentIdx, (ImGuiSelectableFlags)0, default(Vector2));
					}
				}
			}

			protected override bool OnDelete(int idx)
			{
				_manager.DeleteGroup(idx);
				return true;
			}

			protected override bool OnAdd(string name)
			{
				_manager.AddGroup(name);
				return true;
			}

			protected override bool OnClipboardImport(string name, string data)
			{
				if (!AlarmGroup.Config.FromBase64(data, out var cfg))
				{
					return false;
				}
				Alarm alarm;
				AlarmGroup alarmGroup = new AlarmGroup
				{
					Name = name,
					Description = cfg.Description,
					Enabled = false,
					Alarms = (from a in cfg.Alarms
						select (!Alarm.FromConfig(a, out alarm)) ? null : alarm into a
						where a != null
						select a).Cast<Alarm>().ToList()
				};
				if (alarmGroup.Alarms.Count < cfg.Alarms.Count())
				{
					GatherBuddy.Log.Warning("Invalid alarms skipped");
				}
				_manager.AddGroup(alarmGroup);
				return true;
			}

			protected override bool OnDuplicate(string name, int idx)
			{
				AlarmGroup alarmGroup = _manager.Alarms[idx].Clone();
				alarmGroup.Name = name;
				_manager.AddGroup(alarmGroup);
				return true;
			}

			protected override void OnDrop(object? data, int idx)
			{
				if (data is AlarmWindowDragDropData alarmWindowDragDropData)
				{
					AlarmGroup alarmGroup = _plugin.AlarmManager.Alarms[idx];
					_plugin.AlarmManager.DeleteAlarm(alarmWindowDragDropData.Group, alarmWindowDragDropData.AlarmIdx);
					_plugin.AlarmManager.AddAlarm(alarmGroup, alarmWindowDragDropData.Alarm);
				}
			}

			protected override bool OnMove(int idx1, int idx2)
			{
				_manager.MoveGroup(idx1, idx2);
				return idx1 != idx2;
			}
		}

		public static readonly Sounds[] SoundIds = (from s in Enum.GetValues<Sounds>()
			where s != Sounds.Unknown
			select s).ToArray();

		public static readonly string[] SoundIdNames = SoundIds.Select((Sounds s) => (s != Sounds.None) ? $"Sound {s.ToIdx()}" : "No Sound").ToArray();

		public readonly AlarmSelector Selector;

		public readonly TimedItemCombo ItemCombo = new TimedItemCombo(string.Empty);

		public bool EditGroupName;

		public bool EditGroupDesc;

		public string NewName = string.Empty;

		public int NewItemIdx;

		public bool NewEnabled;

		public bool NewPrintMessage;

		public int NewSoundIdx;

		public int NewSecondOffset;

		public int ChangedSecondOffset;

		public int ChangedAlarmIdx = -1;

		public AlarmCache(AlarmManager manager)
		{
			Selector = new AlarmSelector(manager);
		}

		public Alarm CreateAlarm()
		{
			return new Alarm(GatherBuddy.UptimeManager.TimedGatherables[NewItemIdx])
			{
				Enabled = NewEnabled,
				SecondOffset = NewSecondOffset,
				PrintMessage = NewPrintMessage,
				Name = NewName,
				SoundId = SoundIds[NewSoundIdx]
			};
		}
	}

	private sealed class AutoGatherListFileSystemSelector : FileSystemSelector<AutoGatherList, int>
	{
		public override ISortMode<AutoGatherList> SortMode => AutoGatherListsManager.SortMode;

		public float SelectorWidth
		{
			get
			{
				return GatherBuddy.Config.AutoGatherListSelectorWidth * ImGuiHelpers.GlobalScale;
			}
			set
			{
				GatherBuddy.Config.AutoGatherListSelectorWidth = value / ImGuiHelpers.GlobalScale;
				GatherBuddy.Config.Save();
			}
		}

		public AutoGatherListsDragDropData? DragDropItem { get; set; }

		protected override bool FoldersDefaultOpen => false;

		protected override uint ExpandedFolderColor => uint.MaxValue;

		protected override uint CollapsedFolderColor => uint.MaxValue;

		public void RefreshView()
		{
			SetFilterDirty();
		}

		public AutoGatherListFileSystemSelector()
			: base(_plugin.AutoGatherListsManager.FileSystem, Dalamud.Keys, new Logger(), (Action<Exception>?)null, "##AutoGatherListsFileSystem", allowMultipleSelection: false)
		{
			SetFilterDirty();
			AddButton(AddListButton, 0);
			AddButton(ImportFromClipboardButton, 10);
			SubscribeRightClickLeaf(MoveUpContext, 50);
			SubscribeRightClickLeaf(MoveDownContext, 60);
			SubscribeRightClickLeaf(DeleteListContext, 100);
			SubscribeRightClickLeaf(DuplicateListContext, 200);
			SubscribeRightClickLeaf(ToggleListContext, 300);
			SubscribeRightClickLeaf(ExportListContext, 400);
			SubscribeRightClickFolder(CreateFolderContext, 500);
			SubscribeRightClickFolder(DeleteFolderContext, 600);
			UnsubscribeRightClickLeaf(base.RenameLeaf);
			base.PathDropped += OnPathDropped;
		}

		private void OnPathDropped(List<KeyValuePair<string, FileSystem<AutoGatherList>.IPath>> movedPaths, FileSystem<AutoGatherList>.IPath targetPath)
		{
			if (movedPaths.Count == 0)
			{
				return;
			}
			if (movedPaths.Count > 1)
			{
				throw new NotImplementedException();
			}
			if (!(movedPaths[0].Value is FileSystem<AutoGatherList>.Leaf leaf) || !(targetPath is FileSystem<AutoGatherList>.Leaf leaf2))
			{
				return;
			}
			bool movedFromUpperPart = false;
			if (!FileSystem.Find(movedPaths[0].Key, out FileSystem<AutoGatherList>.IPath child))
			{
				if (IsAncestor(leaf2.Parent, child))
				{
					movedFromUpperPart = true;
				}
				else if (!IsAncestor(child, leaf2))
				{
					foreach (FileSystem<AutoGatherList>.IPath allDescendant in FileSystem.Root.GetAllDescendants(SortMode))
					{
						if (allDescendant == child)
						{
							movedFromUpperPart = true;
							break;
						}
						if (allDescendant == leaf2.Parent)
						{
							break;
						}
					}
				}
			}
			_plugin.AutoGatherListsManager.MoveList(leaf, leaf2, movedFromUpperPart);
			Select(leaf, clear: true, 0);
			static bool IsAncestor(FileSystem<AutoGatherList>.IPath ancestor, FileSystem<AutoGatherList>.IPath descendant)
			{
				do
				{
					if (descendant.Parent == ancestor)
					{
						return true;
					}
					descendant = descendant.Parent;
				}
				while (descendant != null);
				return false;
			}
		}

		protected override void HandleDragDrop(FileSystem<AutoGatherList>.IPath path)
		{
			if (DragDropItem != null && ImGuiUtil.IsDropping(AutoGatherListsDragDropData.Label) && path is FileSystem<AutoGatherList>.Leaf leaf)
			{
				AutoGatherList list = DragDropItem.List;
				AutoGatherList value = leaf.Value;
				int itemIdx = DragDropItem.ItemIdx;
				_plugin.AutoGatherListsManager.MoveItem(list, value, itemIdx);
			}
		}

		protected override void DrawLeafName(FileSystem<AutoGatherList>.Leaf leaf, in int state, bool selected)
		{
			//IL_0016: Unknown result type (might be due to invalid IL or missing references)
			//IL_0038: Unknown result type (might be due to invalid IL or missing references)
			AutoGatherList value = leaf.Value;
			ImGuiTreeNodeFlags flags = (ImGuiTreeNodeFlags)(selected ? 777 : 776);
			using (ImRaii.PushColor((ImGuiCol)0, ColorId.DisabledText.Value(), !value.Enabled))
			{
				using (ImRaii.TreeNode(CheckUnnamed(value.Name), flags))
				{
					if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked((ImGuiMouseButton)0))
					{
						_plugin.AutoGatherListsManager.ToggleList(value);
					}
				}
			}
		}

		protected override int GetState(FileSystem<AutoGatherList>.IPath path)
		{
			return 0;
		}

		private void AddListButton(Vector2 size)
		{
			//IL_001e: Unknown result type (might be due to invalid IL or missing references)
			if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61543), size, "Create a new auto-gather list.", disabled: false, icon: true))
			{
				ImGui.OpenPopup(ImU8String.op_Implicit("newListName"), (ImGuiPopupFlags)0);
			}
			string newName = string.Empty;
			if (ImGuiUtil.OpenNameField("newListName", ref newName) && newName.Length > 0)
			{
				AutoGatherList list = new AutoGatherList
				{
					Name = newName
				};
				_plugin.AutoGatherListsManager.AddList(list);
			}
		}

		private void ImportFromClipboardButton(Vector2 size)
		{
			//IL_001e: Unknown result type (might be due to invalid IL or missing references)
			if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)62248), size, "Import an auto-gather list from clipboard.", disabled: false, icon: true))
			{
				ImGui.OpenPopup(ImU8String.op_Implicit("importListName"), (ImGuiPopupFlags)0);
			}
			string newName = string.Empty;
			if (ImGuiUtil.OpenNameField("importListName", ref newName) && newName.Length > 0 && AutoGatherList.Config.FromBase64(ImGuiUtil.GetClipboardText(), out var cfg))
			{
				AutoGatherList.FromConfig(cfg, out AutoGatherList list);
				list.Name = newName;
				_plugin.AutoGatherListsManager.AddList(list);
			}
		}

		private void MoveUpContext(FileSystem<AutoGatherList>.Leaf leaf)
		{
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			if (ImGui.MenuItem(ImU8String.op_Implicit("Move Up"), false, true))
			{
				_plugin.AutoGatherListsManager.MoveListUp(leaf);
			}
		}

		private void MoveDownContext(FileSystem<AutoGatherList>.Leaf leaf)
		{
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			if (ImGui.MenuItem(ImU8String.op_Implicit("Move Down"), false, true))
			{
				_plugin.AutoGatherListsManager.MoveListDown(leaf);
			}
		}

		private void DeleteListContext(FileSystem<AutoGatherList>.Leaf leaf)
		{
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			if (ImGui.MenuItem(ImU8String.op_Implicit("Delete List"), false, true))
			{
				_plugin.AutoGatherListsManager.DeleteList(leaf.Value);
			}
		}

		private void DuplicateListContext(FileSystem<AutoGatherList>.Leaf leaf)
		{
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			if (ImGui.MenuItem(ImU8String.op_Implicit("Duplicate List"), false, true))
			{
				AutoGatherList autoGatherList = leaf.Value.Clone();
				autoGatherList.Name = leaf.Value.Name + " (Copy)";
				_plugin.AutoGatherListsManager.AddList(autoGatherList, leaf.Parent);
			}
		}

		private void ToggleListContext(FileSystem<AutoGatherList>.Leaf leaf)
		{
			//IL_001b: Unknown result type (might be due to invalid IL or missing references)
			AutoGatherList value = leaf.Value;
			if (ImGui.MenuItem(ImU8String.op_Implicit(value.Enabled ? "Disable" : "Enable"), false, true))
			{
				_plugin.AutoGatherListsManager.ToggleList(value);
			}
		}

		private void ExportListContext(FileSystem<AutoGatherList>.Leaf leaf)
		{
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			//IL_0027: Unknown result type (might be due to invalid IL or missing references)
			if (ImGui.MenuItem(ImU8String.op_Implicit("Export to Clipboard"), false, true))
			{
				try
				{
					ImGui.SetClipboardText(ImU8String.op_Implicit(new AutoGatherList.Config(leaf.Value).ToBase64()));
					Communicator.PrintClipboardMessage("Auto-gather list", leaf.Value.Name);
				}
				catch (Exception e)
				{
					Communicator.PrintClipboardMessage("Auto-gather list", leaf.Value.Name, e);
				}
			}
		}

		private void CreateFolderContext(FileSystem<AutoGatherList>.Folder folder)
		{
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			//IL_0018: Unknown result type (might be due to invalid IL or missing references)
			if (ImGui.MenuItem(ImU8String.op_Implicit("Create Subfolder"), false, true))
			{
				ImGui.OpenPopup(ImU8String.op_Implicit("newFolderName"), (ImGuiPopupFlags)0);
			}
			string newName = string.Empty;
			if (ImGuiUtil.OpenNameField("newFolderName", ref newName) && newName.Length > 0)
			{
				_plugin.AutoGatherListsManager.CreateFolder(newName, folder);
			}
		}

		private void DeleteFolderContext(FileSystem<AutoGatherList>.Folder folder)
		{
			//IL_000e: Unknown result type (might be due to invalid IL or missing references)
			if (!folder.IsRoot && ImGui.MenuItem(ImU8String.op_Implicit("Delete Folder"), false, true))
			{
				_plugin.AutoGatherListsManager.DeleteFolder(folder);
			}
		}
	}

	private record AutoGatherListsDragDropData(AutoGatherList List, IGatherable Item, int ItemIdx)
	{
		public static string Label => "AutoGatherListItem";
	}

	private class AutoGatherListsCache : IDisposable
	{
		public readonly AutoGatherListFileSystemSelector Selector = new AutoGatherListFileSystemSelector();

		private HashSet<IGatherable> ExcludedGatherables = new HashSet<IGatherable>();

		public int NewGatherableIdx;

		public bool EditName;

		public bool EditDesc;

		public ReadOnlyCollection<IGatherable> AllGatherables { get; private set; }

		public ReadOnlyCollection<IGatherable> FilteredGatherables { get; private set; }

		public ClippedSelectableCombo<IGatherable> GatherableSelector { get; private set; }

		public AutoGatherListsCache()
		{
			UpdateGatherables();
			WorldData.WorldLocationsChanged += UpdateGatherables;
			_plugin.AutoGatherListsManager.ListOrderChanged += OnListOrderChanged;
		}

		private void OnListOrderChanged()
		{
			Selector.RefreshView();
		}

		public void SetExcludedGatherbales(IEnumerable<IGatherable> exclude)
		{
			HashSet<IGatherable> hashSet = exclude.ToHashSet();
			if (!ExcludedGatherables.SetEquals(hashSet))
			{
				ReadOnlyCollection<IGatherable> newGatherables = AllGatherables.Except(hashSet).ToList().AsReadOnly();
				UpdateGatherables(newGatherables, hashSet);
			}
		}

		private static ReadOnlyCollection<IGatherable> GenAllGatherables()
		{
			return (from g in GatherBuddy.GameData.Gatherables.Values.Where((Gatherable g) => g.NodeList.SelectMany((GatheringNode l) => l.WorldPositions.Values).SelectMany((List<Vector3> p) => p).Any()).Cast<IGatherable>().Concat(GatherBuddy.GameData.Fishes.Values)
				group g by g.ItemId into g
				select g.First() into g
				orderby g.Name[GatherBuddy.Language]
				select g).ToList().AsReadOnly();
		}

		[MemberNotNull("FilteredGatherables")]
		[MemberNotNull("GatherableSelector")]
		[MemberNotNull("AllGatherables")]
		private void UpdateGatherables()
		{
			ReadOnlyCollection<IGatherable> newGatherables = (AllGatherables = GenAllGatherables());
			UpdateGatherables(newGatherables, new HashSet<IGatherable>());
		}

		[MemberNotNull("FilteredGatherables")]
		[MemberNotNull("GatherableSelector")]
		private void UpdateGatherables(ReadOnlyCollection<IGatherable> newGatherables, HashSet<IGatherable> newExcluded)
		{
			while (NewGatherableIdx > 0)
			{
				IGatherable value = FilteredGatherables[NewGatherableIdx];
				int num = newGatherables.IndexOf(value);
				if (num < 0)
				{
					NewGatherableIdx--;
					continue;
				}
				NewGatherableIdx = num;
				break;
			}
			FilteredGatherables = newGatherables;
			ExcludedGatherables = newExcluded;
			GatherableSelector = new ClippedSelectableCombo<IGatherable>("GatherablesSelector", string.Empty, 250f, FilteredGatherables, (IGatherable g) => g.Name[GatherBuddy.Language]);
		}

		public void Dispose()
		{
			WorldData.WorldLocationsChanged -= UpdateGatherables;
			_plugin.AutoGatherListsManager.ListOrderChanged -= OnListOrderChanged;
		}
	}

	public class ConfigPresetsSelector : ItemSelector<ConfigPreset>
	{
		private const string FileName = "actions.json";

		public IReadOnlyCollection<ConfigPreset> Presets => Items.AsReadOnly();

		public ConfigPresetsSelector()
			: base((IList<ConfigPreset>)new List<ConfigPreset>(), ItemSelector<ConfigPreset>.Flags.ButtonMask | ItemSelector<ConfigPreset>.Flags.Filter | ItemSelector<ConfigPreset>.Flags.Move)
		{
			Load();
		}

		protected override bool Filtered(int idx)
		{
			if (Filter.Length != 0)
			{
				return !Items[idx].Name.Contains(Filter, StringComparison.InvariantCultureIgnoreCase);
			}
			return false;
		}

		protected override bool OnDraw(int idx)
		{
			//IL_003f: Unknown result type (might be due to invalid IL or missing references)
			Id val = ImRaii.PushId(idx, true);
			try
			{
				Color val2 = ImRaii.PushColor((ImGuiCol)0, ColorId.DisabledText.Value(), !Items[idx].Enabled);
				try
				{
					bool result = ImGui.Selectable(ImU8String.op_Implicit(CheckUnnamed(Items[idx].Name)), idx == CurrentIdx, (ImGuiSelectableFlags)0, default(Vector2));
					if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked((ImGuiMouseButton)0) && idx != Items.Count - 1)
					{
						Items[idx].Enabled = !Items[idx].Enabled;
						Save();
					}
					return result;
				}
				finally
				{
					((IDisposable)val2)?.Dispose();
				}
			}
			finally
			{
				((IDisposable)val)?.Dispose();
			}
		}

		protected override bool OnDelete(int idx)
		{
			if (idx == Items.Count - 1)
			{
				return false;
			}
			Items.RemoveAt(idx);
			Save();
			return true;
		}

		protected override bool OnAdd(string name)
		{
			Items.Insert(Items.Count - 1, new ConfigPreset
			{
				Name = name
			});
			Save();
			return true;
		}

		protected override bool OnClipboardImport(string name, string data)
		{
			ConfigPreset configPreset = ConfigPreset.FromBase64String(data);
			if (configPreset == null)
			{
				Communicator.PrintError("Failed to load config preset from clipboard. Are you sure it's valid?");
				return false;
			}
			configPreset.Name = name;
			Items.Insert(Items.Count - 1, configPreset);
			Save();
			Communicator.Print("Imported config preset " + configPreset.Name + " from clipboard successfully.");
			return true;
		}

		protected override bool OnDuplicate(string name, int idx)
		{
			ConfigPreset item = Items[idx]with
			{
				Enabled = false,
				Name = name
			};
			Items.Insert(System.Math.Min(idx + 1, Items.Count - 1), item);
			Save();
			return true;
		}

		protected override bool OnMove(int idx1, int idx2)
		{
			idx2 = System.Math.Min(idx2, Items.Count - 2);
			if (idx1 >= Items.Count - 1)
			{
				return false;
			}
			if (idx1 < 0 || idx2 < 0)
			{
				return false;
			}
			global::GatherBuddy.Plugin.Functions.Move(Items, idx1, idx2);
			Save();
			return true;
		}

		public void Save()
		{
			FileInfo fileInfo = global::GatherBuddy.Plugin.Functions.ObtainSaveFile("actions.json");
			if (fileInfo == null)
			{
				return;
			}
			try
			{
				string contents = JsonConvert.SerializeObject((object)Items, (Formatting)1);
				File.WriteAllText(fileInfo.FullName, contents);
			}
			catch (Exception t)
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(39, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Error serializing config presets data:\n");
					builder.AppendFormatted(t);
				}
				log.Error(builder);
			}
		}

		private void Load()
		{
			try
			{
				List<ConfigPreset> list = null;
				FileInfo fileInfo = global::GatherBuddy.Plugin.Functions.ObtainSaveFile("actions.json");
				if (fileInfo != null && fileInfo.Exists)
				{
					list = JsonConvert.DeserializeObject<List<ConfigPreset>>(File.ReadAllText(fileInfo.FullName));
				}
				if (list != null && list.Count > 0)
				{
					foreach (ConfigPreset item in list)
					{
						MigrateHQItemIds(item);
						Items.Add(item);
					}
					Items[Items.Count - 1] = Items[Items.Count - 1].MakeDefault();
				}
				else
				{
					Items.Add(new ConfigPreset().MakeDefault());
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
					builder.AppendLiteral("Error loading config presets, creating default: ");
					builder.AppendFormatted(t);
				}
				logger.Error(builder);
				Items.Clear();
				try
				{
					Items.Add(new ConfigPreset().MakeDefault());
				}
				catch (Exception t2)
				{
					log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(40, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("Critical error creating default preset: ");
						builder2.AppendFormatted(t2);
					}
					logger2.Error(builder2);
				}
			}
		}

		private static void MigrateHQItemIds(ConfigPreset preset)
		{
			MigrateConsumableItemId(preset.Consumables.Cordial);
			MigrateConsumableItemId(preset.Consumables.Food);
			MigrateConsumableItemId(preset.Consumables.Potion);
			MigrateConsumableItemId(preset.Consumables.Manual);
			MigrateConsumableItemId(preset.Consumables.SquadronManual);
			MigrateConsumableItemId(preset.Consumables.SquadronPass);
		}

		private static void MigrateConsumableItemId(ConfigPreset.ActionConfigConsumable consumable)
		{
			if (consumable.ItemId >= 100000 && consumable.ItemId < 1000000)
			{
				consumable.ItemId = consumable.ItemId - 100000 + 1000000;
			}
		}

		public ConfigPreset Match(IGatherable? item)
		{
			ConfigPreset configPreset = Items.Last();
			if (item != null)
			{
				return (from i in Items.SkipLast(1)
					where i.Match(item)
					select i).FirstOrDefault(configPreset);
			}
			return configPreset;
		}
	}

	private static class ConfigFunctions
	{
		public static Interface _base = null;

		private static string _fishFilterText = "";

		private static Fish? _selectedFish = null;

		private static string _presetName = "";

		private static string _scripShopFilterText = "";

		private const string ChatInformationString = "Note that the message only gets printed to your chat log, regardless of the selected channel - other people will not see your 'Say' message.";

		public static void DrawSetInput(string jobName, string oldName, Action<string> setName)
		{
			//IL_0029: Unknown result type (might be due to invalid IL or missing references)
			string text = oldName;
			ImGui.SetNextItemWidth(SetInputWidth);
			ImU8String val = default(ImU8String);
			((ImU8String)(ref val))._002Ector(4, 1);
			((ImU8String)(ref val)).AppendFormatted<string>(jobName);
			((ImU8String)(ref val)).AppendLiteral(" Set");
			if (ImGui.InputText(val, ref text, 15, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null) && text != oldName)
			{
				setName(text);
				GatherBuddy.Config.Save();
			}
			bool isEnabled;
			HoverTooltipStringHandler tooltip = new HoverTooltipStringHandler(64, 1, out isEnabled);
			if (isEnabled)
			{
				tooltip.AppendLiteral("Set the name of your ");
				tooltip.AppendFormatted(jobName.ToLowerInvariant());
				tooltip.AppendLiteral(" set. Can also be the numerical id instead.");
			}
			ImGuiUtil.HoverTooltip(tooltip);
		}

		private static void DrawCheckbox(string label, string description, bool oldValue, Action<bool> setter)
		{
			if (ImGuiUtil.Checkbox(label, description, oldValue, setter, (ImGuiHoveredFlags)0))
			{
				GatherBuddy.Config.Save();
			}
		}

		private static void DrawChatTypeSelector(string label, string description, XivChatType currentValue, Action<XivChatType> setter)
		{
			//IL_000c: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(SetInputWidth);
			if (Widget.DrawChatTypeSelector(label, description, currentValue, setter))
			{
				GatherBuddy.Config.Save();
			}
		}

		public static void DrawAutoGatherBox()
		{
			DrawCheckbox("Enable Gathering Window Interaction (DISABLING THIS IS UNSUPPORTED)", "Toggle whether to automatically gather items. (Disable this for 'nav only mode')", GatherBuddy.Config.AutoGatherConfig.DoGathering, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.DoGathering = b;
			});
		}

		public static void DrawTeleportToNextNodeBox()
		{
			DrawCheckbox("Teleport to next timed item", "Teleport to an upcoming timed node or fishing spot and wait at the Aetheryte when there is nothing else to gather\nThis option has priority over going home when idle.", GatherBuddy.Config.AutoGatherConfig.TeleportToNextNode, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.TeleportToNextNode = b;
			});
		}

		public static void DrawGoHomeBox()
		{
			DrawCheckbox("Go home when done", "Uses the '/li auto' command to take you home when done gathering", GatherBuddy.Config.AutoGatherConfig.GoHomeWhenDone, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.GoHomeWhenDone = b;
			});
			ImGui.SameLine();
			ImGuiEx.PluginAvailabilityIndicator(new global::_003C_003Ez__ReadOnlySingleElementList<ImGuiEx.RequiredPluginInfo>(new ImGuiEx.RequiredPluginInfo("Lifestream")));
			DrawCheckbox("Go home when idle", "Uses the '/li auto' command to take you home when waiting for timed nodes", GatherBuddy.Config.AutoGatherConfig.GoHomeWhenIdle, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.GoHomeWhenIdle = b;
			});
			ImGui.SameLine();
			ImGuiEx.PluginAvailabilityIndicator(new global::_003C_003Ez__ReadOnlySingleElementList<ImGuiEx.RequiredPluginInfo>(new ImGuiEx.RequiredPluginInfo("Lifestream")));
		}

		public static void DrawUseSkillsForFallabckBox()
		{
			DrawCheckbox("Use skills for fallback items", "Use skills when gathering items from fallback presets", GatherBuddy.Config.AutoGatherConfig.UseSkillsForFallbackItems, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.UseSkillsForFallbackItems = b;
			});
		}

		public static void DrawAbandonNodesBox()
		{
			DrawCheckbox("Abandon nodes without needed items", "Stop gathering and abandon the node when you have gathered enough items,\nor if the node didn't have any needed items on the first place.", GatherBuddy.Config.AutoGatherConfig.AbandonNodes, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.AbandonNodes = b;
			});
		}

		public static void DrawCheckRetainersBox()
		{
			DrawCheckbox("Check Retainer Inventories", "Use Allagan Tools to check retainer inventories when doing inventory calculations", GatherBuddy.Config.AutoGatherConfig.CheckRetainers, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.CheckRetainers = b;
			});
			ImGui.SameLine();
			ImGuiEx.PluginAvailabilityIndicator(new global::_003C_003Ez__ReadOnlySingleElementList<ImGuiEx.RequiredPluginInfo>(new ImGuiEx.RequiredPluginInfo("InventoryTools", "Allagan Tools")));
		}

		public static void DrawHonkVolumeSlider()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0030: Unknown result type (might be due to invalid IL or missing references)
			//IL_0036: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(150f);
			int num = GatherBuddy.Config.AutoGatherConfig.SoundPlaybackVolume;
			if (ImGui.DragInt(ImU8String.op_Implicit("Playback Volume"), ref num, 1f, 0, 100, default(ImU8String), (ImGuiSliderFlags)0))
			{
				if (num < 0)
				{
					num = 0;
				}
				else if (num > 100)
				{
					num = 100;
				}
				GatherBuddy.Config.AutoGatherConfig.SoundPlaybackVolume = num;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("The volume of the sound played when auto-gathering shuts down because your list is complete.\nHold CTRL and click to enter custom value", (ImGuiHoveredFlags)0);
		}

		public static void DrawHonkModeBox()
		{
			DrawCheckbox("Play a sound when done gathering", "Play a sound when auto-gathering shuts down because your list is complete", GatherBuddy.Config.AutoGatherConfig.HonkMode, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.HonkMode = b;
			});
		}

		public static void DrawRepairBox()
		{
			DrawCheckbox("Repair gear when needed", "Repair gear when it is almost broken", GatherBuddy.Config.AutoGatherConfig.DoRepair, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.DoRepair = b;
			});
		}

		public static void DrawRepairThreshold()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0030: Unknown result type (might be due to invalid IL or missing references)
			//IL_0036: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(150f);
			int repairThreshold = GatherBuddy.Config.AutoGatherConfig.RepairThreshold;
			if (ImGui.DragInt(ImU8String.op_Implicit("Repair Threshold"), ref repairThreshold, 1f, 1, 100, default(ImU8String), (ImGuiSliderFlags)0))
			{
				GatherBuddy.Config.AutoGatherConfig.RepairThreshold = repairThreshold;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("The percentage of durability at which you will repair your gear.", (ImGuiHoveredFlags)0);
		}

		public static void DrawFishingSpotMinutes()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0030: Unknown result type (might be due to invalid IL or missing references)
			//IL_0036: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(150f);
			int maxFishingSpotMinutes = GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes;
			if (ImGui.DragInt(ImU8String.op_Implicit("Max Fishing Spot Minutes"), ref maxFishingSpotMinutes, 1f, 1, 40, default(ImU8String), (ImGuiSliderFlags)0))
			{
				GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes = maxFishingSpotMinutes;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("The maximum number of minutes you will fish at a fishing spot.", (ImGuiHoveredFlags)0);
		}

		public static void DrawAutoretainerBox()
		{
			DrawCheckbox("Wait for AutoRetainer Multi-mode", "Pause GBR automatically when AutoRetainer has retainers to process during Multi-mode", GatherBuddy.Config.AutoGatherConfig.AutoRetainerMultiMode, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.AutoRetainerMultiMode = b;
			});
			ImGui.SameLine();
			ImGuiEx.PluginAvailabilityIndicator(new global::_003C_003Ez__ReadOnlySingleElementList<ImGuiEx.RequiredPluginInfo>(new ImGuiEx.RequiredPluginInfo("AutoRetainer")));
		}

		public static void DrawAutoretainerThreshold()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			//IL_0039: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(150f);
			int autoRetainerMultiModeThreshold = GatherBuddy.Config.AutoGatherConfig.AutoRetainerMultiModeThreshold;
			if (ImGui.DragInt(ImU8String.op_Implicit("AutoRetainer Threshold (Seconds)"), ref autoRetainerMultiModeThreshold, 1f, 0, 3600, default(ImU8String), (ImGuiSliderFlags)0))
			{
				GatherBuddy.Config.AutoGatherConfig.AutoRetainerMultiModeThreshold = autoRetainerMultiModeThreshold;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("How many seconds before a retainer venture completes GBR should pause and wait for MultiMode.", (ImGuiHoveredFlags)0);
		}

		public static void DrawAutoretainerTimedNodeDelayBox()
		{
			DrawCheckbox("Delay AutoRetainer for timed nodes", "Wait to process retainers until after active/upcoming timed nodes are gathered.", GatherBuddy.Config.AutoGatherConfig.AutoRetainerDelayForTimedNodes, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.AutoRetainerDelayForTimedNodes = b;
			});
		}

		public static void DrawLifestreamCommandTextInput()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(150f);
			string text = GatherBuddy.Config.AutoGatherConfig.LifestreamCommand;
			if (ImGui.InputText(ImU8String.op_Implicit("Lifestream Command"), ref text, 100, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null))
			{
				if (string.IsNullOrEmpty(text))
				{
					text = "auto";
				}
				GatherBuddy.Config.AutoGatherConfig.LifestreamCommand = text;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("The command used when idling or done gathering. DO NOT include '/li'\nBe careful when changing this, GBR does not validate this command!", (ImGuiHoveredFlags)0);
		}

		public static void DrawFishCollectionBox()
		{
			DrawCheckbox("Opt-in to fishing data collection", "With this enabled, whenever you catch a fish the data for that fish will be uploaded to a remote server\nThe purpose of this data collection is to allow for a usable auto-fishing feature to be built\nNo personal information about you or your character will be collected, only data relevant to the caught fish\nYou can opt-out again at any time by simply disabling this checkbox.", GatherBuddy.Config.AutoGatherConfig.FishDataCollection, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.FishDataCollection = b;
			});
		}

		public static void DrawMaterialExtraction()
		{
			DrawCheckbox("Enable materia extraction", "Automatically extract materia from items with a complete spiritbond", GatherBuddy.Config.AutoGatherConfig.DoMaterialize, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.DoMaterialize = b;
			});
		}

		public static void DrawAetherialReduction()
		{
			DrawCheckbox("Enable Aetherial Reduction", "Automatically perform Aetherial Reduction when idling or if the number of free inventory slots drops below 20", GatherBuddy.Config.AutoGatherConfig.DoReduce, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.DoReduce = b;
			});
		}

		public static void DrawAlwaysReduceAllItemsBox()
		{
			DrawCheckbox("Always Reduce All Items", "When unchecked: If the number of free inventory slots drops below 20 while gathering,\nemergency aetherial reduction is performed for only one item type.\nWhen checked: Emergency aetherial reduction is performed for all items at once.", GatherBuddy.Config.AutoGatherConfig.AlwaysReduceAllItems, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.AlwaysReduceAllItems = b;
			});
		}

		public static void DrawUseFlagBox()
		{
			DrawCheckbox("Disable map marker navigation", "Whether or not to navigate using map markers (timed nodes only)", GatherBuddy.Config.AutoGatherConfig.DisableFlagPathing, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.DisableFlagPathing = b;
			});
		}

		public static void DrawFarNodeFilterDistance()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0037: Unknown result type (might be due to invalid IL or missing references)
			//IL_003d: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(150f);
			float farNodeFilterDistance = GatherBuddy.Config.AutoGatherConfig.FarNodeFilterDistance;
			if (ImGui.DragFloat(ImU8String.op_Implicit("Far Node Filter Distance"), ref farNodeFilterDistance, 0.1f, 0.1f, 100f, default(ImU8String), (ImGuiSliderFlags)0))
			{
				GatherBuddy.Config.AutoGatherConfig.FarNodeFilterDistance = farNodeFilterDistance;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("When looking for non-empty nodes GBR will filter out any nodes that are closer to you than this. Prevents checking nodes you can already see are empty.", (ImGuiHoveredFlags)0);
		}

		public static void DrawTimedNodePrecog()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			//IL_0039: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(150f);
			int timedNodePrecog = GatherBuddy.Config.AutoGatherConfig.TimedNodePrecog;
			if (ImGui.DragInt(ImU8String.op_Implicit("Timed Node Precognition (Seconds)"), ref timedNodePrecog, 1f, 0, 600, default(ImU8String), (ImGuiSliderFlags)0))
			{
				GatherBuddy.Config.AutoGatherConfig.TimedNodePrecog = timedNodePrecog;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("How far in advance of the node actually being up GBR should consider the node to be up", (ImGuiHoveredFlags)0);
		}

		public static void DrawExecutionDelay()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			//IL_0039: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(150f);
			int executionDelay = (int)GatherBuddy.Config.AutoGatherConfig.ExecutionDelay;
			if (ImGui.DragInt(ImU8String.op_Implicit("Execution delay (Milliseconds)"), ref executionDelay, 1f, 0, 1500, default(ImU8String), (ImGuiSliderFlags)0))
			{
				GatherBuddy.Config.AutoGatherConfig.ExecutionDelay = (uint)System.Math.Min(System.Math.Max(0, executionDelay), 10000);
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("Delay executing each action by the specified amount.", (ImGuiHoveredFlags)0);
		}

		public static void DrawUseGivingLandOnCooldown()
		{
			DrawCheckbox("Gather any crystals when The Giving Land is off cooldown", "Gather random crystals on any regular node when The Giving Land is avaiable regardles of current target item.", GatherBuddy.Config.AutoGatherConfig.UseGivingLandOnCooldown, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.UseGivingLandOnCooldown = b;
			});
		}

		public static void DrawMountUpDistance()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0037: Unknown result type (might be due to invalid IL or missing references)
			//IL_003d: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(150f);
			float mountUpDistance = GatherBuddy.Config.AutoGatherConfig.MountUpDistance;
			if (ImGui.DragFloat(ImU8String.op_Implicit("Mount Up Distance"), ref mountUpDistance, 0.1f, 0.1f, 100f, default(ImU8String), (ImGuiSliderFlags)0))
			{
				GatherBuddy.Config.AutoGatherConfig.MountUpDistance = mountUpDistance;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("The distance at which you will mount up to move to a node.", (ImGuiHoveredFlags)0);
		}

		public static void DrawLandingDistance()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0037: Unknown result type (might be due to invalid IL or missing references)
			//IL_003d: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(150f);
			float landingDistance = GatherBuddy.Config.AutoGatherConfig.LandingDistance;
			if (ImGui.DragFloat(ImU8String.op_Implicit("Landing Distance"), ref landingDistance, 0.1f, 0f, 50f, default(ImU8String), (ImGuiSliderFlags)0))
			{
				GatherBuddy.Config.AutoGatherConfig.LandingDistance = landingDistance;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("The fixed distance from the node at which you will try to land.\n\nUsed when random landing positions are disabled, or when no collected data is available.\n\nLow values increase the chance of being unable to dismount properly.\nHigh values may produce weird-looking paths.\nReasonable values are between 4 and 8 yalms.", (ImGuiHoveredFlags)0);
		}

		public static void DrawMoveWhileMounting()
		{
			DrawCheckbox("Move while mounting up", "Begin pathfinding to the next node while summoning a mount", GatherBuddy.Config.AutoGatherConfig.MoveWhileMounting, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.MoveWhileMounting = b;
			});
		}

		public static void DrawAntiStuckCooldown()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0037: Unknown result type (might be due to invalid IL or missing references)
			//IL_003d: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(150f);
			float navResetCooldown = GatherBuddy.Config.AutoGatherConfig.NavResetCooldown;
			if (ImGui.DragFloat(ImU8String.op_Implicit("Anti-Stuck Cooldown"), ref navResetCooldown, 0.1f, 0.1f, 10f, default(ImU8String), (ImGuiSliderFlags)0))
			{
				GatherBuddy.Config.AutoGatherConfig.NavResetCooldown = navResetCooldown;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("The time in seconds before the navigation system will reset if you are stuck.", (ImGuiHoveredFlags)0);
		}

		public static void DrawForceWalkingBox()
		{
			DrawCheckbox("Force Walking", "Force walking to nodes instead of using mounts.", GatherBuddy.Config.AutoGatherConfig.ForceWalking, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.ForceWalking = b;
			});
		}

		public static void DrawDisableRandomLandingPositionsBox()
		{
			DrawCheckbox("Disable Random Landing Positions", "GBR automatically collects player gathering positions as landing positions (offsets).\nWhen unchecked: Lands at random position where players were observed gathering.\nWhen checked: Uses the fixed landing distance instead.\n", GatherBuddy.Config.AutoGatherConfig.DisableRandomLandingPositions, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.DisableRandomLandingPositions = b;
			});
		}

		public static void DrawUseNavigationBox()
		{
			DrawCheckbox("Use vnavmesh Navigation", "Use vnavmesh Navigation to move your character automatically", GatherBuddy.Config.AutoGatherConfig.UseNavigation, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.UseNavigation = b;
			});
		}

		public static void DrawStuckThreshold()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0037: Unknown result type (might be due to invalid IL or missing references)
			//IL_003d: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(150f);
			float navResetThreshold = GatherBuddy.Config.AutoGatherConfig.NavResetThreshold;
			if (ImGui.DragFloat(ImU8String.op_Implicit("Stuck Threshold"), ref navResetThreshold, 0.1f, 0.1f, 10f, default(ImU8String), (ImGuiSliderFlags)0))
			{
				GatherBuddy.Config.AutoGatherConfig.NavResetThreshold = navResetThreshold;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("The time in seconds before the navigation system will consider you stuck.", (ImGuiHoveredFlags)0);
		}

		public static void DrawSortingMethodCombo()
		{
			//IL_0059: Unknown result type (might be due to invalid IL or missing references)
			//IL_009c: Unknown result type (might be due to invalid IL or missing references)
			AutoGatherConfig.SortingType sortingMethod = GatherBuddy.Config.AutoGatherConfig.SortingMethod;
			ImGui.SetNextItemWidth(150f);
			using ImRaii.IEndObject endObject = ImRaii.Combo("Item Sorting Method", sortingMethod.ToString());
			ImGuiUtil.HoverTooltip("What method to use when sorting items internally", (ImGuiHoveredFlags)0);
			if (!(!endObject))
			{
				if (ImGui.Selectable(ImU8String.op_Implicit(AutoGatherConfig.SortingType.Location.ToString()), sortingMethod == AutoGatherConfig.SortingType.Location, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					GatherBuddy.Config.AutoGatherConfig.SortingMethod = AutoGatherConfig.SortingType.Location;
					GatherBuddy.Config.Save();
				}
				if (ImGui.Selectable(ImU8String.op_Implicit(AutoGatherConfig.SortingType.None.ToString()), sortingMethod == AutoGatherConfig.SortingType.None, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					GatherBuddy.Config.AutoGatherConfig.SortingMethod = AutoGatherConfig.SortingType.None;
					GatherBuddy.Config.Save();
				}
			}
		}

		public static void DrawOpenOnStartBox()
		{
			DrawCheckbox("Open Config UI On Start", "Toggle whether the GatherBuddy GUI should be visible after you start the game.", GatherBuddy.Config.OpenOnStart, delegate(bool b)
			{
				GatherBuddy.Config.OpenOnStart = b;
			});
		}

		public static void DrawLockPositionBox()
		{
			DrawCheckbox("Lock Config UI Movement", "Toggle whether the GatherBuddy GUI movement should be locked.", GatherBuddy.Config.MainWindowLockPosition, delegate(bool b)
			{
				GatherBuddy.Config.MainWindowLockPosition = b;
				_base.UpdateFlags();
			});
		}

		public static void DrawLockResizeBox()
		{
			DrawCheckbox("Lock Config UI Size", "Toggle whether the GatherBuddy GUI size should be locked.", GatherBuddy.Config.MainWindowLockResize, delegate(bool b)
			{
				GatherBuddy.Config.MainWindowLockResize = b;
				_base.UpdateFlags();
			});
		}

		public static void DrawRespectEscapeBox()
		{
			DrawCheckbox("Escape Closes Main Window", "Toggle whether pressing escape while having the main window focused shall close it.", GatherBuddy.Config.CloseOnEscape, delegate(bool b)
			{
				GatherBuddy.Config.CloseOnEscape = b;
				_base.UpdateFlags();
			});
		}

		public static void DrawGearChangeBox()
		{
			DrawCheckbox("Enable Gear Change", "Toggle whether to automatically switch gear to the correct job gear for a node.\nUses Miner Set, Botanist Set and Fisher Set.", GatherBuddy.Config.UseGearChange, delegate(bool b)
			{
				GatherBuddy.Config.UseGearChange = b;
			});
		}

		public static void DrawTeleportBox()
		{
			DrawCheckbox("Enable Teleport", "Toggle whether to automatically teleport to a chosen node.", GatherBuddy.Config.UseTeleport, delegate(bool b)
			{
				GatherBuddy.Config.UseTeleport = b;
			});
		}

		public static void DrawMapOpenBox()
		{
			DrawCheckbox("Open Map With Location", "Toggle whether to automatically open the map of the territory of the chosen node with its gathering location highlighted.", GatherBuddy.Config.UseCoordinates, delegate(bool b)
			{
				GatherBuddy.Config.UseCoordinates = b;
			});
		}

		public static void DrawPlaceMarkerBox()
		{
			DrawCheckbox("Place Flag Marker on Map", "Toggle whether to automatically set a red flag marker on the approximate location of the chosen node without opening the map.", GatherBuddy.Config.UseFlag, delegate(bool b)
			{
				GatherBuddy.Config.UseFlag = b;
			});
		}

		public static void DrawMapMarkerPrintBox()
		{
			DrawCheckbox("Print Map Location", "Toggle whether to automatically write a map link to the approximate location of the chosen node to chat.", GatherBuddy.Config.WriteCoordinates, delegate(bool b)
			{
				GatherBuddy.Config.WriteCoordinates = b;
			});
		}

		public static void DrawPlaceWaymarkBox()
		{
			DrawCheckbox("Place Custom Waymarks", "Toggle whether to place custom Waymarks you set manually set up for certain locations.", GatherBuddy.Config.PlaceCustomWaymarks, delegate(bool b)
			{
				GatherBuddy.Config.PlaceCustomWaymarks = b;
			});
		}

		public static void DrawPrintUptimesBox()
		{
			DrawCheckbox("Print Node Uptimes On Gather", "Print the uptimes of nodes you try to /gather in the chat if they are not always up.", GatherBuddy.Config.PrintUptime, delegate(bool b)
			{
				GatherBuddy.Config.PrintUptime = b;
			});
		}

		public static void DrawSkipTeleportBox()
		{
			DrawCheckbox("Skip Nearby Teleports", "Skips teleports if you are in the same map and closer to the target than the selected aetheryte already.", GatherBuddy.Config.SkipTeleportIfClose, delegate(bool b)
			{
				GatherBuddy.Config.SkipTeleportIfClose = b;
			});
		}

		public static void DrawShowStatusLineBox()
		{
			DrawCheckbox("Show Status Line", "Show a status line below the gatherables and fish tables.", GatherBuddy.Config.ShowStatusLine, delegate(bool v)
			{
				GatherBuddy.Config.ShowStatusLine = v;
			});
		}

		public static void DrawHideClippyBox()
		{
			DrawCheckbox("Hide GatherClippy Button", "Permanently hide the GatherClippy Button in the Gatherables and Fish tabs.", GatherBuddy.Config.HideClippy, delegate(bool v)
			{
				GatherBuddy.Config.HideClippy = v;
			});
		}

		public static void DrawPrintTypeSelector()
		{
			//IL_000f: Unknown result type (might be due to invalid IL or missing references)
			DrawChatTypeSelector("Chat Type for Messages", "The chat type used to print regular messages issued by GatherBuddy.\nNote that the message only gets printed to your chat log, regardless of the selected channel - other people will not see your 'Say' message.", GatherBuddy.Config.ChatTypeMessage, delegate(XivChatType t)
			{
				//IL_0005: Unknown result type (might be due to invalid IL or missing references)
				GatherBuddy.Config.ChatTypeMessage = t;
			});
		}

		public static void DrawErrorTypeSelector()
		{
			//IL_000f: Unknown result type (might be due to invalid IL or missing references)
			DrawChatTypeSelector("Chat Type for Errors", "The chat type used to print error messages issued by GatherBuddy.\nNote that the message only gets printed to your chat log, regardless of the selected channel - other people will not see your 'Say' message.", GatherBuddy.Config.ChatTypeError, delegate(XivChatType t)
			{
				//IL_0005: Unknown result type (might be due to invalid IL or missing references)
				GatherBuddy.Config.ChatTypeError = t;
			});
		}

		public static void DrawContextMenuBox()
		{
			DrawCheckbox("Add In-Game Context Menus", "Add a 'Gather' entry to in-game right-click context menus for gatherable items.", GatherBuddy.Config.AddIngameContextMenus, delegate(bool b)
			{
				GatherBuddy.Config.AddIngameContextMenus = b;
				if (b)
				{
					_plugin.ContextMenu.Enable();
				}
				else
				{
					_plugin.ContextMenu.Disable();
				}
			});
		}

		public static void DrawPreferredJobSelect()
		{
			//IL_0057: Unknown result type (might be due to invalid IL or missing references)
			//IL_009a: Unknown result type (might be due to invalid IL or missing references)
			//IL_00dd: Unknown result type (might be due to invalid IL or missing references)
			GatheringType preferredGatheringType = GatherBuddy.Config.PreferredGatheringType;
			string previewValue = ((preferredGatheringType == GatheringType.Multiple) ? "No Preference" : preferredGatheringType.ToString());
			ImGui.SetNextItemWidth(SetInputWidth);
			using ImRaii.IEndObject endObject = ImRaii.Combo("Preferred Job", previewValue);
			ImGuiUtil.HoverTooltip("Choose your job preference when gathering items that can be gathered by miners as well as botanists.\nThis effectively turns the regular gather command to /gathermin or /gatherbtn when an item can be gathered by both, ignoring the other options even on successive tries.", (ImGuiHoveredFlags)0);
			if (!(!endObject))
			{
				if (ImGui.Selectable(ImU8String.op_Implicit("No Preference"), preferredGatheringType == GatheringType.Multiple, (ImGuiSelectableFlags)0, default(Vector2)) && preferredGatheringType != GatheringType.Multiple)
				{
					GatherBuddy.Config.PreferredGatheringType = GatheringType.Multiple;
					GatherBuddy.Config.Save();
				}
				if (ImGui.Selectable(ImU8String.op_Implicit(GatheringType.Miner.ToString()), preferredGatheringType == GatheringType.Miner, (ImGuiSelectableFlags)0, default(Vector2)) && preferredGatheringType != GatheringType.Miner)
				{
					GatherBuddy.Config.PreferredGatheringType = GatheringType.Miner;
					GatherBuddy.Config.Save();
				}
				if (ImGui.Selectable(ImU8String.op_Implicit(GatheringType.Botanist.ToString()), preferredGatheringType == GatheringType.Botanist, (ImGuiSelectableFlags)0, default(Vector2)) && preferredGatheringType != GatheringType.Botanist)
				{
					GatherBuddy.Config.PreferredGatheringType = GatheringType.Botanist;
					GatherBuddy.Config.Save();
				}
			}
		}

		public static void DrawPrintClipboardBox()
		{
			DrawCheckbox("Print Clipboard Information", "Print to the chat whenever you save an object to the clipboard. Failures will be printed regardless.", GatherBuddy.Config.PrintClipboardMessages, delegate(bool b)
			{
				GatherBuddy.Config.PrintClipboardMessages = b;
			});
		}

		public static void DrawWeatherTabNamesBox()
		{
			DrawCheckbox("Show Names in Weather Tab", "Toggle whether to write the names in the table for the weather tab, or just the icons with names on hover.", GatherBuddy.Config.ShowWeatherNames, delegate(bool b)
			{
				GatherBuddy.Config.ShowWeatherNames = b;
			});
		}

		public static void DrawAlarmToggle()
		{
			DrawCheckbox("Enable Alarms", "Toggle all alarms on or off.", GatherBuddy.Config.AlarmsEnabled, delegate(bool b)
			{
				if (b)
				{
					_plugin.AlarmManager.Enable();
				}
				else
				{
					_plugin.AlarmManager.Disable();
				}
			});
		}

		public static void DrawAlarmsInDutyToggle()
		{
			DrawCheckbox("Enable Alarms in Duty", "Set whether alarms should trigger while you are bound by a duty.", GatherBuddy.Config.AlarmsInDuty, delegate(bool b)
			{
				GatherBuddy.Config.AlarmsInDuty = b;
			});
		}

		public static void DrawAlarmsOnlyWhenLoggedInToggle()
		{
			DrawCheckbox("Enable Alarms Only In-Game", "Set whether alarms should trigger while you are not logged into any character.", GatherBuddy.Config.AlarmsOnlyWhenLoggedIn, delegate(bool b)
			{
				GatherBuddy.Config.AlarmsOnlyWhenLoggedIn = b;
			});
		}

		private static void DrawAlarmPicker(string label, string description, Sounds current, Action<Sounds> setter)
		{
			//IL_0013: Unknown result type (might be due to invalid IL or missing references)
			int num = (int)current;
			ImGui.SetNextItemWidth(90f * ImGuiHelpers.GlobalScale);
			if (ImGui.Combo(new ImU8String(label), ref num, (ReadOnlySpan<string>)AlarmCache.SoundIdNames, -1))
			{
				setter((Sounds)num);
			}
			ImGuiUtil.HoverTooltip(description, (ImGuiHoveredFlags)0);
		}

		public static void DrawWeatherAlarmPicker()
		{
			DrawAlarmPicker("Weather Change Alarm", "Choose a sound that is played every 8 Eorzea hours on regular weather changes.", GatherBuddy.Config.WeatherAlarm, _plugin.AlarmManager.SetWeatherAlarm);
		}

		public static void DrawHourAlarmPicker()
		{
			DrawAlarmPicker("Eorzea Hour Change Alarm", "Choose a sound that is played every time the current Eorzea hour changes.", GatherBuddy.Config.HourAlarm, _plugin.AlarmManager.SetHourAlarm);
		}

		public static void DrawFishTimerBox()
		{
			DrawCheckbox("Show Fish Timer", "Toggle whether to show the fish timer window while fishing.", GatherBuddy.Config.ShowFishTimer, delegate(bool b)
			{
				GatherBuddy.Config.ShowFishTimer = b;
			});
		}

		public static void DrawFishTimerEditBox()
		{
			DrawCheckbox("Edit Fish Timer", "Enable editing the fish timer window.", GatherBuddy.Config.FishTimerEdit, delegate(bool b)
			{
				GatherBuddy.Config.FishTimerEdit = b;
			});
		}

		public static void DrawFishTimerClickthroughBox()
		{
			DrawCheckbox("Enable Fish Timer Clickthrough", "Allow clicking through the fish timer and disabling the context menus instead.", GatherBuddy.Config.FishTimerClickthrough, delegate(bool b)
			{
				GatherBuddy.Config.FishTimerClickthrough = b;
			});
		}

		public static void DrawFishTimerHideBox()
		{
			DrawCheckbox("Hide Uncaught Fish in Fish Timer", "Hide all fish from the fish timer window that have not been recorded with the given combination of snagging and bait.", GatherBuddy.Config.HideUncaughtFish, delegate(bool b)
			{
				GatherBuddy.Config.HideUncaughtFish = b;
			});
		}

		public static void DrawFishTimerHideBox2()
		{
			DrawCheckbox("Hide Unavailable Fish in Fish Timer", "Hide all fish from the fish timer window that have have known requirements that are unfulfilled, like Fisher's Intuition or Snagging.", GatherBuddy.Config.HideUnavailableFish, delegate(bool b)
			{
				GatherBuddy.Config.HideUnavailableFish = b;
			});
		}

		public static void DrawFishTimerUptimesBox()
		{
			DrawCheckbox("Show Uptimes in Fish Timer", "Show the uptimes for restricted fish in the fish timer window.", GatherBuddy.Config.ShowFishTimerUptimes, delegate(bool b)
			{
				GatherBuddy.Config.ShowFishTimerUptimes = b;
			});
		}

		public static void DrawKeepRecordsBox()
		{
			DrawCheckbox("Keep Fish Records", "Store Fish Records on your computer. This is necessary for bite timings for the fish timer window.", GatherBuddy.Config.StoreFishRecords, delegate(bool b)
			{
				GatherBuddy.Config.StoreFishRecords = b;
			});
		}

		public static void DrawShowLocalTimeInRecordsBox()
		{
			DrawCheckbox("Use Local Time in Records", "When displaying timestamps in the Fish Records Tab, use local time instead of Unix time.", GatherBuddy.Config.UseUnixTimeFishRecords, delegate(bool b)
			{
				GatherBuddy.Config.UseUnixTimeFishRecords = b;
			});
		}

		public static void DrawFishTimerScale()
		{
			//IL_0021: Unknown result type (might be due to invalid IL or missing references)
			//IL_003c: Unknown result type (might be due to invalid IL or missing references)
			float num = (float)(int)GatherBuddy.Config.FishTimerScale / 1000f;
			ImGui.SetNextItemWidth(SetInputWidth);
			bool num2 = ImGui.DragFloat(ImU8String.op_Implicit("Fish Timer Bite Time Scale"), ref num, 0.1f, 2f, 65f, ImU8String.op_Implicit("%2.3f Seconds"), (ImGuiSliderFlags)0);
			ImGuiUtil.HoverTooltip("The fishing timer window bite times are scaled to this value.\nIf your bite time exceeds the value, the progress bar and bite windows will not be displayed.\nYou should probably keep this as high as your highest bite window and as low as possible. About 40 seconds is usually enough.", (ImGuiHoveredFlags)0);
			if (num2)
			{
				ushort num3 = (ushort)System.Math.Clamp((int)((double)(num * 1000f) + 0.9), 2000, 65000);
				if (num3 != GatherBuddy.Config.FishTimerScale)
				{
					GatherBuddy.Config.FishTimerScale = num3;
					GatherBuddy.Config.Save();
				}
			}
		}

		public static void DrawFishTimerIntervals()
		{
			//IL_001a: Unknown result type (might be due to invalid IL or missing references)
			//IL_002b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0031: Unknown result type (might be due to invalid IL or missing references)
			int showSecondIntervals = GatherBuddy.Config.ShowSecondIntervals;
			ImGui.SetNextItemWidth(SetInputWidth);
			bool num = ImGui.DragInt(ImU8String.op_Implicit("Fish Timer Interval Separators"), ref showSecondIntervals, 0.01f, 0, 16, default(ImU8String), (ImGuiSliderFlags)0);
			ImGuiUtil.HoverTooltip("The fishing timer window can show a number of interval lines and corresponding seconds between 0 and 16.\nSet to 0 to turn this feature off.", (ImGuiHoveredFlags)0);
			if (num)
			{
				byte b = (byte)System.Math.Clamp(showSecondIntervals, 0, 16);
				if (b != GatherBuddy.Config.ShowSecondIntervals)
				{
					GatherBuddy.Config.ShowSecondIntervals = b;
					GatherBuddy.Config.Save();
				}
			}
		}

		public static void DrawFishTimerIntervalsRounding()
		{
			//IL_001a: Unknown result type (might be due to invalid IL or missing references)
			//IL_002a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0030: Unknown result type (might be due to invalid IL or missing references)
			int secondIntervalsRounding = GatherBuddy.Config.SecondIntervalsRounding;
			ImGui.SetNextItemWidth(SetInputWidth);
			bool num = ImGui.DragInt(ImU8String.op_Implicit("Fish Timer Interval Rounding"), ref secondIntervalsRounding, 0.01f, 0, 3, default(ImU8String), (ImGuiSliderFlags)0);
			ImGuiUtil.HoverTooltip("Round the displayed second value to this number of digits past the decimal. \nSet to 0 to display only whole numbers.", (ImGuiHoveredFlags)0);
			if (num)
			{
				byte b = (byte)System.Math.Clamp(secondIntervalsRounding, 0, 3);
				if (b != GatherBuddy.Config.SecondIntervalsRounding)
				{
					GatherBuddy.Config.SecondIntervalsRounding = b;
					GatherBuddy.Config.Save();
				}
			}
		}

		public static void DrawHideFishPopupBox()
		{
			DrawCheckbox("Hide Catch Popup", "Prevents the popup window that shows you your caught fish and its size, amount and quality from being shown.", GatherBuddy.Config.HideFishSizePopup, delegate(bool b)
			{
				GatherBuddy.Config.HideFishSizePopup = b;
			});
		}

		public static void DrawCollectableHintPopupBox()
		{
			DrawCheckbox("Show Collectable Hints", "Show if a fish is collectable in the fish timer window.", GatherBuddy.Config.ShowCollectableHints, delegate(bool b)
			{
				GatherBuddy.Config.ShowCollectableHints = b;
			});
		}

		public static void DrawDoubleHookHintPopupBox()
		{
			DrawCheckbox("Show Multi Hook Hints", "Show if a fish can be double or triple hooked in Cosmic Exploration.", GatherBuddy.Config.ShowMultiHookHints, delegate(bool b)
			{
				GatherBuddy.Config.ShowMultiHookHints = b;
			});
		}

		public static void DrawEnableFishStats()
		{
			DrawCheckbox("Enable Fish Stats", "New tab for aggregating and reporting fish stats based on local records. Currently in testing.", GatherBuddy.Config.EnableFishStats, delegate(bool b)
			{
				GatherBuddy.Config.EnableFishStats = b;
			});
		}

		public static void DrawEnableReportTime()
		{
			DrawCheckbox("Copy Time Stats when reporting.", "When copying the report, add min and max times to the report.", GatherBuddy.Config.EnableReportTime, delegate(bool b)
			{
				GatherBuddy.Config.EnableReportTime = b;
			});
		}

		public static void DrawEnableReportSize()
		{
			DrawCheckbox("Copy Sizes Stats when reporting.", "When copying the report, add min and max sizes to the report.", GatherBuddy.Config.EnableReportSize, delegate(bool b)
			{
				GatherBuddy.Config.EnableReportSize = b;
			});
		}

		public static void DrawEnableReportMulti()
		{
			DrawCheckbox("Copy Multi Hook Stats when reporting.", "When copying the report, add stats about multi-hook yields to the report.", GatherBuddy.Config.EnableReportMulti, delegate(bool b)
			{
				GatherBuddy.Config.EnableReportMulti = b;
			});
		}

		public static void DrawEnableGraphs()
		{
			DrawCheckbox("Enable Graphs.", "When viewing a fishing spot, enable visualization of fish report data. Extreme Testing!", GatherBuddy.Config.EnableFishStatsGraphs, delegate(bool b)
			{
				GatherBuddy.Config.EnableFishStatsGraphs = b;
			});
		}

		public static void DrawSpearfishHelperBox()
		{
			DrawCheckbox("Show Spearfishing Helper", "Toggle whether to show the Spearfishing Helper while spearfishing.", GatherBuddy.Config.ShowSpearfishHelper, delegate(bool b)
			{
				GatherBuddy.Config.ShowSpearfishHelper = b;
			});
		}

		public static void DrawSpearfishNamesBox()
		{
			DrawCheckbox("Show Fish Name Overlay", "Toggle whether to show the identified names of fish in the spearfishing window.", GatherBuddy.Config.ShowSpearfishNames, delegate(bool b)
			{
				GatherBuddy.Config.ShowSpearfishNames = b;
			});
		}

		public static void DrawAvailableSpearfishBox()
		{
			DrawCheckbox("Show List of Available Fish", "Toggle whether to show the list of fish available in your current spearfishing spot on the side of the spearfishing window.", GatherBuddy.Config.ShowAvailableSpearfish, delegate(bool b)
			{
				GatherBuddy.Config.ShowAvailableSpearfish = b;
			});
		}

		public static void DrawSpearfishSpeedBox()
		{
			DrawCheckbox("Show Speed of Fish in Overlay", "Toggle whether to show the speed of fish in the spearfishing window in addition to their names.", GatherBuddy.Config.ShowSpearfishSpeed, delegate(bool b)
			{
				GatherBuddy.Config.ShowSpearfishSpeed = b;
			});
		}

		public static void DrawSpearfishCenterLineBox()
		{
			DrawCheckbox("Show Center Line", "Toggle whether to show a straight line up from the center of the spearfishing gig in the spearfishing window.", GatherBuddy.Config.ShowSpearfishCenterLine, delegate(bool b)
			{
				GatherBuddy.Config.ShowSpearfishCenterLine = b;
			});
		}

		public static void DrawSpearfishIconsAsTextBox()
		{
			DrawCheckbox("Show Speed and Size as Text", "Toggle whether to show the speed and size of available fish as text instead of icons.", GatherBuddy.Config.ShowSpearfishListIconsAsText, delegate(bool b)
			{
				GatherBuddy.Config.ShowSpearfishListIconsAsText = b;
			});
		}

		public static void DrawSpearfishFishNameFixed()
		{
			DrawCheckbox("Show Fish Names in Fixed Position", "Toggle whether to show the identified names of fish on the moving fish themselves or in a fixed position.", GatherBuddy.Config.FixNamesOnPosition, delegate(bool b)
			{
				GatherBuddy.Config.FixNamesOnPosition = b;
			});
		}

		public static void DrawSpearfishFishNamePercentage()
		{
			//IL_0027: Unknown result type (might be due to invalid IL or missing references)
			//IL_003b: Unknown result type (might be due to invalid IL or missing references)
			if (!GatherBuddy.Config.FixNamesOnPosition)
			{
				return;
			}
			int fixNamesPercentage = GatherBuddy.Config.FixNamesPercentage;
			ImGui.SetNextItemWidth(SetInputWidth);
			if (ImGui.DragInt(ImU8String.op_Implicit("Fish Name Position Percentage"), ref fixNamesPercentage, 0.1f, 0, 100, ImU8String.op_Implicit("%i%%"), (ImGuiSliderFlags)0))
			{
				fixNamesPercentage = System.Math.Clamp(fixNamesPercentage, 0, 100);
				if (fixNamesPercentage != GatherBuddy.Config.FixNamesPercentage)
				{
					GatherBuddy.Config.FixNamesPercentage = (byte)fixNamesPercentage;
					GatherBuddy.Config.Save();
				}
			}
		}

		public static void DrawShowGatherWindowBox()
		{
			DrawCheckbox("Show Gather Window", "Show a small window with pinned Gatherables and their uptimes.", GatherBuddy.Config.ShowGatherWindow, delegate(bool b)
			{
				GatherBuddy.Config.ShowGatherWindow = b;
			});
		}

		public static void DrawGatherWindowAnchorBox()
		{
			DrawCheckbox("Anchor Gather Window to Bottom Left", "Lets the Gather Window grow to the top and shrink from the top instead of the bottom.", GatherBuddy.Config.GatherWindowBottomAnchor, delegate(bool b)
			{
				GatherBuddy.Config.GatherWindowBottomAnchor = b;
			});
		}

		public static void DrawGatherWindowTimersBox()
		{
			DrawCheckbox("Show Gather Window Timers", "Show the uptimes for gatherables in the gather window.", GatherBuddy.Config.ShowGatherWindowTimers, delegate(bool b)
			{
				GatherBuddy.Config.ShowGatherWindowTimers = b;
			});
		}

		public static void DrawGatherWindowAlarmsBox()
		{
			DrawCheckbox("Show Active Alarms in Gather Window", "Additionally show active alarms as a last gather window preset, obeying the regular rules for the window.", GatherBuddy.Config.ShowGatherWindowAlarms, delegate(bool b)
			{
				GatherBuddy.Config.ShowGatherWindowAlarms = b;
				_plugin.GatherWindowManager.SetShowGatherWindowAlarms(b);
			});
		}

		public static void DrawSortGatherWindowBox()
		{
			DrawCheckbox("Sort Gather Window by Uptime", "Sort the items selected for the gather window by their uptimes.", GatherBuddy.Config.SortGatherWindowByUptime, delegate(bool b)
			{
				GatherBuddy.Config.SortGatherWindowByUptime = b;
			});
		}

		public static void DrawGatherWindowShowOnlyAvailableBox()
		{
			DrawCheckbox("Show Only Available Items", "Show only those items from your gather window setup that are currently available.", GatherBuddy.Config.ShowGatherWindowOnlyAvailable, delegate(bool b)
			{
				GatherBuddy.Config.ShowGatherWindowOnlyAvailable = b;
			});
		}

		public static void DrawHideGatherWindowCompletedItemsBox()
		{
			DrawCheckbox("Hide Completed Items", "Hide items that have the required inventory amount present in inventory.", GatherBuddy.Config.HideGatherWindowCompletedItems, delegate(bool b)
			{
				GatherBuddy.Config.HideGatherWindowCompletedItems = b;
			});
		}

		public static void DrawHideGatherWindowInDutyBox()
		{
			DrawCheckbox("Hide Gather Window in Duty", "Hide the gather window when bound by any duty.", GatherBuddy.Config.HideGatherWindowInDuty, delegate(bool b)
			{
				GatherBuddy.Config.HideGatherWindowInDuty = b;
			});
		}

		public static void DrawGatherWindowHoldKey()
		{
			//IL_005e: Unknown result type (might be due to invalid IL or missing references)
			DrawCheckbox("Only Show Gather Window if Holding Key", "Only show the gather window if you are holding your selected key.", GatherBuddy.Config.OnlyShowGatherWindowHoldingKey, delegate(bool b)
			{
				GatherBuddy.Config.OnlyShowGatherWindowHoldingKey = b;
			});
			if (GatherBuddy.Config.OnlyShowGatherWindowHoldingKey)
			{
				ImGui.SetNextItemWidth(SetInputWidth);
				Widget.KeySelector("Hotkey to Hold", "Set the hotkey to hold to keep the window visible.", GatherBuddy.Config.GatherWindowHoldKey, delegate(VirtualKey k)
				{
					//IL_0005: Unknown result type (might be due to invalid IL or missing references)
					GatherBuddy.Config.GatherWindowHoldKey = k;
				}, Configuration.ValidKeys);
			}
		}

		public static void DrawGatherWindowLockBox()
		{
			DrawCheckbox("Lock Gather Window Position", "Prevent moving the gather window by dragging it around.", GatherBuddy.Config.LockGatherWindow, delegate(bool b)
			{
				GatherBuddy.Config.LockGatherWindow = b;
			});
		}

		public static void DrawGatherWindowHotkeyInput()
		{
			if (Widget.ModifiableKeySelector("Hotkey to Open Gather Window", "Set a hotkey to open the Gather Window.", SetInputWidth, GatherBuddy.Config.GatherWindowHotkey, delegate(ModifiableHotkey k)
			{
				GatherBuddy.Config.GatherWindowHotkey = k;
			}, Configuration.ValidKeys))
			{
				GatherBuddy.Config.Save();
			}
		}

		public static void DrawMainInterfaceHotkeyInput()
		{
			if (Widget.ModifiableKeySelector("Hotkey to Open Main Interface", "Set a hotkey to open the main GatherBuddy interface.", SetInputWidth, GatherBuddy.Config.MainInterfaceHotkey, delegate(ModifiableHotkey k)
			{
				GatherBuddy.Config.MainInterfaceHotkey = k;
			}, Configuration.ValidKeys))
			{
				GatherBuddy.Config.Save();
			}
		}

		public static void DrawGatherWindowDeleteModifierInput()
		{
			ImGui.SetNextItemWidth(SetInputWidth);
			if (Widget.ModifierSelector("Modifier to Delete Items on Right-Click", "Set the modifier key to be used while right-clicking items in the gather window to delete them.", GatherBuddy.Config.GatherWindowDeleteModifier, delegate(ModifierHotkey k)
			{
				GatherBuddy.Config.GatherWindowDeleteModifier = k;
			}))
			{
				GatherBuddy.Config.Save();
			}
		}

		public static void DrawAetherytePreference()
		{
			//IL_001d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0044: Unknown result type (might be due to invalid IL or missing references)
			//IL_006c: Unknown result type (might be due to invalid IL or missing references)
			bool flag = GatherBuddy.Config.AetherytePreference == AetherytePreference.Cost;
			AetherytePreference aetherytePreference = GatherBuddy.Config.AetherytePreference;
			if (ImGui.RadioButton(ImU8String.op_Implicit("Prefer Cheaper Aetherytes"), flag))
			{
				GatherBuddy.Config.AetherytePreference = AetherytePreference.Cost;
			}
			bool num = ImGui.IsItemHovered();
			ImGui.SameLine();
			if (ImGui.RadioButton(ImU8String.op_Implicit("Prefer Less Travel Time"), !flag))
			{
				GatherBuddy.Config.AetherytePreference = AetherytePreference.Distance;
			}
			if (num | ImGui.IsItemHovered())
			{
				ImGui.SetTooltip(ImU8String.op_Implicit("Specify whether you prefer aetherytes that are closer to your target (less travel time) or aetherytes that are cheaper to teleport to when scanning through all available nodes for an item. Only matters if the item is not timed and has multiple sources."));
			}
			if (aetherytePreference != GatherBuddy.Config.AetherytePreference)
			{
				GatherBuddy.UptimeManager.ResetLocations();
				GatherBuddy.Config.Save();
			}
		}

		public static void DrawAlarmFormatInput()
		{
			DrawFormatInput("Alarm Chat Format", "Keep empty to have no chat output.\nCan replace:\n- {Alarm} with the alarm name in brackets.\n- {Item} with the item link.\n- {Offset} with the alarm offset in seconds.\n- {DurationString} with 'will be up for the next ...' or 'is currently up for ...'.\n- {Location} with the map flag link and location name.", GatherBuddy.Config.AlarmFormat, "{Alarm} {Item} {DelayString} at {Location}.", delegate(string s)
			{
				GatherBuddy.Config.AlarmFormat = s;
			});
		}

		public static void DrawIdentifiedGatherableFormatInput()
		{
			DrawFormatInput("Identified Gatherable Chat Format", "Keep empty to have no chat output.\nCan replace:\n- {Input} with the entered search text.\n- {Item} with the item link.", GatherBuddy.Config.IdentifiedGatherableFormat, "Identified {Item} for \"{Input}\".", delegate(string s)
			{
				GatherBuddy.Config.IdentifiedGatherableFormat = s;
			});
		}

		public static void DrawAlwaysMapsBox()
		{
			DrawCheckbox("Always gather maps when available", "GBR will always grab maps first if it sees one in a node", GatherBuddy.Config.AutoGatherConfig.AlwaysGatherMaps, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.AlwaysGatherMaps = b;
			});
		}

		public static void DrawUseExistingAutoHookPresetsBox()
		{
			DrawCheckbox("Use existing AutoHook presets", "Use your own AutoHook presets instead of GBR-generated ones.\nName your preset using the fish's Item ID (e.g., '46188' for Goldentail).\nFind Fish IDs by hovering over fish in the Fish tab.\nYour presets will never be deleted - only GBR-generated presets are cleaned up.", GatherBuddy.Config.AutoGatherConfig.UseExistingAutoHookPresets, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.UseExistingAutoHookPresets = b;
			});
			ImGui.SameLine();
			ImGuiEx.PluginAvailabilityIndicator(new global::_003C_003Ez__ReadOnlySingleElementList<ImGuiEx.RequiredPluginInfo>(new ImGuiEx.RequiredPluginInfo("AutoHook")));
		}

		public static void DrawSurfaceSlapConfig()
		{
			//IL_006b: Unknown result type (might be due to invalid IL or missing references)
			//IL_009c: Unknown result type (might be due to invalid IL or missing references)
			//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
			//IL_00f9: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
			DrawCheckbox("Enable automatic Surface Slap", "Automatically enable Surface Slap for non-target fish that share the same bite type as your target fish.\nThis helps remove unwanted fish to increase catch rates of your target.", GatherBuddy.Config.AutoGatherConfig.EnableSurfaceSlap, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.EnableSurfaceSlap = b;
			});
			if (GatherBuddy.Config.AutoGatherConfig.EnableSurfaceSlap)
			{
				ImGui.Indent();
				bool surfaceSlapGPAbove = GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPAbove;
				if (ImGui.RadioButton(ImU8String.op_Implicit("Use Surface Slap when GP is Above"), surfaceSlapGPAbove))
				{
					GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPAbove = true;
					GatherBuddy.Config.Save();
				}
				ImGui.SameLine();
				if (ImGui.RadioButton(ImU8String.op_Implicit("Below"), !surfaceSlapGPAbove))
				{
					GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPAbove = false;
					GatherBuddy.Config.Save();
				}
				int surfaceSlapGPThreshold = GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPThreshold;
				ImGui.SetNextItemWidth(SetInputWidth);
				if (ImGui.DragInt(ImU8String.op_Implicit("GP Threshold"), ref surfaceSlapGPThreshold, 1f, 0, 10000, default(ImU8String), (ImGuiSliderFlags)0))
				{
					GatherBuddy.Config.AutoGatherConfig.SurfaceSlapGPThreshold = System.Math.Max(0, surfaceSlapGPThreshold);
					GatherBuddy.Config.Save();
				}
				ImGuiUtil.HoverTooltip("Surface Slap will be used when your GP is above/below this threshold.", (ImGuiHoveredFlags)0);
				ImGui.Unindent();
			}
		}

		public static void DrawIdenticalCastConfig()
		{
			//IL_006b: Unknown result type (might be due to invalid IL or missing references)
			//IL_009c: Unknown result type (might be due to invalid IL or missing references)
			//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
			//IL_00f9: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
			DrawCheckbox("Enable automatic Identical Cast", "Automatically enable Identical Cast for your target fish to increase catch rates.\nIdentical Cast improves catch rate when used on the same fishing hole.", GatherBuddy.Config.AutoGatherConfig.EnableIdenticalCast, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.EnableIdenticalCast = b;
			});
			if (GatherBuddy.Config.AutoGatherConfig.EnableIdenticalCast)
			{
				ImGui.Indent();
				bool identicalCastGPAbove = GatherBuddy.Config.AutoGatherConfig.IdenticalCastGPAbove;
				if (ImGui.RadioButton(ImU8String.op_Implicit("Use Identical Cast when GP is Above"), identicalCastGPAbove))
				{
					GatherBuddy.Config.AutoGatherConfig.IdenticalCastGPAbove = true;
					GatherBuddy.Config.Save();
				}
				ImGui.SameLine();
				if (ImGui.RadioButton(ImU8String.op_Implicit("Below##IdenticalCast"), !identicalCastGPAbove))
				{
					GatherBuddy.Config.AutoGatherConfig.IdenticalCastGPAbove = false;
					GatherBuddy.Config.Save();
				}
				int identicalCastGPThreshold = GatherBuddy.Config.AutoGatherConfig.IdenticalCastGPThreshold;
				ImGui.SetNextItemWidth(SetInputWidth);
				if (ImGui.DragInt(ImU8String.op_Implicit("GP Threshold##IdenticalCast"), ref identicalCastGPThreshold, 1f, 0, 10000, default(ImU8String), (ImGuiSliderFlags)0))
				{
					GatherBuddy.Config.AutoGatherConfig.IdenticalCastGPThreshold = System.Math.Max(0, identicalCastGPThreshold);
					GatherBuddy.Config.Save();
				}
				ImGuiUtil.HoverTooltip("Identical Cast will be used when your GP is above/below this threshold.", (ImGuiHoveredFlags)0);
				ImGui.Unindent();
			}
		}

		public static void DrawAmbitiousLureConfig()
		{
			//IL_006b: Unknown result type (might be due to invalid IL or missing references)
			//IL_009c: Unknown result type (might be due to invalid IL or missing references)
			//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
			//IL_00f9: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
			DrawCheckbox("Enable automatic Ambitious Lure", "Automatically enable Ambitious Lure for fish that use Powerful Hookset.", GatherBuddy.Config.AutoGatherConfig.EnableAmbitiousLure, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.EnableAmbitiousLure = b;
			});
			if (GatherBuddy.Config.AutoGatherConfig.EnableAmbitiousLure)
			{
				ImGui.Indent();
				bool ambitiousLureGPAbove = GatherBuddy.Config.AutoGatherConfig.AmbitiousLureGPAbove;
				if (ImGui.RadioButton(ImU8String.op_Implicit("Use Ambitious Lure when GP is Above"), ambitiousLureGPAbove))
				{
					GatherBuddy.Config.AutoGatherConfig.AmbitiousLureGPAbove = true;
					GatherBuddy.Config.Save();
				}
				ImGui.SameLine();
				if (ImGui.RadioButton(ImU8String.op_Implicit("Below##AmbitiousLure"), !ambitiousLureGPAbove))
				{
					GatherBuddy.Config.AutoGatherConfig.AmbitiousLureGPAbove = false;
					GatherBuddy.Config.Save();
				}
				int ambitiousLureGPThreshold = GatherBuddy.Config.AutoGatherConfig.AmbitiousLureGPThreshold;
				ImGui.SetNextItemWidth(SetInputWidth);
				if (ImGui.DragInt(ImU8String.op_Implicit("GP Threshold##AmbitiousLure"), ref ambitiousLureGPThreshold, 1f, 0, 10000, default(ImU8String), (ImGuiSliderFlags)0))
				{
					GatherBuddy.Config.AutoGatherConfig.AmbitiousLureGPThreshold = System.Math.Max(0, ambitiousLureGPThreshold);
					GatherBuddy.Config.Save();
				}
				ImGuiUtil.HoverTooltip("Ambitious Lure will be used when your GP is above/below this threshold.", (ImGuiHoveredFlags)0);
				ImGui.Unindent();
			}
		}

		public static void DrawModestLureConfig()
		{
			//IL_006b: Unknown result type (might be due to invalid IL or missing references)
			//IL_009c: Unknown result type (might be due to invalid IL or missing references)
			//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
			//IL_00f9: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
			DrawCheckbox("Enable automatic Modest Lure", "Automatically enable Modest Lure for fish that use Precision Hookset.", GatherBuddy.Config.AutoGatherConfig.EnableModestLure, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.EnableModestLure = b;
			});
			if (GatherBuddy.Config.AutoGatherConfig.EnableModestLure)
			{
				ImGui.Indent();
				bool modestLureGPAbove = GatherBuddy.Config.AutoGatherConfig.ModestLureGPAbove;
				if (ImGui.RadioButton(ImU8String.op_Implicit("Use Modest Lure when GP is Above"), modestLureGPAbove))
				{
					GatherBuddy.Config.AutoGatherConfig.ModestLureGPAbove = true;
					GatherBuddy.Config.Save();
				}
				ImGui.SameLine();
				if (ImGui.RadioButton(ImU8String.op_Implicit("Below##ModestLure"), !modestLureGPAbove))
				{
					GatherBuddy.Config.AutoGatherConfig.ModestLureGPAbove = false;
					GatherBuddy.Config.Save();
				}
				int modestLureGPThreshold = GatherBuddy.Config.AutoGatherConfig.ModestLureGPThreshold;
				ImGui.SetNextItemWidth(SetInputWidth);
				if (ImGui.DragInt(ImU8String.op_Implicit("GP Threshold##ModestLure"), ref modestLureGPThreshold, 1f, 0, 10000, default(ImU8String), (ImGuiSliderFlags)0))
				{
					GatherBuddy.Config.AutoGatherConfig.ModestLureGPThreshold = System.Math.Max(0, modestLureGPThreshold);
					GatherBuddy.Config.Save();
				}
				ImGuiUtil.HoverTooltip("Modest Lure will be used when your GP is above/below this threshold.", (ImGuiHoveredFlags)0);
				ImGui.Unindent();
			}
		}

		public static void DrawUseHookTimersBox()
		{
			DrawCheckbox("Use Hook Timers in AutoHook Presets", "Enable bite timer windows in generated AutoHook presets.", GatherBuddy.Config.AutoGatherConfig.UseHookTimers, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.UseHookTimers = b;
			});
			ImGui.SameLine();
			ImGuiEx.PluginAvailabilityIndicator(new global::_003C_003Ez__ReadOnlySingleElementList<ImGuiEx.RequiredPluginInfo>(new ImGuiEx.RequiredPluginInfo("AutoHook")));
		}

		public static void DrawAutoCollectablesFishingBox()
		{
			DrawCheckbox("Auto Collectables", "Auto accept/decline collectable fish based on minimum collectability.", GatherBuddy.Config.AutoGatherConfig.AutoCollectablesFishing, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.AutoCollectablesFishing = b;
			});
		}

		public static void DrawDeferRepairDuringFishingBuffsBox()
		{
			DrawCheckbox("Defer repairs during fishing buffs", "Prevents GBR from stopping fishing for repairs when you have active fishing skill buffs.\nBuffs like Patience, Surface Slap, Identical Cast, Prize Catch, etc. will be respected.", GatherBuddy.Config.AutoGatherConfig.DeferRepairDuringFishingBuffs, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.DeferRepairDuringFishingBuffs = b;
			});
		}

		public static void DrawDeferReductionDuringFishingBuffsBox()
		{
			DrawCheckbox("Defer aetherial reduction during fishing buffs", "Prevents GBR from stopping fishing for aetherial reduction when you have active fishing skill buffs.", GatherBuddy.Config.AutoGatherConfig.DeferReductionDuringFishingBuffs, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.DeferReductionDuringFishingBuffs = b;
			});
		}

		public static void DrawDeferMateriaExtractionDuringFishingBuffsBox()
		{
			DrawCheckbox("Defer materia extraction during fishing buffs", "Prevents GBR from stopping fishing for materia extraction when you have active fishing skill buffs.", GatherBuddy.Config.AutoGatherConfig.DeferMateriaExtractionDuringFishingBuffs, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.DeferMateriaExtractionDuringFishingBuffs = b;
			});
		}

		public static void DrawFishingCordialConfig()
		{
			//IL_0072: Unknown result type (might be due to invalid IL or missing references)
			//IL_0086: Unknown result type (might be due to invalid IL or missing references)
			//IL_008c: Unknown result type (might be due to invalid IL or missing references)
			DrawCheckbox("Use Cordial", "Automatically use cordials in generated fishing presets when GP falls below the minimum threshold.", GatherBuddy.Config.AutoGatherConfig.UseCordialForFishing, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.UseCordialForFishing = b;
			});
			if (GatherBuddy.Config.AutoGatherConfig.UseCordialForFishing)
			{
				ImGui.Indent();
				ImGui.SetNextItemWidth(150f);
				int cordialForFishingGPThreshold = GatherBuddy.Config.AutoGatherConfig.CordialForFishingGPThreshold;
				if (ImGui.DragInt(ImU8String.op_Implicit("GP Threshold"), ref cordialForFishingGPThreshold, 1f, 0, 10000, default(ImU8String), (ImGuiSliderFlags)0))
				{
					GatherBuddy.Config.AutoGatherConfig.CordialForFishingGPThreshold = System.Math.Max(0, cordialForFishingGPThreshold);
					GatherBuddy.Config.Save();
				}
				ImGuiUtil.HoverTooltip("Use cordial when GP falls below this threshold (prevents overcapping).", (ImGuiHoveredFlags)0);
				ImGui.Unindent();
			}
		}

		public static void DrawUsePatienceBox()
		{
			DrawCheckbox("Use Patience/Patience II", "Automatically use Patience/Patience II in generated fishing presets when fishing for:\n• Fish requiring mooch chains\n• Collectable fish\n• Fish that can be used for aetherial reduction", GatherBuddy.Config.AutoGatherConfig.UsePatience, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.UsePatience = b;
			});
		}

		public static void DrawPrizeCatchConfig()
		{
			//IL_006b: Unknown result type (might be due to invalid IL or missing references)
			//IL_009c: Unknown result type (might be due to invalid IL or missing references)
			//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
			//IL_00f9: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
			DrawCheckbox("Use Prize Catch", "Automatically use Prize Catch in generated fishing presets.\nRecommended for mooching or Surface Slap fishing.", GatherBuddy.Config.AutoGatherConfig.UsePrizeCatch, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.UsePrizeCatch = b;
			});
			if (GatherBuddy.Config.AutoGatherConfig.UsePrizeCatch)
			{
				ImGui.Indent();
				bool prizeCatchGPAbove = GatherBuddy.Config.AutoGatherConfig.PrizeCatchGPAbove;
				if (ImGui.RadioButton(ImU8String.op_Implicit("Use Prize Catch when GP is Above"), prizeCatchGPAbove))
				{
					GatherBuddy.Config.AutoGatherConfig.PrizeCatchGPAbove = true;
					GatherBuddy.Config.Save();
				}
				ImGui.SameLine();
				if (ImGui.RadioButton(ImU8String.op_Implicit("Below##PrizeCatch"), !prizeCatchGPAbove))
				{
					GatherBuddy.Config.AutoGatherConfig.PrizeCatchGPAbove = false;
					GatherBuddy.Config.Save();
				}
				int prizeCatchGPThreshold = GatherBuddy.Config.AutoGatherConfig.PrizeCatchGPThreshold;
				ImGui.SetNextItemWidth(SetInputWidth);
				if (ImGui.DragInt(ImU8String.op_Implicit("GP Threshold##PrizeCatch"), ref prizeCatchGPThreshold, 1f, 0, 10000, default(ImU8String), (ImGuiSliderFlags)0))
				{
					GatherBuddy.Config.AutoGatherConfig.PrizeCatchGPThreshold = System.Math.Max(0, prizeCatchGPThreshold);
					GatherBuddy.Config.Save();
				}
				ImGuiUtil.HoverTooltip("Prize Catch will be used when your GP is above/below this threshold.", (ImGuiHoveredFlags)0);
				ImGui.Unindent();
			}
		}

		public static void DrawChumConfig()
		{
			//IL_006b: Unknown result type (might be due to invalid IL or missing references)
			//IL_009c: Unknown result type (might be due to invalid IL or missing references)
			//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
			//IL_00f9: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
			DrawCheckbox("Use Chum", "Automatically use Chum in generated fishing presets.", GatherBuddy.Config.AutoGatherConfig.UseChum, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.UseChum = b;
			});
			if (GatherBuddy.Config.AutoGatherConfig.UseChum)
			{
				ImGui.Indent();
				bool chumGPAbove = GatherBuddy.Config.AutoGatherConfig.ChumGPAbove;
				if (ImGui.RadioButton(ImU8String.op_Implicit("Use Chum when GP is Above"), chumGPAbove))
				{
					GatherBuddy.Config.AutoGatherConfig.ChumGPAbove = true;
					GatherBuddy.Config.Save();
				}
				ImGui.SameLine();
				if (ImGui.RadioButton(ImU8String.op_Implicit("Below##Chum"), !chumGPAbove))
				{
					GatherBuddy.Config.AutoGatherConfig.ChumGPAbove = false;
					GatherBuddy.Config.Save();
				}
				int chumGPThreshold = GatherBuddy.Config.AutoGatherConfig.ChumGPThreshold;
				ImGui.SetNextItemWidth(SetInputWidth);
				if (ImGui.DragInt(ImU8String.op_Implicit("GP Threshold##Chum"), ref chumGPThreshold, 1f, 0, 10000, default(ImU8String), (ImGuiSliderFlags)0))
				{
					GatherBuddy.Config.AutoGatherConfig.ChumGPThreshold = System.Math.Max(0, chumGPThreshold);
					GatherBuddy.Config.Save();
				}
				ImGuiUtil.HoverTooltip("Chum will be used when your GP is above/below this threshold.", (ImGuiHoveredFlags)0);
				ImGui.Unindent();
			}
		}

		public static void DrawFishingConsumablesConfig()
		{
			DrawCheckbox("Use Food", "Automatically use configured food when food buff expires (only when NOT fishing or no active fishing buffs).", GatherBuddy.Config.AutoGatherConfig.UseFood, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.UseFood = b;
			});
			if (GatherBuddy.Config.AutoGatherConfig.UseFood)
			{
				ImGui.Indent();
				ImGui.SetNextItemWidth(150f);
				DrawConsumableCombo("Select food", global::GatherBuddy.AutoGather.AutoGather.PossibleFoods, GatherBuddy.Config.AutoGatherConfig.FoodItemId, delegate(uint id)
				{
					GatherBuddy.Config.AutoGatherConfig.FoodItemId = id;
					GatherBuddy.Config.Save();
				});
				ImGui.Unindent();
			}
			DrawCheckbox("Use Medicine", "Automatically use configured medicine (like Draft of Spiritbond) when medicine buff expires (only when NOT fishing or no active fishing buffs).", GatherBuddy.Config.AutoGatherConfig.UseMedicine, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.UseMedicine = b;
			});
			if (GatherBuddy.Config.AutoGatherConfig.UseMedicine)
			{
				ImGui.Indent();
				ImGui.SetNextItemWidth(150f);
				DrawConsumableCombo("Select medicine", global::GatherBuddy.AutoGather.AutoGather.PossiblePotions, GatherBuddy.Config.AutoGatherConfig.MedicineItemId, delegate(uint id)
				{
					GatherBuddy.Config.AutoGatherConfig.MedicineItemId = id;
					GatherBuddy.Config.Save();
				});
				ImGui.Unindent();
			}
		}

		private static void DrawConsumableCombo(string label, Item[] items, uint currentItemId, Action<uint> onChanged)
		{
			//IL_0155: Unknown result type (might be due to invalid IL or missing references)
			//IL_01d1: Unknown result type (might be due to invalid IL or missing references)
			List<(string, uint, int)> list = (from x in (from x in items.SelectMany((Item item) => new(Item, uint, bool)[2]
					{
						(item, ((Item)(ref item)).RowId, false),
						(item, ((Item)(ref item)).RowId + 1000000, true)
					})
					where !x.isHq || ((Item)(ref x.item)).CanBeHq
					select x).Select<(Item, uint, bool), (string, uint, int)>(delegate((Item item, uint rowid, bool isHq) x)
				{
					//IL_0010: Unknown result type (might be due to invalid IL or missing references)
					//IL_0015: Unknown result type (might be due to invalid IL or missing references)
					ReadOnlySeString itemName = ItemUtil.GetItemName(x.rowid, true, (ClientLanguage?)null);
					return (name: ((ReadOnlySeString)(ref itemName)).ExtractText(), rowid: x.rowid, count: global::GatherBuddy.AutoGather.AutoGather.GetInventoryItemCount(x.rowid));
				})
				where !string.IsNullOrEmpty(x.name)
				orderby x.count == 0, x.name
				select x).Select<(string, uint, int), (string, uint, int)>(delegate((string name, uint rowid, int count) x)
			{
				(string, uint, int) result = x;
				result.Item1 = $"{x.name} ({x.count})";
				return ((string name, uint rowid, int count))result;
			}).ToList();
			string previewValue = ((currentItemId != 0) ? list.FirstOrDefault<(string, uint, int)>(((string name, uint rowid, int count) x) => x.rowid == currentItemId).Item1 : null) ?? string.Empty;
			using ImRaii.IEndObject endObject = ImRaii.Combo(label, previewValue);
			if (!ImRaii.IEndObject.op_True(endObject))
			{
				return;
			}
			if (ImGui.Selectable(ImU8String.op_Implicit(string.Empty), currentItemId == 0, (ImGuiSelectableFlags)0, default(Vector2)))
			{
				onChanged(0u);
			}
			bool? flag = null;
			foreach (var item in list)
			{
				var (text, num, _) = item;
				if (item.Item3 != 0)
				{
					flag = true;
				}
				else if (flag == true)
				{
					ImGui.Separator();
					flag = false;
				}
				if (ImGui.Selectable(ImU8String.op_Implicit(text), currentItemId == num, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					onChanged(num);
				}
			}
		}

		public static void DrawDiademAutoAetherCannonBox()
		{
			DrawCheckbox("Diadem Auto-Aethercannon", "Automatically target and fire aethercannon at nearby enemies when gauge is ready (≥200).\nOnly fires while not pathing/navigating. 2-second cooldown between uses.", GatherBuddy.Config.AutoGatherConfig.DiademAutoAetherCannon, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.DiademAutoAetherCannon = b;
			});
		}

		public static void DrawDiademWindmireJumps()
		{
			DrawCheckbox("Diadem Windmire Jumps", "Allows the use of Windmires for jumping between islands in the Diadem.\nWindmires will only be used when they provide a significant distance advantage over normal movement.", GatherBuddy.Config.AutoGatherConfig.DiademWindmireJumps, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.DiademWindmireJumps = b;
			});
		}

		public static void DrawDiademFarmCloudedNodes()
		{
			DrawCheckbox("Re-enter The Diadem to Reset Clouded Nodes", "After gathering umbral items from a clouded node, re-enter the instance to make the node reappear.", GatherBuddy.Config.AutoGatherConfig.DiademFarmCloudedNodes, delegate(bool b)
			{
				GatherBuddy.Config.AutoGatherConfig.DiademFarmCloudedNodes = b;
			});
		}

		public static void DrawCollectableAutoTurninBox()
		{
			DrawCheckbox("Auto-turn in collectables", "Automatically turn in collectables when inventory threshold is reached during gathering", GatherBuddy.Config.CollectableConfig.AutoTurnInCollectables, delegate(bool b)
			{
				GatherBuddy.Config.CollectableConfig.AutoTurnInCollectables = b;
			});
		}

		public static void DrawCollectableThreshold()
		{
			//IL_0015: Unknown result type (might be due to invalid IL or missing references)
			//IL_00c9: Unknown result type (might be due to invalid IL or missing references)
			//IL_0071: Unknown result type (might be due to invalid IL or missing references)
			//IL_0085: Unknown result type (might be due to invalid IL or missing references)
			//IL_008b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0125: Unknown result type (might be due to invalid IL or missing references)
			//IL_0139: Unknown result type (might be due to invalid IL or missing references)
			//IL_013f: Unknown result type (might be due to invalid IL or missing references)
			bool useInventoryFullThreshold = GatherBuddy.Config.CollectableConfig.UseInventoryFullThreshold;
			if (ImGui.RadioButton(ImU8String.op_Implicit("Collectable Count Threshold"), !useInventoryFullThreshold))
			{
				GatherBuddy.Config.CollectableConfig.UseInventoryFullThreshold = false;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("Turn in collectables when you have a certain number of collectables.", (ImGuiHoveredFlags)0);
			if (!useInventoryFullThreshold)
			{
				ImGui.Indent();
				int collectableInventoryThreshold = GatherBuddy.Config.CollectableConfig.CollectableInventoryThreshold;
				ImGui.SetNextItemWidth(150f);
				if (ImGui.DragInt(ImU8String.op_Implicit("Collectable Count"), ref collectableInventoryThreshold, 1f, 1, 999, default(ImU8String), (ImGuiSliderFlags)0))
				{
					GatherBuddy.Config.CollectableConfig.CollectableInventoryThreshold = System.Math.Max(1, collectableInventoryThreshold);
					GatherBuddy.Config.Save();
				}
				ImGuiUtil.HoverTooltip("Turn in when you have this many collectables.", (ImGuiHoveredFlags)0);
				ImGui.Unindent();
			}
			if (ImGui.RadioButton(ImU8String.op_Implicit("Inventory Full Threshold"), useInventoryFullThreshold))
			{
				GatherBuddy.Config.CollectableConfig.UseInventoryFullThreshold = true;
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("Turn in collectables when your inventory reaches a certain number of occupied slots.", (ImGuiHoveredFlags)0);
			if (useInventoryFullThreshold)
			{
				ImGui.Indent();
				int inventoryFullThreshold = GatherBuddy.Config.CollectableConfig.InventoryFullThreshold;
				ImGui.SetNextItemWidth(150f);
				if (ImGui.DragInt(ImU8String.op_Implicit("Inventory Slots Used"), ref inventoryFullThreshold, 1f, 1, 140, default(ImU8String), (ImGuiSliderFlags)0))
				{
					GatherBuddy.Config.CollectableConfig.InventoryFullThreshold = System.Math.Max(1, System.Math.Min(140, inventoryFullThreshold));
					GatherBuddy.Config.Save();
				}
				ImGuiUtil.HoverTooltip("Turn in when your inventory has this many occupied slots (max 140).", (ImGuiHoveredFlags)0);
				ImGui.Unindent();
			}
		}

		public static void DrawBuyAfterEachCollectBox()
		{
			DrawCheckbox("Buy scrip shop items after each turn-in", "Automatically purchase scrip shop items after turning in collectables", GatherBuddy.Config.CollectableConfig.BuyAfterEachCollect, delegate(bool b)
			{
				GatherBuddy.Config.CollectableConfig.BuyAfterEachCollect = b;
			});
		}

		public static void DrawScripReserveAmount()
		{
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			//IL_0039: Unknown result type (might be due to invalid IL or missing references)
			int reserveScripAmount = GatherBuddy.Config.CollectableConfig.ReserveScripAmount;
			ImGui.SetNextItemWidth(150f);
			if (ImGui.DragInt(ImU8String.op_Implicit("Reserve Scrips"), ref reserveScripAmount, 10f, 0, 4000, default(ImU8String), (ImGuiSliderFlags)0))
			{
				GatherBuddy.Config.CollectableConfig.ReserveScripAmount = System.Math.Max(0, System.Math.Min(4000, reserveScripAmount));
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip("Minimum amount of scrips to keep when purchasing items from the scrip shop.\nPurchases will stop if buying would bring your scrips below this amount.", (ImGuiHoveredFlags)0);
		}

		public unsafe static void DrawScripShopItemManager()
		{
			//IL_001b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0037: Unknown result type (might be due to invalid IL or missing references)
			//IL_0246: Unknown result type (might be due to invalid IL or missing references)
			//IL_026d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0277: Unknown result type (might be due to invalid IL or missing references)
			//IL_025d: Unknown result type (might be due to invalid IL or missing references)
			//IL_029c: Unknown result type (might be due to invalid IL or missing references)
			//IL_02a6: Unknown result type (might be due to invalid IL or missing references)
			//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
			//IL_00c1: Unknown result type (might be due to invalid IL or missing references)
			//IL_00d1: Unknown result type (might be due to invalid IL or missing references)
			//IL_0097: Unknown result type (might be due to invalid IL or missing references)
			//IL_0110: Unknown result type (might be due to invalid IL or missing references)
			//IL_0115: Unknown result type (might be due to invalid IL or missing references)
			//IL_0120: Unknown result type (might be due to invalid IL or missing references)
			//IL_0131: Unknown result type (might be due to invalid IL or missing references)
			//IL_0156: Unknown result type (might be due to invalid IL or missing references)
			//IL_015b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0183: Unknown result type (might be due to invalid IL or missing references)
			//IL_018c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0192: Unknown result type (might be due to invalid IL or missing references)
			//IL_01bc: Unknown result type (might be due to invalid IL or missing references)
			//IL_01c1: Unknown result type (might be due to invalid IL or missing references)
			//IL_01dd: Unknown result type (might be due to invalid IL or missing references)
			//IL_036a: Unknown result type (might be due to invalid IL or missing references)
			List<ScripShopItem> shopItems = ScripShopItemManager.ShopItems;
			List<ItemToPurchase> scripShopItems = GatherBuddy.Config.CollectableConfig.ScripShopItems;
			ImGui.TextUnformatted(ImU8String.op_Implicit("Items in purchase queue:"));
			ImGui.Spacing();
			if (scripShopItems.Count == 0)
			{
				ImGui.TextDisabled(ImU8String.op_Implicit("No items in queue. Add items below."));
			}
			else
			{
				ItemToPurchase itemToPurchase = null;
				IDalamudTextureWrap val = default(IDalamudTextureWrap);
				Exception ex = default(Exception);
				foreach (ItemToPurchase item2 in scripShopItems)
				{
					using (ImRaii.PushId(item2.Name ?? ""))
					{
						if (item2.Item != null && item2.Item.IconTexture.TryGetWrap(ref val, ref ex))
						{
							ImGui.Image(val.Handle, new Vector2(24f, 24f));
							ImGui.SameLine();
						}
						ImGui.AlignTextToFramePadding();
						ImU8String val2 = new ImU8String(0, 1);
						((ImU8String)(ref val2)).AppendFormatted<string>(item2.Name);
						ImGui.Text(val2);
						ImGui.SameLine(300f);
						InventoryManager* ptr = InventoryManager.Instance();
						int num = ((item2.Item != null) ? ((InventoryManager)ptr).GetInventoryItemCount(item2.Item.ItemId, false, true, true, (short)0) : 0);
						ImU8String val3 = new ImU8String(0, 1);
						((ImU8String)(ref val3)).AppendFormatted<int>(num);
						ImGui.Text(val3);
						ImGui.SameLine();
						ImGui.Text(ImU8String.op_Implicit("/"));
						ImGui.SameLine();
						int quantity = item2.Quantity;
						ImGui.SetNextItemWidth(80f);
						ImU8String val4 = new ImU8String(11, 1);
						((ImU8String)(ref val4)).AppendLiteral("##");
						((ImU8String)(ref val4)).AppendFormatted<string>(item2.Name);
						((ImU8String)(ref val4)).AppendLiteral("_Quantity");
						ImU8String val5 = val4;
						ImU8String val6 = default(ImU8String);
						if (ImGui.InputInt(val5, ref quantity, 1, 10, val6, (ImGuiInputTextFlags)0))
						{
							item2.Quantity = System.Math.Max(0, quantity);
							GatherBuddy.Config.Save();
						}
						ImGui.SameLine();
						val6 = new ImU8String(8, 1);
						((ImU8String)(ref val6)).AppendLiteral("Remove##");
						((ImU8String)(ref val6)).AppendFormatted<string>(item2.Name);
						if (ImGui.Button(val6, default(Vector2)))
						{
							itemToPurchase = item2;
						}
					}
				}
				if (itemToPurchase != null)
				{
					scripShopItems.Remove(itemToPurchase);
					GatherBuddy.Config.Save();
				}
			}
			ImGui.Spacing();
			ImGui.Separator();
			ImGui.Spacing();
			ImGui.TextUnformatted(ImU8String.op_Implicit("Add Item:"));
			if (shopItems.Count() == 0)
			{
				ImGui.TextDisabled(ImU8String.op_Implicit("No scrip shop items available. Data may not be loaded."));
			}
			else
			{
				if (!ImGui.BeginCombo(ImU8String.op_Implicit("###AddScripShopItem"), ImU8String.op_Implicit("Select item..."), (ImGuiComboFlags)0))
				{
					return;
				}
				ImGui.SetNextItemWidth(SetInputWidth - 20f);
				ImGui.InputTextWithHint(ImU8String.op_Implicit("###ScripShopFilter"), ImU8String.op_Implicit("Search..."), ref _scripShopFilterText, 100, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
				ImGui.Separator();
				foreach (ScripShopItem item in shopItems)
				{
					if (item.Page < 3 || (_scripShopFilterText.Length > 0 && !item.Name.Contains(_scripShopFilterText, StringComparison.OrdinalIgnoreCase)))
					{
						continue;
					}
					using (ImRaii.PushId("AddItem_" + item.Name))
					{
						bool flag = scripShopItems.Any((ItemToPurchase p) => p.Name == item.Name);
						if (flag)
						{
							ImGui.PushStyleVar((ImGuiStyleVar)0, 0.5f);
						}
						if (ImGui.Selectable(ImU8String.op_Implicit(item.Name), false, (ImGuiSelectableFlags)(flag ? 8 : 0), default(Vector2)) && !flag)
						{
							scripShopItems.Add(new ItemToPurchase
							{
								Item = item,
								Quantity = 1
							});
							GatherBuddy.Config.Save();
							_scripShopFilterText = "";
						}
						if (flag)
						{
							ImGui.PopStyleVar();
						}
					}
				}
				ImGui.EndCombo();
			}
		}

		public static void DrawManualPresetGenerator()
		{
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0057: Unknown result type (might be due to invalid IL or missing references)
			//IL_0070: Unknown result type (might be due to invalid IL or missing references)
			//IL_0089: Unknown result type (might be due to invalid IL or missing references)
			//IL_009c: Unknown result type (might be due to invalid IL or missing references)
			//IL_00c1: Unknown result type (might be due to invalid IL or missing references)
			//IL_00cb: Unknown result type (might be due to invalid IL or missing references)
			//IL_024e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0267: Unknown result type (might be due to invalid IL or missing references)
			//IL_0290: Unknown result type (might be due to invalid IL or missing references)
			//IL_011f: Unknown result type (might be due to invalid IL or missing references)
			//IL_018f: Unknown result type (might be due to invalid IL or missing references)
			ImGui.Separator();
			ImGui.TextUnformatted(ImU8String.op_Implicit("Manual Preset Generator"));
			ImGui.Spacing();
			List<Fish> list = GatherBuddy.GameData.Fishes.Values.Where((Fish f) => !f.IsSpearFish).ToList();
			ImGui.TextUnformatted(ImU8String.op_Implicit("Select Target Fish:"));
			ImGui.SetNextItemWidth(SetInputWidth);
			if (ImGui.BeginCombo(ImU8String.op_Implicit("###FishSelector"), ImU8String.op_Implicit(_selectedFish?.Name[GatherBuddy.Language] ?? "None"), (ImGuiComboFlags)0))
			{
				ImGui.SetNextItemWidth(SetInputWidth - 20f);
				ImGui.InputTextWithHint(ImU8String.op_Implicit("###FishFilter"), ImU8String.op_Implicit("Search..."), ref _fishFilterText, 100, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
				ImGui.Separator();
				using (ImRaii.Child("###FishList", new Vector2(0f, 200f * ImGuiHelpers.GlobalScale), border: false))
				{
					for (int num = 0; num < list.Count; num++)
					{
						Fish fish = list[num];
						string text = fish.Name[GatherBuddy.Language];
						if (_fishFilterText.Length > 0 && !text.ToLower().Contains(_fishFilterText.ToLower()))
						{
							continue;
						}
						using (ImRaii.PushId($"{fish.ItemId}###{num}"))
						{
							if (ImGui.Selectable(ImU8String.op_Implicit(text), _selectedFish?.ItemId == fish.ItemId, (ImGuiSelectableFlags)0, default(Vector2)))
							{
								_selectedFish = fish;
								_presetName = fish.ItemId.ToString();
								_fishFilterText = "";
								ImGui.CloseCurrentPopup();
							}
						}
					}
				}
				ImGui.EndCombo();
			}
			if (_selectedFish != null)
			{
				ImGui.Spacing();
				ImGui.TextUnformatted(ImU8String.op_Implicit("Preset Name:"));
				ImGui.SetNextItemWidth(SetInputWidth);
				ImGui.InputText(ImU8String.op_Implicit("###PresetNameInput"), ref _presetName, 64, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
				ImGuiUtil.HoverTooltip("The preset name should match the fish's Item ID for GBR to use it automatically.", (ImGuiHoveredFlags)0);
				ImGui.Spacing();
				if (ImGui.Button(ImU8String.op_Implicit("Generate Preset"), default(Vector2)))
				{
					GenerateManualPreset(_selectedFish, _presetName);
				}
			}
		}

		private static void GenerateManualPreset(Fish fish, string presetName)
		{
			//IL_0131: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
			//IL_008c: Unknown result type (might be due to invalid IL or missing references)
			if (string.IsNullOrWhiteSpace(presetName))
			{
				presetName = fish.ItemId.ToString();
			}
			if (AutoHookService.ExportPresetToAutoHook(presetName, new global::_003C_003Ez__ReadOnlySingleElementList<Fish>(fish)))
			{
				if (fish.Predators.Length != 0 && fish.Predators.All(((Fish, int) p) => !p.Item1.IsSpearFish))
				{
					Dalamud.Chat.Print($"[GatherBuddy] Generated 2 presets for {fish.Name[GatherBuddy.Language]}: '{presetName}_Predators' and '{presetName}_Target'", (string)null, (ushort?)null);
				}
				else
				{
					Dalamud.Chat.Print("[GatherBuddy] Generated preset '" + presetName + "' for " + fish.Name[GatherBuddy.Language], (string)null, (ushort?)null);
				}
			}
			else
			{
				Dalamud.Chat.PrintError("[GatherBuddy] Failed to generate preset for " + fish.Name[GatherBuddy.Language], (string)null, (ushort?)null);
			}
		}
	}

	private class Vector3Comparer : IEqualityComparer<Vector3>
	{
		public bool Equals(Vector3 x, Vector3 y)
		{
			return ArePositionsIdentical(x, y);
		}

		public int GetHashCode(Vector3 obj)
		{
			int value = (int)obj.X;
			int value2 = (int)obj.Y;
			int value3 = (int)obj.Z;
			return HashCode.Combine(value, value2, value3);
		}
	}

	private sealed class FishTable : Table<ExtendedFish>, IDisposable
	{
		private class FishFilterColumn : ColumnFlags<FishFilter, ExtendedFish>
		{
			private FishFilter[] FlagValues = Array.Empty<FishFilter>();

			private string[] FlagNames = Array.Empty<string>();

			protected sealed override IReadOnlyList<FishFilter> Values => FlagValues;

			protected sealed override string[] Names => FlagNames;

			public sealed override FishFilter FilterValue => GatherBuddy.Config.ShowFish;

			protected void SetFlags(params FishFilter[] flags)
			{
				FlagValues = flags;
				AllFlags = flags.Aggregate((FishFilter f, FishFilter g) => f | g);
			}

			protected void SetNames(params string[] names)
			{
				FlagNames = names;
			}

			protected void SetFlagsAndNames(params FishFilter[] flags)
			{
				SetFlags(flags);
				SetNames(flags.Select((FishFilter f) => f.ToString()).ToArray());
			}

			protected sealed override void SetValue(FishFilter f, bool value)
			{
				FishFilter fishFilter = (value ? (GatherBuddy.Config.ShowFish | f) : (GatherBuddy.Config.ShowFish & ~f));
				if (fishFilter != GatherBuddy.Config.ShowFish)
				{
					GatherBuddy.Config.ShowFish = fishFilter;
					GatherBuddy.Config.Save();
				}
			}
		}

		private sealed class NameColumn : ColumnString<ExtendedFish>
		{
			public override float Width => _nameColumnWidth * ImGuiHelpers.GlobalScale;

			public NameColumn()
			{
				//IL_0008: Unknown result type (might be due to invalid IL or missing references)
				//IL_000f: Unknown result type (might be due to invalid IL or missing references)
				//IL_0010: Unknown result type (might be due to invalid IL or missing references)
				Flags = (ImGuiTableColumnFlags)(Flags | 0x60);
			}

			public override string ToName(ExtendedFish item)
			{
				//IL_000e: Unknown result type (might be due to invalid IL or missing references)
				return item.Data.Name[GatherBuddy.Language];
			}

			public override void DrawColumn(ExtendedFish item, int id)
			{
				//IL_005a: Unknown result type (might be due to invalid IL or missing references)
				//IL_0064: Unknown result type (might be due to invalid IL or missing references)
				using (ImRaii.PushStyle((ImGuiStyleVar)13, ItemSpacing / 2f))
				{
					ImGuiUtil.HoverIcon(item.Icon, LineIconSize);
					ImGui.SameLine();
					bool flag;
					using (item.Data.HasOverridenData ? ImRaii.PushColor((ImGuiCol)0, ColorId.CustomFishData.Value()) : null)
					{
						flag = ImGui.Selectable(ImU8String.op_Implicit(item.Data.Name[GatherBuddy.Language]), false, (ImGuiSelectableFlags)0, default(Vector2));
					}
					bool num = ImGui.IsItemHovered();
					_plugin.Interface.CreateContextMenu(item.Data);
					if (flag)
					{
						_plugin.Executor.GatherItem(item.Data);
					}
					if (num)
					{
						item.SetTooltip(item.Uptime.Item1.Territory, IconSize, SmallIconSize, WeatherIconSize, printName: false);
					}
				}
			}
		}

		private sealed class CaughtColumn : FishFilterColumn
		{
			public override float Width => _caughtColumnWidth * ImGuiHelpers.GlobalScale;

			public CaughtColumn()
			{
				//IL_0008: Unknown result type (might be due to invalid IL or missing references)
				//IL_000f: Unknown result type (might be due to invalid IL or missing references)
				//IL_0010: Unknown result type (might be due to invalid IL or missing references)
				Flags = (ImGuiTableColumnFlags)(Flags | 0x20);
				SetFlags(FishFilter.AlreadyCaught, FishFilter.Uncaught, FishFilter.NotInLog);
				SetNames("Already Caught", "Uncaught", "Not In Log");
			}

			public override void DrawColumn(ExtendedFish fish, int _)
			{
				//IL_0000: Unknown result type (might be due to invalid IL or missing references)
				using (ImRaii.PushFont(UiBuilder.IconFont))
				{
					if (!fish.Data.InLog)
					{
						using (ImRaii.PushColor((ImGuiCol)0, 4288675840u))
						{
							ImGuiUtil.Center(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61736));
							return;
						}
					}
					if (fish.Unlocked)
					{
						using (ImRaii.PushColor((ImGuiCol)0, 4278222848u))
						{
							ImGuiUtil.Center(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61452));
							return;
						}
					}
					using (ImRaii.PushColor((ImGuiCol)0, 4278190208u))
					{
						ImGuiUtil.Center(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61453));
					}
				}
			}

			public override bool FilterFunc(ExtendedFish fish)
			{
				if (!fish.Data.InLog)
				{
					return FilterValue.HasFlag(FishFilter.NotInLog);
				}
				if (!fish.Unlocked)
				{
					return FilterValue.HasFlag(FishFilter.Uncaught);
				}
				return FilterValue.HasFlag(FishFilter.AlreadyCaught);
			}

			public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
			{
				if (!lhs.Data.InLog)
				{
					return rhs.Data.InLog ? 1 : 0;
				}
				if (!rhs.Data.InLog)
				{
					return -1;
				}
				int num = (lhs.Unlocked ? ((!rhs.Unlocked) ? 1 : 0) : (rhs.Unlocked ? (-1) : 0));
				if (num != 0)
				{
					return num;
				}
				return _nextUptimeColumn.Compare(lhs, rhs);
			}
		}

		private sealed class NextUptimeColumn : FishFilterColumn
		{
			public override float Width => _nextUptimeColumnWidth * ImGuiHelpers.GlobalScale;

			public NextUptimeColumn()
			{
				//IL_0008: Unknown result type (might be due to invalid IL or missing references)
				//IL_000e: Unknown result type (might be due to invalid IL or missing references)
				//IL_000f: Unknown result type (might be due to invalid IL or missing references)
				Flags = (ImGuiTableColumnFlags)(Flags | 2);
				SetFlags(FishFilter.Available, FishFilter.Unavailable, FishFilter.FishDependency);
				SetNames("Currently Available", "Currently Unavailable", "Dependent On Other Restrictions");
			}

			public override void DrawColumn(ExtendedFish item, int _)
			{
				DrawTimeInterval(item.Uptime.Item2, item.UptimeDependency);
			}

			public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
			{
				TimeInterval item = lhs.Uptime.Item2;
				TimeInterval item2 = rhs.Uptime.Item2;
				TimeStamp serverTime = GatherBuddy.Time.ServerTime;
				bool flag = item.InRange(serverTime);
				bool flag2 = item2.InRange(serverTime);
				if (flag != flag2)
				{
					return flag2.CompareTo(flag);
				}
				if (flag)
				{
					int num = item.End.CompareTo(item2.End);
					if (num != 0)
					{
						return num;
					}
					return item.Start.CompareTo(item2.Start);
				}
				int num2 = item.Start.CompareTo(item2.Start);
				if (num2 != 0)
				{
					return num2;
				}
				return item.End.CompareTo(item2.End);
			}

			public override bool FilterFunc(ExtendedFish item)
			{
				if (item.UptimeDependency && !FilterValue.HasFlag(FishFilter.FishDependency))
				{
					return false;
				}
				TimeInterval item2 = item.Uptime.Item2;
				return FilterValue.HasFlag(item2.InRange(GatherBuddy.Time.ServerTime) ? FishFilter.Available : FishFilter.Unavailable);
			}
		}

		private sealed class BaitColumn : ColumnString<ExtendedFish>
		{
			public override float Width => _baitColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ExtendedFish item)
			{
				return item.Bait[0].Name;
			}

			public override void DrawColumn(ExtendedFish item, int _)
			{
				//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
				using (ImRaii.PushStyle((ImGuiStyleVar)13, ItemSpacing / 2f))
				{
					Bait bait = (item.Bait[0].Fish as Bait) ?? Bait.Unknown;
					ImGuiUtil.HoverIcon(item.Bait[0].Icon, LineIconSize);
					ImGui.SameLine();
					bool condition;
					ColorId color;
					if (bait.Id == 0 || CurrentBait.HasItem(bait.Id) <= 0)
					{
						condition = false;
						color = ColorId.DisabledText;
					}
					else
					{
						ColorId colorId = ((bait.Id == GatherBuddy.CurrentBait.Current) ? ColorId.HighlightText : ColorId.AvailableBait);
						color = colorId;
						condition = true;
					}
					using (ImRaii.PushColor((ImGuiCol)0, color.Value(), condition))
					{
						if (ImGui.Selectable(ImU8String.op_Implicit(item.Bait[0].Name), false, (ImGuiSelectableFlags)0, default(Vector2)) && GatherBuddy.CurrentBait.ChangeBait(bait.Id) == CurrentBait.ChangeBaitReturn.NotInInventory)
						{
							Communicator.NoBaitFound(bait);
						}
					}
					CreateContextMenu(item.Data.InitialBait);
				}
			}
		}

		private sealed class AetheryteColumn : ColumnString<ExtendedFish>
		{
			public override float Width => _closestAetheryteColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ExtendedFish item)
			{
				return item.Uptime.Item1.ClosestAetheryte?.Name ?? "None";
			}

			public override void DrawColumn(ExtendedFish item, int _)
			{
				//IL_002a: Unknown result type (might be due to invalid IL or missing references)
				//IL_0019: Unknown result type (might be due to invalid IL or missing references)
				Aetheryte closestAetheryte = item.Uptime.Item1.ClosestAetheryte;
				if (closestAetheryte == null)
				{
					ImGui.Text(ImU8String.op_Implicit("None"));
					return;
				}
				if (ImGui.Selectable(ImU8String.op_Implicit(closestAetheryte.Name), false, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					Executor.TeleportToAetheryte(closestAetheryte);
				}
				HoverTooltip(item.Aetherytes);
			}

			public override bool FilterFunc(ExtendedFish item)
			{
				string aetherytes = item.Aetherytes;
				if (FilterValue.Length == 0)
				{
					return true;
				}
				return FilterRegex?.IsMatch(aetherytes) ?? aetherytes.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
			}
		}

		private sealed class PatchColumn : ColumnFlags<PatchFlag, ExtendedFish>
		{
			private static readonly string[] FlagNames = (from p in Enum.GetValues<PatchFlag>()
				select p.ToPatch().ToVersionString() + " - " + p.ToPatch().ToPatchName()).ToArray();

			protected override string[] Names => FlagNames;

			protected override IReadOnlyList<PatchFlag> Values => Enum.GetValues<PatchFlag>();

			public override float Width => _patchColumnWidth * ImGuiHelpers.GlobalScale;

			public override PatchFlag FilterValue => ~GatherBuddy.Config.HideFishPatch;

			public PatchColumn()
			{
				AllFlags = Enum.GetValues<PatchFlag>().Aggregate((PatchFlag l, PatchFlag r) => l | r);
			}

			protected override void SetValue(PatchFlag f, bool v)
			{
				PatchFlag patchFlag = (v ? (GatherBuddy.Config.HideFishPatch & ~f) : (GatherBuddy.Config.HideFishPatch | f));
				if (patchFlag != GatherBuddy.Config.HideFishPatch)
				{
					GatherBuddy.Config.HideFishPatch = patchFlag;
					GatherBuddy.Config.Save();
				}
			}

			public override void DrawColumn(ExtendedFish item, int _)
			{
				//IL_0010: Unknown result type (might be due to invalid IL or missing references)
				ImGui.Text(ImU8String.op_Implicit(item.Data.Patch.ToVersionString()));
				ImGuiUtil.HoverTooltip(item.Data.Patch.ToPatchName(), (ImGuiHoveredFlags)0);
			}

			public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
			{
				return lhs.Data.Patch.CompareTo(rhs.Data.Patch);
			}

			public override bool FilterFunc(ExtendedFish item)
			{
				return FilterValue.HasFlag(item.Data.Patch.ToPatchFlag());
			}
		}

		private sealed class TypeColumn : FishFilterColumn
		{
			public override float Width => _typeColumnWidth * ImGuiHelpers.GlobalScale;

			public TypeColumn()
			{
				SetFlags(FishFilter.SmallFish, FishFilter.BigFish, FishFilter.Spearfishing, FishFilter.OceanFish);
				SetNames("Regular Fish", "Big Fish", "Spearfishing", "Oceanfishing");
			}

			public override void DrawColumn(ExtendedFish item, int _)
			{
				//IL_0006: Unknown result type (might be due to invalid IL or missing references)
				ImGui.Text(ImU8String.op_Implicit(item.FishType));
			}

			public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
			{
				return string.Compare(lhs.FishType, rhs.FishType, StringComparison.InvariantCulture);
			}

			public override bool FilterFunc(ExtendedFish item)
			{
				if (item.Data.OceanFish)
				{
					return FilterValue.HasFlag(FishFilter.OceanFish);
				}
				if (item.Data.IsSpearFish)
				{
					return FilterValue.HasFlag(FishFilter.Spearfishing);
				}
				if (item.Data.IsBigFish)
				{
					return FilterValue.HasFlag(FishFilter.BigFish);
				}
				return FilterValue.HasFlag(FishFilter.SmallFish);
			}
		}

		private sealed class CollectibleColumn : FishFilterColumn
		{
			public override float Width => _collectibleColumnWidth * ImGuiHelpers.GlobalScale;

			public CollectibleColumn()
			{
				SetFlags(FishFilter.Collectible, FishFilter.NotCollectible);
				SetNames("Collectible", "Not Collectible");
			}

			public override void DrawColumn(ExtendedFish fish, int _)
			{
				//IL_0000: Unknown result type (might be due to invalid IL or missing references)
				using (ImRaii.PushFont(UiBuilder.IconFont))
				{
					if (fish.Collectible)
					{
						using (ImRaii.PushColor((ImGuiCol)0, 4278222848u))
						{
							ImGuiUtil.Center(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61452));
							return;
						}
					}
					using (ImRaii.PushColor((ImGuiCol)0, 4278190208u))
					{
						ImGuiUtil.Center(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61453));
					}
				}
			}

			public override bool FilterFunc(ExtendedFish fish)
			{
				if (!fish.Collectible)
				{
					return FilterValue.HasFlag(FishFilter.NotCollectible);
				}
				return FilterValue.HasFlag(FishFilter.Collectible);
			}

			public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
			{
				if (!lhs.Collectible)
				{
					if (!rhs.Collectible)
					{
						return 0;
					}
					return -1;
				}
				return (!rhs.Collectible) ? 1 : 0;
			}
		}

		private sealed class FolkloreColumn : ColumnString<ExtendedFish>
		{
			public override float Width => _folkloreColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ExtendedFish item)
			{
				return item.Data.Folklore;
			}
		}

		private sealed class UptimesColumn : FishFilterColumn
		{
			public override float Width => _uptimeColumnWidth * ImGuiHelpers.GlobalScale;

			public UptimesColumn()
			{
				SetFlags(FishFilter.TimeDependency, FishFilter.WeatherDependency, FishFilter.NoDependency);
				SetNames("Dependent on Time of Day", "Dependent on Weather", "No Dependencies");
			}

			public override void DrawColumn(ExtendedFish fish, int _)
			{
				ImGuiUtil.RightAlign(fish.UptimeString);
			}

			public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
			{
				return lhs.UptimePercent.CompareTo(rhs.UptimePercent);
			}

			public override bool FilterFunc(ExtendedFish fish)
			{
				return fish.Data.FishRestrictions switch
				{
					FishRestrictions.None => FilterValue.HasFlag(FishFilter.NoDependency), 
					FishRestrictions.Time => FilterValue.HasFlag(FishFilter.TimeDependency), 
					FishRestrictions.Weather => FilterValue.HasFlag(FishFilter.WeatherDependency), 
					FishRestrictions.TimeAndWeather => FilterValue.HasFlag(FishFilter.TimeDependency | FishFilter.WeatherDependency), 
					_ => false, 
				};
			}
		}

		private sealed class BestSpotColumn : ColumnString<ExtendedFish>
		{
			public override float Width => _bestSpotColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ExtendedFish item)
			{
				return item.Uptime.Item1.Name;
			}

			public override void DrawColumn(ExtendedFish item, int _)
			{
				//IL_004e: Unknown result type (might be due to invalid IL or missing references)
				using (ImRaii.PushColor((ImGuiCol)0, ColorId.HighlightText.Value(), _plugin.FishRecorder.LastState != FishingState.None && item.Uptime.Item1.Id == _plugin.FishRecorder.Record.SpotId))
				{
					if (ImGui.Selectable(ImU8String.op_Implicit(ToName(item)), false, (ImGuiSelectableFlags)0, default(Vector2)))
					{
						_plugin.Executor.GatherLocation(item.Uptime.Item1);
					}
				}
				CreateContextMenu(item.Uptime.Item1 as FishingSpot);
				HoverTooltip(item.SpotNames);
			}

			public override bool FilterFunc(ExtendedFish item)
			{
				string spotNames = item.SpotNames;
				if (FilterValue.Length == 0)
				{
					return true;
				}
				return FilterRegex?.IsMatch(spotNames) ?? spotNames.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
			}
		}

		private sealed class BestZoneColumn : ColumnString<ExtendedFish>
		{
			public override float Width => _bestZoneColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ExtendedFish item)
			{
				return item.Uptime.Item1.Territory.Name;
			}

			public override void DrawColumn(ExtendedFish item, int _)
			{
				//IL_0035: Unknown result type (might be due to invalid IL or missing references)
				using (ImRaii.PushColor((ImGuiCol)0, ColorId.HighlightText.Value(), Dalamud.ClientState.TerritoryType == item.Uptime.Item1.Territory.Id))
				{
					if (ImGui.Selectable(ImU8String.op_Implicit(ToName(item)), false, (ImGuiSelectableFlags)0, default(Vector2)))
					{
						Executor.TeleportToTerritory(item.Uptime.Item1.Territory);
					}
				}
				HoverTooltip(item.Territories);
			}

			public override bool FilterFunc(ExtendedFish item)
			{
				string territories = item.Territories;
				if (FilterValue.Length == 0)
				{
					return true;
				}
				return FilterRegex?.IsMatch(territories) ?? territories.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
			}
		}

		private sealed class ItemIdColumn : Column<ExtendedFish>
		{
			public override float Width => _itemIdColumnWidth;

			public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
			{
				return lhs.Data.ItemId.CompareTo(rhs.Data.ItemId);
			}

			public override void DrawColumn(ExtendedFish item, int _)
			{
				ImGuiUtil.RightAlign($"{item.Data.ItemId}");
			}
		}

		private sealed class FishIdColumn : Column<ExtendedFish>
		{
			public override float Width => _fishIdColumnWidth;

			public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
			{
				return lhs.Data.FishId.CompareTo(rhs.Data.FishId);
			}

			public override void DrawColumn(ExtendedFish item, int _)
			{
				ImGuiUtil.RightAlign($"{item.Data.FishId}{(item.Data.IsSpearFish ? " (sf)" : string.Empty)}");
			}
		}

		private static float _nameColumnWidth;

		private static float _caughtColumnWidth;

		private static float _nextUptimeColumnWidth;

		private static float _uptimeColumnWidth;

		private static float _baitColumnWidth;

		private static float _closestAetheryteColumnWidth;

		private static float _typeColumnWidth;

		private static float _collectibleColumnWidth;

		private static float _patchColumnWidth;

		private static float _folkloreColumnWidth;

		private static float _bestSpotColumnWidth;

		private static float _bestZoneColumnWidth;

		private static float _itemIdColumnWidth;

		private static float _fishIdColumnWidth;

		private static float _globalScale;

		private static readonly NameColumn _nameColumn = new NameColumn
		{
			Label = "Item Name..."
		};

		private static readonly CaughtColumn _caughtColumn = new CaughtColumn
		{
			Label = "Log"
		};

		private static readonly NextUptimeColumn _nextUptimeColumn = new NextUptimeColumn
		{
			Label = "Next Uptime"
		};

		private static readonly UptimesColumn _uptimeColumn = new UptimesColumn
		{
			Label = "Up%"
		};

		private static readonly BaitColumn _baitColumn = new BaitColumn
		{
			Label = "Bait..."
		};

		private static readonly AetheryteColumn _aetheryteColumn = new AetheryteColumn
		{
			Label = "Aetheryte..."
		};

		private static readonly TypeColumn _typeColumn = new TypeColumn
		{
			Label = "Fish Type"
		};

		private static readonly CollectibleColumn _collectibleColumn = new CollectibleColumn
		{
			Label = "Coll."
		};

		private static readonly PatchColumn _patchColumn = new PatchColumn
		{
			Label = "Patch"
		};

		private static readonly FolkloreColumn _folkloreColumn = new FolkloreColumn
		{
			Label = "Folklore..."
		};

		private static readonly BestSpotColumn _bestSpotColumn = new BestSpotColumn
		{
			Label = "Best Spot..."
		};

		private static readonly BestZoneColumn _bestZoneColumn = new BestZoneColumn
		{
			Label = "Best Zone..."
		};

		private static readonly ItemIdColumn _itemIdColumn = new ItemIdColumn
		{
			Label = "Item Id"
		};

		private static readonly FishIdColumn _fishIdColumn = new FishIdColumn
		{
			Label = "G. Id"
		};

		protected override void PreDraw()
		{
			if (_globalScale != ImGuiHelpers.GlobalScale)
			{
				_globalScale = ImGuiHelpers.GlobalScale;
				_caughtColumnWidth = TextWidth(_caughtColumn.Label) / Scale + 10f;
				_nameColumnWidth = (Items.Max((ExtendedFish i) => TextWidth(i.Data.Name[GatherBuddy.Language])) + ItemSpacing.X + LineIconSize.X) / Scale;
				_nextUptimeColumnWidth = System.Math.Max(TextWidth("99:99 Minutes") / Scale, TextWidth(_nextUptimeColumn.Label) / Scale + 10f);
				_uptimeColumnWidth = TextWidth("999.9%") / Scale;
				_baitColumnWidth = (Items.Max((ExtendedFish f) => TextWidth(f.Bait.First().Name)) + ItemSpacing.X + LineIconSize.X) / Scale;
				_closestAetheryteColumnWidth = GatherBuddy.GameData.Aetherytes.Values.Max((Aetheryte a) => TextWidth(a.Name)) / Scale;
				_typeColumnWidth = TextWidth("Spearfishing") / Scale;
				_collectibleColumnWidth = TextWidth(_collectibleColumn.Label) / Scale + 10f;
				_patchColumnWidth = TextWidth(_patchColumn.Label) / Scale + 10f;
				_folkloreColumnWidth = Items.Max((ExtendedFish i) => TextWidth(i.Data.Folklore)) / Scale;
				_bestSpotColumnWidth = GatherBuddy.GameData.FishingSpots.Values.Max((FishingSpot a) => TextWidth(a.Name)) / Scale;
				_bestZoneColumnWidth = GatherBuddy.GameData.Territories.Values.Max((Territory a) => TextWidth(a.Name)) / Scale;
				_itemIdColumnWidth = System.Math.Max(TextWidth("999999") / Scale, TextWidth(_itemIdColumn.Label) / Scale + 10f);
				_fishIdColumnWidth = System.Math.Max(TextWidth("99999") / Scale, TextWidth(_fishIdColumn.Label) / Scale + 10f);
			}
			GatherBuddy.FishLog.CheckForChanges();
		}

		public FishTable()
			: base("##FishTable", (ExtendedFishList.Count > 0) ? ((IReadOnlyCollection<ExtendedFish>)_extendedFishList) : ((IReadOnlyCollection<ExtendedFish>)new List<ExtendedFish>()), new Column<ExtendedFish>[14]
			{
				_nameColumn, _caughtColumn, _nextUptimeColumn, _uptimeColumn, _baitColumn, _bestSpotColumn, _typeColumn, _collectibleColumn, _patchColumn, _folkloreColumn,
				_aetheryteColumn, _bestZoneColumn, _itemIdColumn, _fishIdColumn
			})
		{
			//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
			//IL_00c5: Unknown result type (might be due to invalid IL or missing references)
			//IL_00c6: Unknown result type (might be due to invalid IL or missing references)
			base.Sortable = true;
			GatherBuddy.UptimeManager.UptimeChange += OnUptimeChange;
			Flags = (ImGuiTableFlags)(Flags | 7);
			GatherBuddy.FishLog.Change += OnLogChange;
		}

		public void Dispose()
		{
			GatherBuddy.UptimeManager.UptimeChange -= OnUptimeChange;
			GatherBuddy.FishLog.Change -= OnLogChange;
		}

		private void OnLogChange()
		{
			foreach (ExtendedFish item in Items)
			{
				item.Unlocked = GatherBuddy.FishLog.IsUnlocked(item.Data);
			}
			if (_caughtColumn.FilterValue != _caughtColumn.AllFlags)
			{
				FilterDirty = true;
			}
			else if (SortIdx == 1)
			{
				SortDirty = true;
			}
		}

		private void OnUptimeChange(IGatherable item)
		{
			if (item.Type == ObjectType.Fish)
			{
				FilterDirty = true;
			}
		}
	}

	public class ExtendedFish
	{
		public struct BaitOrder
		{
			public ISharedImmediateTexture Icon;

			public string Name;

			public object? Fish;

			public ISharedImmediateTexture? HookSet;

			public (string, uint) Bite;
		}

		public struct Predator
		{
			public Fish Fish;

			public ISharedImmediateTexture Icon;

			public string Name;

			public string Amount;
		}

		public static class Bites
		{
			public static readonly (string, uint) Weak = ("  !  ", 4294926368u);

			public static readonly (string, uint) Strong = (" ! ! ", 4284534832u);

			public static readonly (string, uint) Legendary = (" !!! ", 4278206656u);

			public static readonly (string, uint) Unknown = (" ? ? ", 4282400832u);

			public static (string, uint) FromBiteType(BiteType bite)
			{
				return bite switch
				{
					BiteType.Weak => Weak, 
					BiteType.Strong => Strong, 
					BiteType.Legendary => Legendary, 
					_ => Unknown, 
				};
			}
		}

		public Fish Data;

		public ISharedImmediateTexture Icon;

		public string Territories = string.Empty;

		public string SpotNames = string.Empty;

		public string Aetherytes = string.Empty;

		public string Time = string.Empty;

		public ISharedImmediateTexture[] WeatherIcons = Array.Empty<ISharedImmediateTexture>();

		public ISharedImmediateTexture[] TransitionIcons = Array.Empty<ISharedImmediateTexture>();

		public BaitOrder[] Bait = Array.Empty<BaitOrder>();

		public ISharedImmediateTexture? Snagging;

		public ISharedImmediateTexture? Lure;

		public Predator[] Predators = Array.Empty<Predator>();

		public string Patch = string.Empty;

		public string UptimeString = string.Empty;

		public string Intuition = string.Empty;

		public string FishType = string.Empty;

		public bool UptimeDependency;

		public ushort UptimePercent;

		public bool Unlocked;

		public bool Collectible
		{
			get
			{
				//IL_0006: Unknown result type (might be due to invalid IL or missing references)
				//IL_000b: Unknown result type (might be due to invalid IL or missing references)
				Item itemData = Data.ItemData;
				return ((Item)(ref itemData)).IsCollectable;
			}
		}

		public byte MultiHookLower => Data.MultiHookLower;

		public byte MutliHookUpper => Data.MultiHookUpper;

		public short Points => Data.Points;

		public (ILocation, TimeInterval) Uptime => GatherBuddy.UptimeManager.BestLocation(Data);

		private static ushort SetUptime(Fish fish)
		{
			long num = 10000L;
			if (!fish.Interval.AlwaysUp())
			{
				num = num * fish.Interval.OnTime / 175000 / 24;
			}
			ushort num2 = 0;
			foreach (FishingSpot fishingSpot in fish.FishingSpots)
			{
				long num3 = num * fishingSpot.Territory.WeatherRates.ChanceForWeather(fish.PreviousWeather) * fishingSpot.Territory.WeatherRates.ChanceForWeather(fish.CurrentWeather) / 10000;
				if (num3 > num2)
				{
					num2 = (ushort)num3;
				}
			}
			return num2;
		}

		private static ISharedImmediateTexture[] SetWeather(Fish fish)
		{
			if (!fish.FishRestrictions.HasFlag(FishRestrictions.Weather) || fish.CurrentWeather.Length == 0)
			{
				return Array.Empty<ISharedImmediateTexture>();
			}
			return fish.CurrentWeather.Select(delegate(global::GatherBuddy.Structs.Weather w)
			{
				//IL_001b: Unknown result type (might be due to invalid IL or missing references)
				//IL_0020: Unknown result type (might be due to invalid IL or missing references)
				ITextureProvider textureProvider = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val = new GameIconLookup((uint)w.Icon, false, true, (ClientLanguage?)null);
				return textureProvider.GetFromGameIcon(ref val);
			}).ToArray();
		}

		private static ISharedImmediateTexture[] SetTransition(Fish fish)
		{
			if (!fish.FishRestrictions.HasFlag(FishRestrictions.Weather) || fish.PreviousWeather.Length == 0)
			{
				return Array.Empty<ISharedImmediateTexture>();
			}
			return fish.PreviousWeather.Select(delegate(global::GatherBuddy.Structs.Weather w)
			{
				//IL_001b: Unknown result type (might be due to invalid IL or missing references)
				//IL_0020: Unknown result type (might be due to invalid IL or missing references)
				ITextureProvider textureProvider = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val = new GameIconLookup((uint)w.Icon, false, true, (ClientLanguage?)null);
				return textureProvider.GetFromGameIcon(ref val);
			}).ToArray();
		}

		private static Predator[] SetPredators(Fish fish)
		{
			if (fish.Predators.Length == 0)
			{
				return Array.Empty<Predator>();
			}
			return fish.Predators.Select(delegate((Fish, int) p)
			{
				//IL_0038: Unknown result type (might be due to invalid IL or missing references)
				//IL_0059: Unknown result type (might be due to invalid IL or missing references)
				//IL_005e: Unknown result type (might be due to invalid IL or missing references)
				//IL_0071: Unknown result type (might be due to invalid IL or missing references)
				//IL_0076: Unknown result type (might be due to invalid IL or missing references)
				Predator result = new Predator
				{
					Fish = p.Item1,
					Amount = p.Item2.ToString(),
					Name = p.Item1.Name[GatherBuddy.Language]
				};
				ITextureProvider textureProvider = Icons.DefaultStorage.TextureProvider;
				Item itemData = p.Item1.ItemData;
				GameIconLookup val = new GameIconLookup((uint)((Item)(ref itemData)).Icon, false, true, (ClientLanguage?)null);
				result.Icon = textureProvider.GetFromGameIcon(ref val);
				return result;
			}).ToArray();
		}

		private static BaitOrder[] SetBait(Fish fish)
		{
			//IL_00b7: Unknown result type (might be due to invalid IL or missing references)
			//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
			//IL_0145: Unknown result type (might be due to invalid IL or missing references)
			//IL_014a: Unknown result type (might be due to invalid IL or missing references)
			//IL_015e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0163: Unknown result type (might be due to invalid IL or missing references)
			//IL_017e: Unknown result type (might be due to invalid IL or missing references)
			if (fish.IsSpearFish)
			{
				return new BaitOrder[1]
				{
					new BaitOrder
					{
						Name = string.Intern(fish.Size.ToName() + " and " + fish.Speed.ToName()),
						Fish = null,
						Icon = Icons.FromSize(fish.Size),
						Bite = Bites.Unknown,
						HookSet = null
					}
				};
			}
			BaitOrder[] array = new BaitOrder[fish.Mooches.Length + 1];
			Bait initialBait = fish.InitialBait;
			BaitOrder baitOrder = default(BaitOrder);
			ITextureProvider textureProvider = Icons.DefaultStorage.TextureProvider;
			GameIconLookup val = new GameIconLookup((uint)initialBait.Icon, false, true, (ClientLanguage?)null);
			baitOrder.Icon = textureProvider.GetFromGameIcon(ref val);
			baitOrder.Name = initialBait.Name;
			baitOrder.Fish = initialBait;
			array[0] = baitOrder;
			for (int i = 0; i < fish.Mooches.Length; i++)
			{
				Fish fish2 = fish.Mooches[i];
				array[i].HookSet = Icons.FromHookSet(fish2.HookSet);
				array[i].Bite = Bites.FromBiteType(fish2.BiteType);
				int num = i + 1;
				baitOrder = default(BaitOrder);
				ITextureProvider textureProvider2 = Icons.DefaultStorage.TextureProvider;
				Item itemData = fish2.ItemData;
				val = new GameIconLookup((uint)((Item)(ref itemData)).Icon, false, true, (ClientLanguage?)null);
				baitOrder.Icon = textureProvider2.GetFromGameIcon(ref val);
				baitOrder.Name = fish2.Name[GatherBuddy.Language];
				baitOrder.Fish = fish2;
				array[num] = baitOrder;
			}
			array[^1].HookSet = Icons.FromHookSet(fish.HookSet);
			array[^1].Bite = Bites.FromBiteType(fish.BiteType);
			return array;
		}

		private static ISharedImmediateTexture? SetSnagging(Fish fish, IEnumerable<BaitOrder> baitOrder)
		{
			if (fish.Snagging == global::GatherBuddy.Enums.Snagging.Required)
			{
				return Icons.Snagging;
			}
			if (!baitOrder.Any((BaitOrder bait) => bait.Fish is Fish fish2 && fish2.Snagging == global::GatherBuddy.Enums.Snagging.Required))
			{
				return null;
			}
			return Icons.Snagging;
		}

		private static ISharedImmediateTexture? SetLure(Fish fish, IEnumerable<BaitOrder> baitOrder)
		{
			Lure lure = fish.Lure;
			if (lure == global::GatherBuddy.Enums.Lure.None)
			{
				lure = baitOrder.Select((BaitOrder b) => b.Fish).OfType<Fish>().FirstOrDefault((Fish f) => f.Lure != global::GatherBuddy.Enums.Lure.None)?.Lure ?? global::GatherBuddy.Enums.Lure.None;
			}
			return (ISharedImmediateTexture?)(lure switch
			{
				global::GatherBuddy.Enums.Lure.Ambitious => Icons.AmbitiousLure, 
				global::GatherBuddy.Enums.Lure.Modest => Icons.ModestLure, 
				_ => null, 
			});
		}

		private static bool SetUptimeDependency(Fish fish, IEnumerable<BaitOrder> baitOrder)
		{
			foreach (BaitOrder item in baitOrder)
			{
				if (item.Fish is Fish f && CheckRestrictions(f))
				{
					return true;
				}
			}
			return fish.Predators.Any(((Fish, int) p) => CheckRestrictions(p.Item1));
			bool CheckRestrictions(Fish fish2)
			{
				if (fish2.FishRestrictions.HasFlag(FishRestrictions.Time))
				{
					if (!fish.FishRestrictions.HasFlag(FishRestrictions.Time))
					{
						return true;
					}
					if (!fish2.Interval.Contains(fish.Interval))
					{
						return true;
					}
				}
				if (fish2.FishRestrictions.HasFlag(FishRestrictions.Weather))
				{
					if (!fish.FishRestrictions.HasFlag(FishRestrictions.Weather))
					{
						return true;
					}
					if (fish2.CurrentWeather.Length != 0 && fish.CurrentWeather.Any((global::GatherBuddy.Structs.Weather w) => !fish2.CurrentWeather.Contains(w)))
					{
						return true;
					}
					if (fish2.PreviousWeather.Length != 0 && fish.PreviousWeather.Any((global::GatherBuddy.Structs.Weather w) => !fish2.PreviousWeather.Contains(w)))
					{
						return true;
					}
				}
				return false;
			}
		}

		private static string SetIntuition(Fish data)
		{
			int intuitionLength = data.IntuitionLength;
			if (intuitionLength <= 0)
			{
				return string.Empty;
			}
			int num = intuitionLength / 60;
			int num2 = intuitionLength % 60;
			if (num2 == 0)
			{
				if (num != 1)
				{
					return string.Intern($"Intuition for {num} Minutes");
				}
				return "Intuition for 1 Minute";
			}
			return string.Intern($"Intuition for {num}:{num2:D2} Minutes");
		}

		public ExtendedFish(Fish data)
		{
			Data = data;
			Update();
		}

		public void Update()
		{
			//IL_0011: Unknown result type (might be due to invalid IL or missing references)
			//IL_0016: Unknown result type (might be due to invalid IL or missing references)
			//IL_0029: Unknown result type (might be due to invalid IL or missing references)
			//IL_002e: Unknown result type (might be due to invalid IL or missing references)
			ITextureProvider textureProvider = Icons.DefaultStorage.TextureProvider;
			Item itemData = Data.ItemData;
			GameIconLookup val = new GameIconLookup((uint)((Item)(ref itemData)).Icon, false, true, (ClientLanguage?)null);
			Icon = textureProvider.GetFromGameIcon(ref val);
			Territories = string.Join('\n', Data.FishingSpots.Select((FishingSpot f) => f.Territory.Name).Distinct());
			if (!Territories.Contains('\n'))
			{
				Territories = "\0" + Territories;
			}
			SpotNames = string.Join('\n', Data.FishingSpots.Select((FishingSpot f) => f.Name).Distinct());
			if (!SpotNames.Contains('\n'))
			{
				SpotNames = "\0" + SpotNames;
			}
			Aetherytes = string.Join('\n', (from f in Data.FishingSpots
				where f.ClosestAetheryte != null
				select f.ClosestAetheryte.Name).Distinct());
			if (!Aetherytes.Contains('\n'))
			{
				Aetherytes = "\0" + Aetherytes;
			}
			Patch = string.Intern("Patch " + Data.Patch.ToVersionString());
			FishType = (Data.OceanFish ? "Ocean Fish" : (Data.IsSpearFish ? "Spearfishing" : (Data.IsBigFish ? "Big Fish" : "Regular Fish")));
			Time = ((!Data.FishRestrictions.HasFlag(FishRestrictions.Time)) ? "Always Up" : (Data.OceanFish ? PrintOceanTime(Data.OceanTime) : (Data.Interval.AlwaysUp() ? "Unknown Uptime" : string.Intern(Data.Interval.PrintHours()))));
			UptimePercent = SetUptime(Data);
			UptimeString = string.Intern(((float)(int)UptimePercent / 100f).ToString("F1", CultureInfo.InvariantCulture) + "%");
			if (UptimeString == "0.0%")
			{
				UptimeString = "<0.1%";
			}
			WeatherIcons = SetWeather(Data);
			TransitionIcons = SetTransition(Data);
			Predators = SetPredators(Data);
			Bait = SetBait(Data);
			Snagging = SetSnagging(Data, Bait);
			Lure = SetLure(Data, Bait);
			UptimeDependency = SetUptimeDependency(Data, Bait);
			Intuition = SetIntuition(Data);
			Unlocked = GatherBuddy.FishLog.IsUnlocked(Data);
		}

		private static string PrintOceanTime(OceanTime time)
		{
			return time switch
			{
				OceanTime.Sunset => "Sunset", 
				OceanTime.Sunset | OceanTime.Night => "Sunset or Night", 
				OceanTime.Sunset | OceanTime.Day => "Sunset or Day", 
				OceanTime.Night => "Night", 
				OceanTime.Night | OceanTime.Day => "Day or Night", 
				OceanTime.Day => "Day", 
				_ => "Unknown Uptime", 
			};
		}

		private static void PrintName(ExtendedFish fish)
		{
			//IL_000e: Unknown result type (might be due to invalid IL or missing references)
			ImUtf8.TextFramed(fish.Data.Name[GatherBuddy.Language].AsSpan(), 0u, default(Vector2), 0u, ImGui.GetColorU32((ImGuiCol)0));
		}

		private static void PrintTime(ExtendedFish fish)
		{
			ImUtf8.TextFramed(fish.Time.AsSpan(), ColorId.HeaderEorzeaTime.Value());
		}

		private static void PrintWeather(ExtendedFish fish, Vector2 weatherIconSize)
		{
			//IL_0079: Unknown result type (might be due to invalid IL or missing references)
			//IL_007e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0100: Unknown result type (might be due to invalid IL or missing references)
			//IL_0228: Unknown result type (might be due to invalid IL or missing references)
			//IL_01a2: Unknown result type (might be due to invalid IL or missing references)
			if (!fish.Data.FishRestrictions.HasFlag(FishRestrictions.Weather))
			{
				ImUtf8.TextFramed("No Weather Restrictions"u8, ColorId.HeaderWeather.Value());
				return;
			}
			if (fish.WeatherIcons.Length == 0 && fish.TransitionIcons.Length == 0)
			{
				ImUtf8.TextFramed("Unknown Weather Restrictions"u8, ColorId.HeaderWeather.Value());
				return;
			}
			ImGuiStylePtr style = ImGui.GetStyle();
			using ImRaii.Style style2 = ImRaii.PushStyle((ImGuiStyleVar)13, ((ImGuiStylePtr)(ref style)).ItemSpacing / 2f);
			Exception ex = default(Exception);
			if (fish.TransitionIcons.Length != 0)
			{
				AlignTextToSize((fish.TransitionIcons.Length > 1) ? "Requires one of" : "Requires", weatherIconSize);
				style2.Push((ImGuiStyleVar)13, Vector2.One * ImGuiHelpers.GlobalScale);
				ISharedImmediateTexture[] transitionIcons = fish.TransitionIcons;
				IDalamudTextureWrap val = default(IDalamudTextureWrap);
				foreach (ISharedImmediateTexture obj in transitionIcons)
				{
					ImGui.SameLine();
					if (obj.TryGetWrap(ref val, ref ex))
					{
						ImGui.Image(val.Handle, weatherIconSize);
					}
					else
					{
						ImGui.Dummy(weatherIconSize);
					}
				}
				style2.Pop();
				ImGui.SameLine();
				AlignTextToSize((fish.WeatherIcons.Length > 1) ? "followed by one of" : "followed by", weatherIconSize);
				if (fish.WeatherIcons.Length == 0)
				{
					ImGui.SameLine();
					AlignTextToSize(" Anything", weatherIconSize);
					return;
				}
				style2.Push((ImGuiStyleVar)13, Vector2.One * ImGuiHelpers.GlobalScale);
				transitionIcons = fish.WeatherIcons;
				IDalamudTextureWrap val2 = default(IDalamudTextureWrap);
				foreach (ISharedImmediateTexture obj2 in transitionIcons)
				{
					ImGui.SameLine();
					if (obj2.TryGetWrap(ref val2, ref ex))
					{
						ImGui.Image(val2.Handle, weatherIconSize);
					}
					else
					{
						ImGui.Dummy(weatherIconSize);
					}
				}
			}
			else
			{
				if (fish.WeatherIcons.Length == 0)
				{
					return;
				}
				AlignTextToSize((fish.WeatherIcons.Length > 1) ? "Requires one of" : "Requires", weatherIconSize);
				style2.Push((ImGuiStyleVar)13, Vector2.One * ImGuiHelpers.GlobalScale);
				ISharedImmediateTexture[] transitionIcons = fish.WeatherIcons;
				IDalamudTextureWrap val3 = default(IDalamudTextureWrap);
				foreach (ISharedImmediateTexture obj3 in transitionIcons)
				{
					ImGui.SameLine();
					if (obj3.TryGetWrap(ref val3, ref ex))
					{
						ImGui.Image(val3.Handle, weatherIconSize);
					}
					else
					{
						ImGui.Dummy(weatherIconSize);
					}
				}
			}
		}

		private static void PrintBait(ExtendedFish fish, Territory territory, Vector2 iconSize, Vector2 smallIconSize)
		{
			//IL_002e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			//IL_0079: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ac: Unknown result type (might be due to invalid IL or missing references)
			//IL_012e: Unknown result type (might be due to invalid IL or missing references)
			//IL_02e7: Unknown result type (might be due to invalid IL or missing references)
			//IL_02ec: Unknown result type (might be due to invalid IL or missing references)
			//IL_018f: Unknown result type (might be due to invalid IL or missing references)
			if (fish.Bait.Length == 0)
			{
				ImUtf8.TextFramed("Unknown Catch Method"u8, 4278190240u);
				return;
			}
			ImGuiStylePtr style = ImGui.GetStyle();
			using ImRaii.Style style2 = ImRaii.PushStyle((ImGuiStyleVar)13, ((ImGuiStylePtr)(ref style)).ItemSpacing / 2f);
			Vector2 cursorPos = ImGui.GetCursorPos();
			Vector2 vector = Vector2.Zero;
			Exception ex = default(Exception);
			if (fish.Snagging != null)
			{
				IDalamudTextureWrap val = default(IDalamudTextureWrap);
				if (fish.Snagging.TryGetWrap(ref val, ref ex))
				{
					ImGui.Image(val.Handle, iconSize);
				}
				else
				{
					ImGui.Dummy(iconSize);
				}
				ImGui.SameLine();
			}
			if (fish.Lure != null)
			{
				IDalamudTextureWrap val2 = default(IDalamudTextureWrap);
				if (fish.Lure.TryGetWrap(ref val2, ref ex))
				{
					ImGui.Image(val2.Handle, iconSize);
				}
				else
				{
					ImGui.Dummy(iconSize);
				}
				ImGui.SameLine();
			}
			float num = (smallIconSize.Y - ImGui.GetTextLineHeight()) / 2f;
			float num2 = (iconSize.Y - ImGui.GetTextLineHeight()) / 2f;
			IDalamudTextureWrap val3 = default(IDalamudTextureWrap);
			foreach (var item3 in fish.Bait.WithIndex())
			{
				BaitOrder item = item3.Value;
				int item2 = item3.Index;
				vector = iconSize;
				if (item.Icon.TryGetWrap(ref val3, ref ex))
				{
					ImGui.Image(val3.Handle, vector);
				}
				else
				{
					ImGui.Dummy(vector);
				}
				if (!fish.Data.IsSpearFish)
				{
					style2.Push((ImGuiStyleVar)13, Vector2.One);
					ImGui.SameLine();
					using (ImRaii.Group())
					{
						style2.Push((ImGuiStyleVar)10, Vector2.Zero);
						if (item.HookSet.TryGetWrap(ref val3, ref ex))
						{
							ImGui.Image(val3.Handle, smallIconSize);
						}
						else
						{
							ImGui.Dummy(smallIconSize);
						}
						ImUtf8.TextFramed(item.Bite.Item1.AsSpan(), item.Bite.Item2, smallIconSize);
						style2.Pop(2);
					}
				}
				ImGui.SameLine();
				float cursorPosY = ImGui.GetCursorPosY();
				bool flag = false;
				if (item.Fish is Fish fish2)
				{
					TimeInterval timeInterval = GatherBuddy.UptimeManager.NextUptime(fish2, territory, GatherBuddy.Time.ServerTime);
					if (timeInterval != TimeInterval.Always)
					{
						using (ImRaii.Group())
						{
							ImGui.SetCursorPosY(cursorPosY + num);
							ImUtf8.Text(item.Name.AsSpan());
							ImGui.SetCursorPosY(cursorPosY + smallIconSize.Y + num);
							DrawTimeInterval(timeInterval, uptimeDependency: false, rightAligned: false);
							flag = true;
						}
					}
				}
				ImGui.SetCursorPosY(cursorPosY + num2);
				if (!flag)
				{
					ImUtf8.Text(item.Name.AsSpan());
				}
				if (item2 == fish.Bait.Length - 1)
				{
					break;
				}
				ImGui.SameLine();
				ImGui.SetCursorPosY(cursorPosY + num2);
				ImUtf8.Text(" ? ".AsSpan());
				ImGui.SameLine();
			}
			float y = vector.Y;
			style = ImGui.GetStyle();
			ImGui.SetCursorPos(cursorPos + new Vector2(0f, y + ((ImGuiStylePtr)(ref style)).ItemSpacing.Y));
		}

		private static void PrintPredators(ExtendedFish fish, Territory territory, Vector2 iconSize)
		{
			//IL_0019: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Unknown result type (might be due to invalid IL or missing references)
			//IL_00bb: Unknown result type (might be due to invalid IL or missing references)
			if (fish.Predators.Length == 0 && fish.Intuition.Length == 0)
			{
				return;
			}
			ImGuiStylePtr style = ImGui.GetStyle();
			Vector2 itemSpacing = ((ImGuiStylePtr)(ref style)).ItemSpacing;
			itemSpacing.X = ImGuiHelpers.GlobalScale;
			using ImRaii.Style style2 = ImRaii.PushStyle((ImGuiStyleVar)13, itemSpacing);
			Vector2 vector = iconSize / 1.5f;
			float num = (vector.Y - ImGui.GetTextLineHeightWithSpacing()) / 2f;
			Predator[] predators = fish.Predators;
			IDalamudTextureWrap val = default(IDalamudTextureWrap);
			Exception ex = default(Exception);
			for (int i = 0; i < predators.Length; i++)
			{
				Predator predator = predators[i];
				float cursorPosY = ImGui.GetCursorPosY();
				using (ImUtf8.Group())
				{
					ImUtf8.TextFramed(predator.Amount.AsSpan(), 4278206656u, vector);
					ImGui.SameLine();
					if (predator.Icon.TryGetWrap(ref val, ref ex))
					{
						ImGui.Image(val.Handle, vector);
					}
					else
					{
						ImGui.Dummy(vector);
					}
					style2.Push((ImGuiStyleVar)13, new Vector2(3f * ImGuiHelpers.GlobalScale, 0f));
					ImGui.SameLine();
					ImGui.SetCursorPosY(cursorPosY + num);
					ImUtf8.Text(predator.Name.AsSpan());
					TimeInterval timeInterval = GatherBuddy.UptimeManager.NextUptime(predator.Fish, territory, GatherBuddy.Time.ServerTime);
					if (timeInterval != TimeInterval.Always)
					{
						style2.Push((ImGuiStyleVar)13, new Vector2(10f * ImGuiHelpers.GlobalScale, 0f));
						ImGui.SameLine();
						ImGui.SetCursorPosY(cursorPosY + num);
						DrawTimeInterval(timeInterval, uptimeDependency: false, rightAligned: false);
						style2.Pop();
					}
					style2.Pop();
				}
			}
			if (fish.Intuition.Length != 0)
			{
				ImUtf8.TextFramed(fish.Intuition.AsSpan(), 4286586880u);
			}
		}

		private static void PrintFolklore(ExtendedFish fish)
		{
			if (fish.Data.Folklore.Length != 0)
			{
				ImUtf8.TextFramed(fish.Data.Folklore.AsSpan(), 4286587008u);
				ImGui.SameLine();
			}
			ImUtf8.TextFramed(fish.Patch.AsSpan(), 4290822336u, default(Vector2), 4278190080u);
		}

		private static void PrintPoints(ExtendedFish fish)
		{
			if (fish.Data.Points > 0)
			{
				bool shouldAppend;
				Utf8StringHandler<TextStringHandlerBuffer> text = new Utf8StringHandler<TextStringHandlerBuffer>(13, 1, out shouldAppend);
				if (shouldAppend && text.AppendLiteral("Worth ") && text.AppendFormatted(fish.Data.Points))
				{
					text.AppendLiteral(" Points");
				}
				else
					_ = 0;
				ImUtf8.TextFramed(ref text, 4278215680u);
			}
		}

		public void SetTooltip(Territory territory, Vector2 iconSize, Vector2 smallIconSize, Vector2 weatherIconSize, bool printName, bool standAlone = true)
		{
			//IL_0013: Unknown result type (might be due to invalid IL or missing references)
			//IL_0018: Unknown result type (might be due to invalid IL or missing references)
			using (standAlone ? ImRaii.Tooltip() : ImRaii.IEndObject.Empty)
			{
				ImGuiStylePtr style = ImGui.GetStyle();
				using (ImRaii.PushStyle((ImGuiStyleVar)13, ((ImGuiStylePtr)(ref style)).ItemSpacing * new Vector2(1f, 1.5f)))
				{
					if (printName)
					{
						PrintName(this);
					}
					bool shouldAppend;
					Utf8StringHandler<TextStringHandlerBuffer> text = new Utf8StringHandler<TextStringHandlerBuffer>(9, 1, out shouldAppend);
					if (shouldAppend && text.AppendLiteral("Item ID: "))
					{
						text.AppendFormatted(Data.ItemId);
					}
					else
						_ = 0;
					ImUtf8.TextFramed(ref text, 4286611584u);
					PrintTime(this);
					PrintWeather(this, weatherIconSize);
					PrintBait(this, territory, iconSize, smallIconSize);
					PrintPredators(this, territory, iconSize);
					PrintPoints(this);
					PrintFolklore(this);
				}
			}
		}
	}

	private class GatherGroupDragDropData
	{
		public TimedGroup Group;

		public TimedGroupNode Node;

		public int NodeIdx;

		public GatherGroupDragDropData(TimedGroup group, TimedGroupNode node, int idx)
		{
			Group = group;
			Node = node;
			NodeIdx = idx;
		}
	}

	private class GatherGroupCache
	{
		public sealed class GatherGroupSelector : ItemSelector<TimedGroup>
		{
			private readonly GatherGroupManager _manager;

			public GatherGroupSelector(GatherGroupManager manager)
				: base(manager.Groups.Values, ItemSelector<TimedGroup>.Flags.ButtonMask | ItemSelector<TimedGroup>.Flags.Filter | ItemSelector<TimedGroup>.Flags.Drop)
			{
				_manager = manager;
			}

			protected override bool Filtered(int idx)
			{
				if (Filter.Length != 0)
				{
					return !Items[idx].Name.Contains(Filter, StringComparison.InvariantCultureIgnoreCase);
				}
				return false;
			}

			protected override bool OnDraw(int idx)
			{
				//IL_0019: Unknown result type (might be due to invalid IL or missing references)
				using (ImRaii.PushId(idx))
				{
					return ImGui.Selectable(ImU8String.op_Implicit(Items[idx].Name), idx == CurrentIdx, (ImGuiSelectableFlags)0, default(Vector2));
				}
			}

			protected override bool OnDelete(int idx)
			{
				if (Items.Count <= idx || idx < 0)
				{
					return false;
				}
				_manager.Groups.RemoveAt(idx);
				_manager.Save();
				return true;
			}

			protected override bool OnAdd(string name)
			{
				return _manager.AddGroup(name, new TimedGroup(name));
			}

			protected override bool OnClipboardImport(string name, string data)
			{
				if (!TimedGroup.Config.FromBase64(data, out var cfg))
				{
					return false;
				}
				TimedGroup.FromConfig(cfg, out TimedGroup group);
				group.Name = name;
				return _manager.AddGroup(name, group);
			}

			protected override bool OnDuplicate(string name, int idx)
			{
				if (Items.Count <= idx || idx < 0)
				{
					return false;
				}
				TimedGroup timedGroup = _manager.Groups.Values[idx].Clone(name);
				return _manager.AddGroup(name, timedGroup);
			}

			protected override void OnDrop(object? data, int idx)
			{
				if (Items.Count <= idx || idx < 0 || !(data is GatherGroupDragDropData gatherGroupDragDropData))
				{
					return;
				}
				TimedGroup timedGroup = Items[idx];
				if (!_plugin.GatherGroupManager.ChangeGroupNode(timedGroup, timedGroup.Nodes.Count, gatherGroupDragDropData.Node.Item, gatherGroupDragDropData.Node.EorzeaStartMinute, gatherGroupDragDropData.Node.EorzeaEndMinute, gatherGroupDragDropData.Node.Annotation, delete: false))
				{
					Logger log = GatherBuddy.Log;
					bool isEnabled;
					Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(42, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder.AppendLiteral("Could not move node from group ");
						builder.AppendFormatted(gatherGroupDragDropData.Group.Name);
						builder.AppendLiteral(" to group ");
						builder.AppendFormatted(timedGroup.Name);
						builder.AppendLiteral(".");
					}
					log.Error(builder);
				}
				else
				{
					_plugin.GatherGroupManager.ChangeGroupNode(gatherGroupDragDropData.Group, gatherGroupDragDropData.NodeIdx, null, null, null, null, delete: true);
					_plugin.GatherGroupManager.Save();
				}
			}
		}

		public static readonly IGatherable[] AllGatherables = (from g in GatherBuddy.GameData.Gatherables.Values.Concat(GatherBuddy.GameData.Fishes.Values.Cast<IGatherable>())
			where g.Locations.Count != 0
			orderby g.Name[GatherBuddy.Language]
			select g).ToArray();

		public readonly ClippedSelectableCombo<IGatherable> GatherableSelector = new ClippedSelectableCombo<IGatherable>("AllGatherables", string.Empty, 250f, AllGatherables, (IGatherable g) => g.Name[GatherBuddy.Language]);

		public readonly GatherGroupSelector Selector;

		public bool NameEdit;

		public bool DescriptionEdit;

		public int AnnotationEditIdx = -1;

		public readonly string DefaultGroupTooltip;

		public int NewItemIdx;

		private bool _itemPerMinuteDirty = true;

		private readonly List<short> _itemPerMinute = new List<short>(24);

		public void SetDirty()
		{
			_itemPerMinuteDirty = true;
		}

		public List<short> UpdateItemPerMinute(TimedGroup group)
		{
			if (!_itemPerMinuteDirty && group.Nodes.Count + 1 == _itemPerMinute.Count)
			{
				return _itemPerMinute;
			}
			_itemPerMinute.Clear();
			_itemPerMinute.AddRange(Enumerable.Repeat((short)0, group.Nodes.Count + 1));
			for (int i = 0; i < 1440; i++)
			{
				TimedGroupNode timedGroupNode = group.CurrentNode((uint)i);
				if (timedGroupNode == null)
				{
					_itemPerMinute[0]++;
					continue;
				}
				int num = group.Nodes.IndexOf(timedGroupNode);
				_itemPerMinute[num + 1]++;
			}
			_itemPerMinuteDirty = false;
			return _itemPerMinute;
		}

		public GatherGroupCache(GatherGroupManager gatherGroupManager)
		{
			Selector = new GatherGroupSelector(gatherGroupManager);
			DefaultGroupTooltip = "Restore the gather groups provided by default if they have been deleted or changed in any way.\nHold Control to apply. Default Groups are:\n\t- " + string.Join("\n\t- ", GroupData.DefaultGroups.Select((TimedGroup.Config g) => g.Name));
		}
	}

	private class GatherWindowDragDropData
	{
		public GatherWindowPreset Preset;

		public IGatherable Item;

		public int ItemIdx;

		public GatherWindowDragDropData(GatherWindowPreset preset, IGatherable item, int idx)
		{
			Preset = preset;
			Item = item;
			ItemIdx = idx;
		}
	}

	private class GatherWindowCache
	{
		public class GatherWindowSelector : ItemSelector<GatherWindowPreset>
		{
			public GatherWindowSelector()
				: base((IList<GatherWindowPreset>)_plugin.GatherWindowManager.Presets, ItemSelector<GatherWindowPreset>.Flags.All)
			{
			}

			protected override bool Filtered(int idx)
			{
				if (Filter.Length != 0)
				{
					return !Items[idx].Name.Contains(Filter, StringComparison.InvariantCultureIgnoreCase);
				}
				return false;
			}

			protected override bool OnDraw(int idx)
			{
				//IL_003f: Unknown result type (might be due to invalid IL or missing references)
				using (ImRaii.PushId(idx))
				{
					using (ImRaii.PushColor((ImGuiCol)0, ColorId.DisabledText.Value(), !Items[idx].Enabled))
					{
						return ImGui.Selectable(ImU8String.op_Implicit(CheckUnnamed(Items[idx].Name)), idx == CurrentIdx, (ImGuiSelectableFlags)0, default(Vector2));
					}
				}
			}

			protected override bool OnDelete(int idx)
			{
				_plugin.GatherWindowManager.DeletePreset(idx);
				return true;
			}

			protected override bool OnAdd(string name)
			{
				_plugin.GatherWindowManager.AddPreset(new GatherWindowPreset
				{
					Name = name
				});
				return true;
			}

			protected override bool OnClipboardImport(string name, string data)
			{
				if (!GatherWindowPreset.Config.FromBase64(data, out var cfg))
				{
					return false;
				}
				GatherWindowPreset.FromConfig(cfg, out GatherWindowPreset ret);
				ret.Name = name;
				_plugin.GatherWindowManager.AddPreset(ret);
				return true;
			}

			protected override bool OnDuplicate(string name, int idx)
			{
				if (Items.Count <= idx || idx < 0)
				{
					return false;
				}
				GatherWindowPreset gatherWindowPreset = _plugin.GatherWindowManager.Presets[idx].Clone();
				gatherWindowPreset.Name = name;
				_plugin.GatherWindowManager.AddPreset(gatherWindowPreset);
				return true;
			}

			protected override void OnDrop(object? data, int idx)
			{
				if (Items.Count > idx && idx >= 0 && data is GatherWindowDragDropData gatherWindowDragDropData)
				{
					GatherWindowPreset preset = _plugin.GatherWindowManager.Presets[idx];
					_plugin.GatherWindowManager.RemoveItem(gatherWindowDragDropData.Preset, gatherWindowDragDropData.ItemIdx);
					_plugin.GatherWindowManager.AddItem(preset, gatherWindowDragDropData.Item);
				}
			}

			protected override bool OnMove(int idx1, int idx2)
			{
				_plugin.GatherWindowManager.MovePreset(idx1, idx2);
				return true;
			}
		}

		public readonly GatherWindowSelector Selector = new GatherWindowSelector();

		public int NewGatherableIdx;

		public bool EditName;

		public bool EditDesc;
	}

	private class HeaderCache : IDisposable
	{
		public readonly Vector4 LastWeatherTint = new Vector4(1f, 0.5f, 0.5f, 1f);

		private uint _currentTerritory;

		public global::GatherBuddy.Structs.Weather LastWeather = global::GatherBuddy.Structs.Weather.Invalid;

		public global::GatherBuddy.Structs.Weather CurrentWeather = global::GatherBuddy.Structs.Weather.Invalid;

		public global::GatherBuddy.Structs.Weather NextWeather = global::GatherBuddy.Structs.Weather.Invalid;

		public ISharedImmediateTexture? LastWeatherIcon;

		public ISharedImmediateTexture? CurrentWeatherIcon;

		public ISharedImmediateTexture? NextWeatherIcon;

		public Vector2 AlarmButtonSize = Vector2.Zero;

		private void NullWeather()
		{
			LastWeatherIcon = null;
			CurrentWeatherIcon = null;
			NextWeatherIcon = null;
			LastWeather = global::GatherBuddy.Structs.Weather.Invalid;
			CurrentWeather = global::GatherBuddy.Structs.Weather.Invalid;
			NextWeather = global::GatherBuddy.Structs.Weather.Invalid;
		}

		private void UpdateWeather()
		{
			//IL_0067: Unknown result type (might be due to invalid IL or missing references)
			//IL_006c: Unknown result type (might be due to invalid IL or missing references)
			//IL_008f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0094: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b7: Unknown result type (might be due to invalid IL or missing references)
			//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
			if (_currentTerritory == 0)
			{
				NullWeather();
				return;
			}
			(LastWeather, CurrentWeather, NextWeather) = GatherBuddy.WeatherManager.FindLastCurrentNextWeather(_currentTerritory);
			if (LastWeather.Id != 0)
			{
				ITextureProvider textureProvider = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val = GameIconLookup.op_Implicit(LastWeather.Icon);
				LastWeatherIcon = textureProvider.GetFromGameIcon(ref val);
				ITextureProvider textureProvider2 = Icons.DefaultStorage.TextureProvider;
				val = GameIconLookup.op_Implicit(CurrentWeather.Icon);
				CurrentWeatherIcon = textureProvider2.GetFromGameIcon(ref val);
				ITextureProvider textureProvider3 = Icons.DefaultStorage.TextureProvider;
				val = GameIconLookup.op_Implicit(NextWeather.Icon);
				NextWeatherIcon = textureProvider3.GetFromGameIcon(ref val);
			}
			else
			{
				NullWeather();
			}
		}

		public HeaderCache()
		{
			GatherBuddy.Time.WeatherChanged += UpdateWeather;
		}

		public void Dispose()
		{
			GatherBuddy.Time.WeatherChanged -= UpdateWeather;
		}

		public void UpdateCurrentTerritory()
		{
			if (_currentTerritory != Dalamud.ClientState.TerritoryType)
			{
				_currentTerritory = Dalamud.ClientState.TerritoryType;
				UpdateWeather();
			}
		}
	}

	private sealed class ItemTable : Table<ExtendedGatherable>, IDisposable
	{
		private class ItemFilterColumn : ColumnFlags<ItemFilter, ExtendedGatherable>
		{
			private ItemFilter[] FlagValues = Array.Empty<ItemFilter>();

			private string[] FlagNames = Array.Empty<string>();

			protected sealed override IReadOnlyList<ItemFilter> Values => FlagValues;

			protected sealed override string[] Names => FlagNames;

			public sealed override ItemFilter FilterValue => GatherBuddy.Config.ShowItems;

			protected void SetFlags(params ItemFilter[] flags)
			{
				FlagValues = flags;
				AllFlags = FlagValues.Aggregate((ItemFilter f, ItemFilter g) => f | g);
			}

			protected void SetFlagsAndNames(params ItemFilter[] flags)
			{
				SetFlags(flags);
				SetNames(flags.Select((ItemFilter f) => f.ToString()).ToArray());
			}

			protected void SetNames(params string[] names)
			{
				FlagNames = names;
			}

			protected sealed override void SetValue(ItemFilter f, bool v)
			{
				ItemFilter itemFilter = (v ? (FilterValue | f) : (FilterValue & ~f));
				if (itemFilter != FilterValue)
				{
					GatherBuddy.Config.ShowItems = itemFilter;
					GatherBuddy.Config.Save();
				}
			}
		}

		private sealed class NameColumn : ColumnString<ExtendedGatherable>
		{
			public override float Width => _nameColumnWidth * ImGuiHelpers.GlobalScale;

			public NameColumn()
			{
				//IL_0008: Unknown result type (might be due to invalid IL or missing references)
				//IL_000f: Unknown result type (might be due to invalid IL or missing references)
				//IL_0010: Unknown result type (might be due to invalid IL or missing references)
				Flags = (ImGuiTableColumnFlags)(Flags | 0x60);
			}

			public override string ToName(ExtendedGatherable item)
			{
				//IL_000e: Unknown result type (might be due to invalid IL or missing references)
				return item.Data.Name[GatherBuddy.Language];
			}

			public override void DrawColumn(ExtendedGatherable item, int _)
			{
				//IL_003b: Unknown result type (might be due to invalid IL or missing references)
				//IL_0045: Unknown result type (might be due to invalid IL or missing references)
				using (ImRaii.PushStyle((ImGuiStyleVar)13, ItemSpacing / 2f))
				{
					ImGuiUtil.HoverIcon(item.Icon, LineIconSize);
					ImGui.SameLine();
					bool num = ImGui.Selectable(ImU8String.op_Implicit(item.Data.Name[GatherBuddy.Language]), false, (ImGuiSelectableFlags)0, default(Vector2));
					_plugin.Interface.CreateContextMenu(item.Data);
					if (num)
					{
						_plugin.Executor.GatherItem(item.Data);
					}
				}
			}
		}

		private sealed class NextUptimeColumn : ItemFilterColumn
		{
			public override float Width => _nextUptimeColumnWidth * ImGuiHelpers.GlobalScale;

			public NextUptimeColumn()
			{
				//IL_0008: Unknown result type (might be due to invalid IL or missing references)
				//IL_000e: Unknown result type (might be due to invalid IL or missing references)
				//IL_000f: Unknown result type (might be due to invalid IL or missing references)
				Flags = (ImGuiTableColumnFlags)(Flags | 2);
				SetFlags(ItemFilter.Available, ItemFilter.Unavailable);
				SetNames("Currently Available", "Currently Unavailable");
			}

			public override void DrawColumn(ExtendedGatherable item, int _)
			{
				DrawTimeInterval(item.Uptime.Item2);
			}

			public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
			{
				return lhs.Uptime.Item2.Compare(rhs.Uptime.Item2);
			}

			public override bool FilterFunc(ExtendedGatherable item)
			{
				TimeInterval item2 = item.Uptime.Item2;
				return FilterValue.HasFlag(item2.InRange(GatherBuddy.Time.ServerTime) ? ItemFilter.Available : ItemFilter.Unavailable);
			}
		}

		private sealed class AetheryteColumn : ColumnString<ExtendedGatherable>
		{
			public override float Width => _closestAetheryteColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ExtendedGatherable item)
			{
				return item.Uptime.Item1.ClosestAetheryte?.Name ?? "None";
			}

			public override void DrawColumn(ExtendedGatherable item, int _)
			{
				//IL_002a: Unknown result type (might be due to invalid IL or missing references)
				//IL_0019: Unknown result type (might be due to invalid IL or missing references)
				Aetheryte closestAetheryte = item.Uptime.Item1.ClosestAetheryte;
				if (closestAetheryte == null)
				{
					ImGui.Text(ImU8String.op_Implicit("None"));
					return;
				}
				if (ImGui.Selectable(ImU8String.op_Implicit(closestAetheryte.Name), false, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					Executor.TeleportToAetheryte(closestAetheryte);
				}
				HoverTooltip(item.Aetherytes);
			}

			public override bool FilterFunc(ExtendedGatherable item)
			{
				string aetherytes = item.Aetherytes;
				if (FilterValue.Length == 0)
				{
					return true;
				}
				return FilterRegex?.IsMatch(aetherytes) ?? aetherytes.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
			}
		}

		private sealed class LevelColumn : ColumnString<ExtendedGatherable>
		{
			public override float Width => _levelColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ExtendedGatherable item)
			{
				return item.Level;
			}

			public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
			{
				int num = lhs.Data.Level - rhs.Data.Level;
				if (num != 0)
				{
					return num;
				}
				return lhs.Data.Stars - rhs.Data.Stars;
			}
		}

		private sealed class JobColumn : ItemFilterColumn
		{
			public override float Width => _jobColumnWidth * ImGuiHelpers.GlobalScale;

			public JobColumn()
			{
				SetFlagsAndNames(ItemFilter.Mining, ItemFilter.Quarrying, ItemFilter.Logging, ItemFilter.Harvesting);
			}

			public override void DrawColumn(ExtendedGatherable item, int _)
			{
				//IL_0019: Unknown result type (might be due to invalid IL or missing references)
				ImGui.Text(ImU8String.op_Implicit(item.Data.GatheringType.ToString()));
			}

			public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
			{
				return lhs.Data.GatheringType.CompareTo(rhs.Data.GatheringType);
			}

			public override bool FilterFunc(ExtendedGatherable item)
			{
				return item.Data.GatheringType switch
				{
					GatheringType.Mining => FilterValue.HasFlag(ItemFilter.Mining), 
					GatheringType.Quarrying => FilterValue.HasFlag(ItemFilter.Quarrying), 
					GatheringType.Logging => FilterValue.HasFlag(ItemFilter.Logging), 
					GatheringType.Harvesting => FilterValue.HasFlag(ItemFilter.Harvesting), 
					GatheringType.Botanist => (FilterValue & (ItemFilter.Logging | ItemFilter.Harvesting)) != 0, 
					GatheringType.Miner => (FilterValue & (ItemFilter.Mining | ItemFilter.Quarrying)) != 0, 
					GatheringType.Multiple => (FilterValue & AllFlags) != 0, 
					_ => false, 
				};
			}
		}

		private sealed class TypeColumn : ItemFilterColumn
		{
			public override float Width => _typeColumnWidth * ImGuiHelpers.GlobalScale;

			public TypeColumn()
			{
				SetFlagsAndNames(ItemFilter.Regular, ItemFilter.Unspoiled, ItemFilter.Ephemeral, ItemFilter.Legendary, ItemFilter.Clouded);
			}

			public override void DrawColumn(ExtendedGatherable item, int _)
			{
				//IL_0019: Unknown result type (might be due to invalid IL or missing references)
				ImGui.Text(ImU8String.op_Implicit(item.Data.NodeType.ToString()));
			}

			public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
			{
				return lhs.Data.NodeType.CompareTo(rhs.Data.NodeType);
			}

			public override bool FilterFunc(ExtendedGatherable item)
			{
				return item.Data.NodeType switch
				{
					NodeType.Regular => FilterValue.HasFlag(ItemFilter.Regular), 
					NodeType.Unspoiled => FilterValue.HasFlag(ItemFilter.Unspoiled), 
					NodeType.Ephemeral => FilterValue.HasFlag(ItemFilter.Ephemeral), 
					NodeType.Legendary => FilterValue.HasFlag(ItemFilter.Legendary), 
					NodeType.Clouded => FilterValue.HasFlag(ItemFilter.Clouded), 
					_ => false, 
				};
			}
		}

		private sealed class ExpansionColumn : ItemFilterColumn
		{
			public override float Width => _expansionColumnWidth * ImGuiHelpers.GlobalScale;

			public ExpansionColumn()
			{
				SetFlags(ItemFilter.ARealmReborn, ItemFilter.Heavensward, ItemFilter.Stormblood, ItemFilter.Shadowbringers, ItemFilter.Endwalker, ItemFilter.Dawntrail);
				SetNames("A Realm Reborn", "Heavensward", "Stormblood", "Shadowbringers", "Endwalker", "Dawntrail");
			}

			public override void DrawColumn(ExtendedGatherable item, int _)
			{
				//IL_0006: Unknown result type (might be due to invalid IL or missing references)
				ImGui.Text(ImU8String.op_Implicit(item.Expansion));
			}

			public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
			{
				return lhs.Data.ExpansionIdx.CompareTo(rhs.Data.ExpansionIdx);
			}

			public override bool FilterFunc(ExtendedGatherable item)
			{
				return item.Data.ExpansionIdx switch
				{
					0u => FilterValue.HasFlag(ItemFilter.ARealmReborn), 
					1u => FilterValue.HasFlag(ItemFilter.Heavensward), 
					2u => FilterValue.HasFlag(ItemFilter.Stormblood), 
					3u => FilterValue.HasFlag(ItemFilter.Shadowbringers), 
					4u => FilterValue.HasFlag(ItemFilter.Endwalker), 
					5u => FilterValue.HasFlag(ItemFilter.Dawntrail), 
					_ => false, 
				};
			}
		}

		private sealed class FolkloreColumn : ColumnString<ExtendedGatherable>
		{
			public override float Width => _folkloreColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ExtendedGatherable item)
			{
				return item.Folklore;
			}
		}

		private sealed class UptimesColumn : ColumnString<ExtendedGatherable>
		{
			public override float Width => _uptimeColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ExtendedGatherable item)
			{
				return item.Uptimes;
			}
		}

		private sealed class BestNodeColumn : ColumnString<ExtendedGatherable>
		{
			public override float Width => _bestNodeColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ExtendedGatherable item)
			{
				return item.Uptime.Item1.Name;
			}

			public override void DrawColumn(ExtendedGatherable item, int _)
			{
				//IL_0007: Unknown result type (might be due to invalid IL or missing references)
				if (ImGui.Selectable(ImU8String.op_Implicit(ToName(item)), false, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					_plugin.Executor.GatherLocation(item.Uptime.Item1);
				}
				HoverTooltip(item.NodeNames);
			}

			public override bool FilterFunc(ExtendedGatherable item)
			{
				string nodeNames = item.NodeNames;
				if (FilterValue.Length == 0)
				{
					return true;
				}
				return FilterRegex?.IsMatch(nodeNames) ?? nodeNames.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
			}
		}

		private sealed class BestZoneColumn : ColumnString<ExtendedGatherable>
		{
			public override float Width => _bestZoneColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ExtendedGatherable item)
			{
				return item.Uptime.Item1.Territory.Name;
			}

			public override void DrawColumn(ExtendedGatherable item, int _)
			{
				//IL_0007: Unknown result type (might be due to invalid IL or missing references)
				if (ImGui.Selectable(ImU8String.op_Implicit(ToName(item)), false, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					Executor.TeleportToTerritory(item.Uptime.Item1.Territory);
				}
				HoverTooltip(item.Territories);
			}

			public override bool FilterFunc(ExtendedGatherable item)
			{
				string territories = item.Territories;
				if (FilterValue.Length == 0)
				{
					return true;
				}
				return FilterRegex?.IsMatch(territories) ?? territories.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
			}
		}

		private sealed class ItemIdColumn : Column<ExtendedGatherable>
		{
			public override float Width => _itemIdColumnWidth;

			public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
			{
				return lhs.Data.ItemId.CompareTo(rhs.Data.ItemId);
			}

			public override void DrawColumn(ExtendedGatherable item, int _)
			{
				ImGuiUtil.RightAlign($"{item.Data.ItemId}");
			}
		}

		private sealed class GatheringIdColumn : Column<ExtendedGatherable>
		{
			public override float Width => _gatheringIdColumnWidth;

			public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
			{
				return lhs.Data.GatheringId.CompareTo(rhs.Data.GatheringId);
			}

			public override void DrawColumn(ExtendedGatherable item, int _)
			{
				ImGuiUtil.RightAlign($"{item.Data.GatheringId}");
			}
		}

		private static float _nameColumnWidth;

		private static float _nextUptimeColumnWidth;

		private static float _closestAetheryteColumnWidth;

		private static float _levelColumnWidth;

		private static float _jobColumnWidth;

		private static float _typeColumnWidth;

		private static float _expansionColumnWidth;

		private static float _folkloreColumnWidth;

		private static float _uptimeColumnWidth;

		private static float _bestNodeColumnWidth;

		private static float _bestZoneColumnWidth;

		private static float _itemIdColumnWidth;

		private static float _gatheringIdColumnWidth;

		private static float _globalScale;

		private static readonly NameColumn _nameColumn = new NameColumn
		{
			Label = "Item Name..."
		};

		private static readonly NextUptimeColumn _nextUptimeColumn = new NextUptimeColumn
		{
			Label = "Next Uptime"
		};

		private static readonly AetheryteColumn _aetheryteColumn = new AetheryteColumn
		{
			Label = "Aetheryte"
		};

		private static readonly LevelColumn _levelColumn = new LevelColumn
		{
			Label = "Lvl..."
		};

		private static readonly JobColumn _jobColumn = new JobColumn
		{
			Label = "Gathering"
		};

		private static readonly TypeColumn _typeColumn = new TypeColumn
		{
			Label = "Node Type"
		};

		private static readonly ExpansionColumn _expansionColumn = new ExpansionColumn
		{
			Label = "Exp."
		};

		private static readonly FolkloreColumn _folkloreColumn = new FolkloreColumn
		{
			Label = "Folklore"
		};

		private static readonly UptimesColumn _uptimesColumn = new UptimesColumn
		{
			Label = "Uptimes"
		};

		private static readonly BestNodeColumn _bestNodeColumn = new BestNodeColumn
		{
			Label = "Best Node"
		};

		private static readonly BestZoneColumn _bestZoneColumn = new BestZoneColumn
		{
			Label = "Best Zone"
		};

		private static readonly ItemIdColumn _itemIdColumn = new ItemIdColumn
		{
			Label = "Item Id"
		};

		private static readonly GatheringIdColumn _gatheringIdColumn = new GatheringIdColumn
		{
			Label = "G. Id"
		};

		protected override void PreDraw()
		{
			if (ImGuiHelpers.GlobalScale != _globalScale)
			{
				_globalScale = ImGuiHelpers.GlobalScale;
				_nameColumnWidth = (Items.Max((ExtendedGatherable i) => TextWidth(i.Data.Name[GatherBuddy.Language])) + ItemSpacing.X + LineIconSize.X) / Scale;
				_nextUptimeColumnWidth = System.Math.Max(TextWidth("99:99 Minutes") / Scale, TextWidth(_nextUptimeColumn.Label) / Scale + 10f);
				_closestAetheryteColumnWidth = GatherBuddy.GameData.Aetherytes.Values.Max((Aetheryte a) => TextWidth(a.Name)) / Scale;
				_levelColumnWidth = System.Math.Max(TextWidth("99*****") / Scale, TextWidth(_levelColumn.Label) / Scale + 10f);
				_jobColumnWidth = System.Math.Max(TextWidth(_jobColumn.Label) / Scale + 10f, (from s in Enum.GetNames<GatheringType>()
					where s != "Spearfishing"
					select s).Max((Func<string, float>)TextWidth) / Scale);
				_typeColumnWidth = System.Math.Max(TextWidth(_typeColumn.Label) / Scale + 10f, ((IEnumerable<string>)Enum.GetNames<NodeType>()).Max((Func<string, float>)TextWidth) / Scale);
				_expansionColumnWidth = TextWidth(_expansionColumn.Label) / Scale + 10f;
				_folkloreColumnWidth = Items.Max((ExtendedGatherable i) => TextWidth(i.Folklore)) / Scale;
				_uptimeColumnWidth = Items.Max((ExtendedGatherable i) => TextWidth(i.Uptimes)) / Scale;
				_bestNodeColumnWidth = GatherBuddy.GameData.GatheringNodes.Values.Max((GatheringNode a) => TextWidth(a.Name)) / Scale;
				_bestZoneColumnWidth = GatherBuddy.GameData.Territories.Values.Max((Territory a) => TextWidth(a.Name)) / Scale;
				_itemIdColumnWidth = System.Math.Max(TextWidth("999999") / Scale, TextWidth(_itemIdColumn.Label) / Scale + 10f);
				_gatheringIdColumnWidth = System.Math.Max(TextWidth("99999") / Scale, TextWidth(_gatheringIdColumn.Label) / Scale + 10f);
			}
		}

		public ItemTable()
			: base("ItemTable", (IReadOnlyCollection<ExtendedGatherable>)(from g in GatherBuddy.GameData.Gatherables.Values
				where g.GatheringType != GatheringType.Unknown
				select new ExtendedGatherable(g)).ToList(), new Column<ExtendedGatherable>[13]
			{
				_nameColumn, _nextUptimeColumn, _aetheryteColumn, _levelColumn, _jobColumn, _typeColumn, _expansionColumn, _folkloreColumn, _uptimesColumn, _bestNodeColumn,
				_bestZoneColumn, _itemIdColumn, _gatheringIdColumn
			})
		{
			//IL_00f9: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ff: Unknown result type (might be due to invalid IL or missing references)
			//IL_0100: Unknown result type (might be due to invalid IL or missing references)
			base.Sortable = true;
			GatherBuddy.UptimeManager.UptimeChange += OnUptimeChange;
			Flags = (ImGuiTableFlags)(Flags | 7);
		}

		public void Dispose()
		{
			GatherBuddy.UptimeManager.UptimeChange -= OnUptimeChange;
		}

		private void OnUptimeChange(IGatherable item)
		{
			if (item.Type == ObjectType.Gatherable)
			{
				FilterDirty = true;
			}
		}
	}

	public class ExtendedGatherable
	{
		public Gatherable Data;

		public ISharedImmediateTexture Icon;

		public string Territories;

		public string Uptimes;

		public string Folklore;

		public string Level;

		public string NodeNames;

		public string Expansion;

		public string Aetherytes;

		public (ILocation, TimeInterval) Uptime => GatherBuddy.UptimeManager.BestLocation(Data);

		public ExtendedGatherable(Gatherable data)
		{
			//IL_0019: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0031: Unknown result type (might be due to invalid IL or missing references)
			//IL_0036: Unknown result type (might be due to invalid IL or missing references)
			Data = data;
			ITextureProvider textureProvider = Icons.DefaultStorage.TextureProvider;
			Item itemData = data.ItemData;
			GameIconLookup val = new GameIconLookup((uint)((Item)(ref itemData)).Icon, false, true, (ClientLanguage?)null);
			Icon = textureProvider.GetFromGameIcon(ref val);
			Territories = string.Join("\n", data.NodeList.Select((GatheringNode n) => n.Territory.Name).Distinct());
			if (!Territories.Contains('\n'))
			{
				Territories = "\0" + Territories;
			}
			Folklore = ((data.NodeList.Count == 0 || data.NodeList.Any((GatheringNode n) => n.Folklore.Length == 0)) ? string.Empty : data.NodeList.First().Folklore);
			Uptimes = data.NodeType switch
			{
				NodeType.Regular => "Always", 
				NodeType.Unknown => "Unknown", 
				_ => data.NodeList.Select((GatheringNode n) => n.Times).Aggregate(BitfieldUptime.Combine).PrintHours(simple: true), 
			};
			Level = Data.LevelString();
			NodeNames = string.Join("\n", data.NodeList.Select((GatheringNode n) => n.Name).Distinct());
			if (!NodeNames.Contains('\n'))
			{
				NodeNames = "\0" + NodeNames;
			}
			Expansion = data.ExpansionIdx switch
			{
				0u => "ARR", 
				1u => "HW", 
				2u => "SB", 
				3u => "ShB", 
				4u => "EW", 
				5u => "DT", 
				_ => "Unk", 
			};
			Aetherytes = string.Join("\n", (from n in data.NodeList
				where n.ClosestAetheryte != null
				select n.ClosestAetheryte.Name).Distinct());
			if (!Aetherytes.Contains('\n'))
			{
				Aetherytes = "\0" + Aetherytes;
			}
		}
	}

	private sealed class LocationTable : Table<ILocation>
	{
		private sealed class NameColumn : ColumnString<ILocation>
		{
			public override float Width => _nameColumnWidth * ImGuiHelpers.GlobalScale;

			public NameColumn()
			{
				//IL_0008: Unknown result type (might be due to invalid IL or missing references)
				//IL_000f: Unknown result type (might be due to invalid IL or missing references)
				//IL_0010: Unknown result type (might be due to invalid IL or missing references)
				Flags = (ImGuiTableColumnFlags)(Flags | 0x60);
			}

			public override string ToName(ILocation location)
			{
				return location.Name;
			}

			public override void DrawColumn(ILocation item, int _)
			{
				ImGui.AlignTextToFramePadding();
				base.DrawColumn(item, _);
			}
		}

		private sealed class TypeColumn : ColumnFlags<JobFlags, ILocation>
		{
			public override JobFlags FilterValue => GatherBuddy.Config.LocationFilter;

			public override float Width => _typeColumnWidth * ImGuiHelpers.GlobalScale;

			public TypeColumn()
			{
				AllFlags = Enum.GetValues<JobFlags>().Aggregate((JobFlags a, JobFlags b) => a | b);
			}

			protected override void SetValue(JobFlags value, bool enable)
			{
				JobFlags jobFlags = (enable ? (GatherBuddy.Config.LocationFilter | value) : (GatherBuddy.Config.LocationFilter & ~value));
				if (jobFlags != GatherBuddy.Config.LocationFilter)
				{
					GatherBuddy.Config.LocationFilter = jobFlags;
					GatherBuddy.Config.Save();
				}
			}

			public override void DrawColumn(ILocation location, int _)
			{
				//IL_0019: Unknown result type (might be due to invalid IL or missing references)
				ImGui.AlignTextToFramePadding();
				ImGui.Text(ImU8String.op_Implicit(location.GatheringType.ToString()));
			}

			public override int Compare(ILocation a, ILocation b)
			{
				return a.GatheringType.CompareTo(b.GatheringType);
			}

			public override bool FilterFunc(ILocation location)
			{
				return location.GatheringType switch
				{
					GatheringType.Mining => FilterValue.HasFlag(JobFlags.Mining), 
					GatheringType.Quarrying => FilterValue.HasFlag(JobFlags.Quarrying), 
					GatheringType.Logging => FilterValue.HasFlag(JobFlags.Logging), 
					GatheringType.Harvesting => FilterValue.HasFlag(JobFlags.Harvesting), 
					GatheringType.Spearfishing => FilterValue.HasFlag(JobFlags.Spearfishing), 
					GatheringType.Fisher => FilterValue.HasFlag(JobFlags.Fishing), 
					_ => false, 
				};
			}
		}

		private sealed class TerritoryColumn : ColumnString<ILocation>
		{
			public override float Width => _territoryColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ILocation location)
			{
				return location.Territory.Name;
			}

			public override void DrawColumn(ILocation item, int _)
			{
				ImGui.AlignTextToFramePadding();
				base.DrawColumn(item, _);
			}
		}

		private sealed class LevelColumn : ColumnNumber<ILocation>
		{
			public override float Width => _levelColumnWidth * ImGuiHelpers.GlobalScale;

			public LevelColumn()
				: base(ColumnNumber<ILocation>.ComparisonMethod.LessEqual)
			{
			}

			public override int ToValue(ILocation item)
			{
				return (item as GatheringNode)?.Level ?? 1;
			}

			public override void DrawColumn(ILocation item, int _)
			{
				ImGui.AlignTextToFramePadding();
				base.DrawColumn(item, _);
			}
		}

		private sealed class ItemColumn : ColumnString<ILocation>
		{
			public override float Width => 0f;

			public ItemColumn()
			{
				//IL_0008: Unknown result type (might be due to invalid IL or missing references)
				//IL_000e: Unknown result type (might be due to invalid IL or missing references)
				//IL_000f: Unknown result type (might be due to invalid IL or missing references)
				Flags = (ImGuiTableColumnFlags)(Flags | 4);
			}

			public override string ToName(ILocation location)
			{
				return string.Join(", ", location.Gatherables.Select((IGatherable g) => g.Name[GatherBuddy.Language]));
			}

			public override void DrawColumn(ILocation item, int _)
			{
				ImGui.AlignTextToFramePadding();
				base.DrawColumn(item, _);
			}
		}

		private sealed class AetheryteColumn : ColumnString<ILocation>
		{
			private readonly List<Aetheryte> _aetherytes;

			private readonly ClippedSelectableCombo<Aetheryte> _aetheryteCombo;

			public override float Width => _aetheryteColumnWidth * ImGuiHelpers.GlobalScale;

			public AetheryteColumn()
			{
				_aetherytes = GatherBuddy.GameData.Aetherytes.Values.ToList();
				_aetheryteCombo = new ClippedSelectableCombo<Aetheryte>("##aetheryte", string.Empty, 200f, _aetherytes, (Aetheryte a) => a.Name);
			}

			public override string ToName(ILocation location)
			{
				return location.ClosestAetheryte?.Name ?? "None";
			}

			public override void DrawColumn(ILocation location, int _)
			{
				bool flag = location.DefaultAetheryte != location.ClosestAetheryte;
				using (ImRaii.PushColor((ImGuiCol)7, ColorId.ChangedLocationBg.Value(), flag))
				{
					string currentName = location.ClosestAetheryte?.Name ?? "None";
					if (_aetheryteCombo.Draw(currentName, out var newIdx, (ImGuiComboFlags)0))
					{
						_plugin.LocationManager.SetAetheryte(location, _aetherytes[newIdx]);
					}
					if (flag)
					{
						bool isEnabled;
						HoverTooltipStringHandler tooltip = new HoverTooltipStringHandler(34, 1, out isEnabled);
						if (isEnabled)
						{
							tooltip.AppendLiteral("Right-click to restore default. (");
							tooltip.AppendFormatted(location.DefaultAetheryte?.Name ?? "None");
							tooltip.AppendLiteral(")");
						}
						ImGuiUtil.HoverTooltip(tooltip);
						if (ImGui.IsItemClicked((ImGuiMouseButton)1))
						{
							_plugin.LocationManager.SetAetheryte(location, location.DefaultAetheryte);
						}
					}
				}
			}
		}

		private sealed class XCoordColumn : ColumnString<ILocation>
		{
			public override float Width => _coordColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ILocation location)
			{
				return ((float)location.IntegralXCoord / 100f).ToString("0.00", CultureInfo.InvariantCulture);
			}

			public override void DrawColumn(ILocation location, int _)
			{
				//IL_003d: Unknown result type (might be due to invalid IL or missing references)
				//IL_0058: Unknown result type (might be due to invalid IL or missing references)
				bool flag = location.DefaultXCoord != location.IntegralXCoord;
				using (ImRaii.PushColor((ImGuiCol)7, ColorId.ChangedLocationBg.Value(), flag))
				{
					float num = (float)location.IntegralXCoord / 100f;
					ImGui.SetNextItemWidth(-1f);
					if (ImGui.DragFloat(ImU8String.op_Implicit("##x"), ref num, 0.05f, 1f, 42f, ImU8String.op_Implicit("%.2f"), (ImGuiSliderFlags)16))
					{
						_plugin.LocationManager.SetXCoord(location, (int)(num * 100f + 0.5f));
					}
					if (flag)
					{
						bool isEnabled;
						HoverTooltipStringHandler tooltip = new HoverTooltipStringHandler(34, 1, out isEnabled);
						if (isEnabled)
						{
							tooltip.AppendLiteral("Right-click to restore default. (");
							tooltip.AppendFormatted((float)location.DefaultXCoord / 100f, "0.00");
							tooltip.AppendLiteral(")");
						}
						ImGuiUtil.HoverTooltip(tooltip);
						if (ImGui.IsItemClicked((ImGuiMouseButton)1))
						{
							_plugin.LocationManager.SetXCoord(location, location.DefaultXCoord);
						}
					}
				}
			}

			public override int Compare(ILocation a, ILocation b)
			{
				return a.IntegralXCoord.CompareTo(b.IntegralXCoord);
			}
		}

		private sealed class YCoordColumn : ColumnString<ILocation>
		{
			public override float Width => _coordColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ILocation location)
			{
				return location.IntegralYCoord.ToString("0.00", CultureInfo.InvariantCulture);
			}

			public override void DrawColumn(ILocation location, int _)
			{
				//IL_003d: Unknown result type (might be due to invalid IL or missing references)
				//IL_0058: Unknown result type (might be due to invalid IL or missing references)
				bool flag = location.DefaultYCoord != location.IntegralYCoord;
				using (ImRaii.PushColor((ImGuiCol)7, ColorId.ChangedLocationBg.Value(), flag))
				{
					float num = (float)location.IntegralYCoord / 100f;
					ImGui.SetNextItemWidth(-1f);
					if (ImGui.DragFloat(ImU8String.op_Implicit("##y"), ref num, 0.05f, 1f, 42f, ImU8String.op_Implicit("%.2f"), (ImGuiSliderFlags)16))
					{
						_plugin.LocationManager.SetYCoord(location, (int)(num * 100f + 0.5f));
					}
					if (flag)
					{
						bool isEnabled;
						HoverTooltipStringHandler tooltip = new HoverTooltipStringHandler(34, 1, out isEnabled);
						if (isEnabled)
						{
							tooltip.AppendLiteral("Right-click to restore default. (");
							tooltip.AppendFormatted((float)location.DefaultYCoord / 100f, "0.00");
							tooltip.AppendLiteral(")");
						}
						ImGuiUtil.HoverTooltip(tooltip);
						if (ImGui.IsItemClicked((ImGuiMouseButton)1))
						{
							_plugin.LocationManager.SetYCoord(location, location.DefaultYCoord);
						}
					}
				}
			}

			public override int Compare(ILocation a, ILocation b)
			{
				return a.IntegralYCoord.CompareTo(b.IntegralYCoord);
			}
		}

		private sealed class RadiusColumn : ColumnString<ILocation>
		{
			public override float Width => _radiusColumnWidth * ImGuiHelpers.GlobalScale;

			public override string ToName(ILocation location)
			{
				return location.Radius.ToString();
			}

			public override void DrawColumn(ILocation location, int _)
			{
				//IL_0036: Unknown result type (might be due to invalid IL or missing references)
				//IL_004a: Unknown result type (might be due to invalid IL or missing references)
				//IL_0050: Unknown result type (might be due to invalid IL or missing references)
				bool flag = location.DefaultRadius != location.Radius;
				using (ImRaii.PushColor((ImGuiCol)7, ColorId.ChangedLocationBg.Value(), flag))
				{
					ImGui.SetNextItemWidth(-1f);
					int radius = location.Radius;
					if (ImGui.DragInt(ImU8String.op_Implicit("##radius"), ref radius, 0.1f, 0, 400, default(ImU8String), (ImGuiSliderFlags)0))
					{
						_plugin.LocationManager.SetRadius(location, System.Math.Clamp((ushort)radius, (ushort)0, (ushort)400));
					}
					if (flag)
					{
						bool isEnabled;
						HoverTooltipStringHandler tooltip = new HoverTooltipStringHandler(34, 1, out isEnabled);
						if (isEnabled)
						{
							tooltip.AppendLiteral("Right-click to restore default. (");
							tooltip.AppendFormatted(location.DefaultRadius);
							tooltip.AppendLiteral(")");
						}
						ImGuiUtil.HoverTooltip(tooltip);
						if (ImGui.IsItemClicked((ImGuiMouseButton)1))
						{
							_plugin.LocationManager.SetRadius(location, location.DefaultRadius);
						}
					}
				}
			}

			public override int Compare(ILocation a, ILocation b)
			{
				return a.Radius.CompareTo(b.Radius);
			}
		}

		[Flags]
		private enum MarkerFlags : byte
		{
			None = 1,
			Any = 2
		}

		private sealed class MarkerColumn : ColumnFlags<MarkerFlags, ILocation>
		{
			private MarkerFlags _filter = MarkerFlags.None | MarkerFlags.Any;

			public override MarkerFlags FilterValue => _filter;

			public override float Width
			{
				get
				{
					//IL_000b: Unknown result type (might be due to invalid IL or missing references)
					//IL_0010: Unknown result type (might be due to invalid IL or missing references)
					float num = ImGui.GetFrameHeight() * 2f;
					ImGuiStylePtr style = ImGui.GetStyle();
					return num + ((ImGuiStylePtr)(ref style)).ItemSpacing.X + 10f;
				}
			}

			public override int Compare(ILocation lhs, ILocation rhs)
			{
				if (lhs.Markers.CountSet != rhs.Markers.CountSet)
				{
					return lhs.Markers.CountSet - rhs.Markers.CountSet;
				}
				int num = lhs.Territory.Id.CompareTo(rhs.Territory.Id);
				if (num != 0)
				{
					return num;
				}
				foreach (var item3 in lhs.Markers.Zip(rhs.Markers))
				{
					Vector3 item = item3.First;
					Vector3 item2 = item3.Second;
					num = item.X.CompareTo(item2.X);
					if (num != 0)
					{
						return num;
					}
					num = item.Y.CompareTo(item2.Y);
					if (num != 0)
					{
						return num;
					}
					num = item.Z.CompareTo(item2.Z);
					if (num != 0)
					{
						return num;
					}
				}
				return 0;
			}

			protected override void SetValue(MarkerFlags value, bool enable)
			{
				_filter = (enable ? (_filter | value) : ((MarkerFlags)((uint)_filter & (uint)(byte)(~(int)value))));
			}

			public override bool FilterFunc(ILocation item)
			{
				return FilterValue.HasFlag((item.Markers.CountSet == 0) ? MarkerFlags.None : MarkerFlags.Any);
			}

			public override void DrawColumn(ILocation location, int id)
			{
				using (ImRaii.PushId(id))
				{
					WaymarkSet markers = GatherBuddy.WaymarkManager.GetWaymarks();
					int countSet = markers.CountSet;
					int countSet2 = location.Markers.CountSet;
					bool flag = Dalamud.ClientState.TerritoryType != location.Territory.Id;
					string text = (flag ? "Not in the correct zone for this location." : ((countSet == 0) ? "No markers set that could be stored for this location." : ("Store the currently placed markers for this location:\n\n" + string.Join("\n", markers.Select((Vector3 m) => (!float.IsNaN(m.X)) ? $"{m.X:F2} - {m.Y:F2} - {m.Z:F2}" : " - ")))));
					if (countSet2 > 0)
					{
						text = text + "\n\nMarkers stored for this location:\n\n" + string.Join("\n", location.Markers.Select((Vector3 m) => (!float.IsNaN(m.X)) ? $"{m.X:F2} - {m.Y:F2} - {m.Z:F2}" : " - "));
					}
					if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)62073), new Vector2(ImGui.GetFrameHeight()), text, countSet == 0 || flag, icon: true))
					{
						_plugin.LocationManager.SetMarkers(location, in markers);
					}
					ImGui.SameLine();
					text = ((countSet2 == 0) ? "No markers stored for this location." : ("Remove the stored markers for this location:\n\n" + string.Join("\n", location.Markers.Select((Vector3 m) => (!float.IsNaN(m.X)) ? $"{m.X:F2} - {m.Y:F2} - {m.Z:F2}" : " - "))));
					if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61944), new Vector2(ImGui.GetFrameHeight()), text, countSet2 == 0, icon: true))
					{
						_plugin.LocationManager.SetMarkers(location, in WaymarkSet.None);
					}
				}
			}
		}

		private static float _nameColumnWidth;

		private static float _territoryColumnWidth;

		private static float _aetheryteColumnWidth;

		private static float _coordColumnWidth;

		private static float _radiusColumnWidth;

		private static float _typeColumnWidth;

		private static float _levelColumnWidth;

		private static readonly NameColumn _nameColumn = new NameColumn
		{
			Label = "Name"
		};

		private static readonly TypeColumn _typeColumn = new TypeColumn
		{
			Label = "Type"
		};

		private static readonly TerritoryColumn _territoryColumn = new TerritoryColumn
		{
			Label = "Territory"
		};

		private static readonly LevelColumn _levelColumn = new LevelColumn
		{
			Label = "Level"
		};

		private static readonly AetheryteColumn _aetheryteColumn = new AetheryteColumn
		{
			Label = "Aetheryte"
		};

		private static readonly XCoordColumn _xCoordColumn = new XCoordColumn
		{
			Label = "X-Coord"
		};

		private static readonly YCoordColumn _yCoordColumn = new YCoordColumn
		{
			Label = "Y-Coord"
		};

		private static readonly RadiusColumn _radiusColumn = new RadiusColumn
		{
			Label = "Radius"
		};

		private static readonly MarkerColumn _markerColumn = new MarkerColumn
		{
			Label = "Markers"
		};

		private static readonly ItemColumn _itemColumn = new ItemColumn
		{
			Label = "Items"
		};

		protected override void PreDraw()
		{
			if (_nameColumnWidth == 0f)
			{
				_nameColumnWidth = _plugin.LocationManager.AllLocations.Max((ILocation l) => TextWidth(l.Name)) / ImGuiHelpers.GlobalScale;
				_territoryColumnWidth = _plugin.LocationManager.AllLocations.Max((ILocation l) => TextWidth(l.Territory.Name)) / ImGuiHelpers.GlobalScale;
				_aetheryteColumnWidth = GatherBuddy.GameData.Aetherytes.Values.Max((Aetheryte a) => TextWidth(a.Name)) / ImGuiHelpers.GlobalScale;
				_coordColumnWidth = TextWidth("X-Coord") / ImGuiHelpers.GlobalScale + 10f;
				_radiusColumnWidth = TextWidth("Radius") / ImGuiHelpers.GlobalScale + 10f;
				_levelColumnWidth = TextWidth("Level") / ImGuiHelpers.GlobalScale + 10f;
				_typeColumnWidth = Enum.GetValues<GatheringType>().Max((GatheringType t) => TextWidth(t.ToString())) / ImGuiHelpers.GlobalScale;
			}
		}

		public LocationTable()
			: base("##LocationTable", (IReadOnlyCollection<ILocation>)_plugin.LocationManager.AllLocations, new Column<ILocation>[10] { _nameColumn, _typeColumn, _aetheryteColumn, _xCoordColumn, _yCoordColumn, _radiusColumn, _markerColumn, _territoryColumn, _levelColumn, _itemColumn })
		{
		}
	}

	private sealed class RecordTable : Table<FishRecord>
	{
		private sealed class GatheringHeader : ColumnString<FishRecord>
		{
			public override float Width => 50f * ImGuiHelpers.GlobalScale;

			public override string ToName(FishRecord record)
			{
				return record.Gathering.ToString();
			}

			public override int Compare(FishRecord lhs, FishRecord rhs)
			{
				return lhs.Gathering.CompareTo(rhs.Gathering);
			}

			public override void DrawColumn(FishRecord record, int _)
			{
				ImGuiUtil.RightAlign(ToName(record));
			}
		}

		private sealed class PerceptionHeader : ColumnString<FishRecord>
		{
			public override float Width => 50f * ImGuiHelpers.GlobalScale;

			public override string ToName(FishRecord record)
			{
				return record.Perception.ToString();
			}

			public override int Compare(FishRecord lhs, FishRecord rhs)
			{
				return lhs.Perception.CompareTo(rhs.Gathering);
			}

			public override void DrawColumn(FishRecord record, int _)
			{
				ImGuiUtil.RightAlign(ToName(record));
			}
		}

		private sealed class AmountHeader : ColumnString<FishRecord>
		{
			public override float Width => 35f * ImGuiHelpers.GlobalScale;

			public override string ToName(FishRecord record)
			{
				return record.Amount.ToString();
			}

			public override int Compare(FishRecord lhs, FishRecord rhs)
			{
				return lhs.Amount.CompareTo(rhs.Amount);
			}

			public override void DrawColumn(FishRecord record, int _)
			{
				ImGuiUtil.RightAlign(ToName(record));
			}
		}

		private sealed class SizeHeader : ColumnString<FishRecord>
		{
			public override float Width => 50f * ImGuiHelpers.GlobalScale;

			public override string ToName(FishRecord record)
			{
				return $"{(float)(int)record.Size / 10f:F1}";
			}

			public override int Compare(FishRecord lhs, FishRecord rhs)
			{
				return lhs.Size.CompareTo(rhs.Size);
			}

			public override void DrawColumn(FishRecord record, int _)
			{
				string text = string.Empty;
				if (record.Flags.HasFlag(Effects.Large))
				{
					text = "Large Catch!";
				}
				if (record.Flags.HasFlag(Effects.Collectible))
				{
					text += ((text.Length > 0) ? "\nCollectible!" : "Collectible!");
				}
				using (ImRaii.PushColor((ImGuiCol)0, ColorId.DisabledText.Value(), text.Length == 0))
				{
					ImGuiUtil.RightAlign(ToName(record));
					ImGuiUtil.HoverTooltip(text, (ImGuiHoveredFlags)0);
				}
			}
		}

		private sealed class ContentIdHeader : ColumnString<FishRecord>
		{
			public override float Width => 75f * ImGuiHelpers.GlobalScale;

			public override string ToName(FishRecord item)
			{
				if (!item.Flags.HasFlag(Effects.Legacy))
				{
					return item.ContentIdHash.ToString("X8");
				}
				return "Legacy";
			}

			public override int Compare(FishRecord lhs, FishRecord rhs)
			{
				return lhs.ContentIdHash.CompareTo(rhs.ContentIdHash);
			}
		}

		private sealed class BaitHeader : ColumnString<FishRecord>
		{
			public override float Width => 150f * ImGuiHelpers.GlobalScale;

			public override string ToName(FishRecord item)
			{
				return item.Bait.Name;
			}
		}

		private sealed class SpotHeader : ColumnString<FishRecord>
		{
			public override float Width => 200f * ImGuiHelpers.GlobalScale;

			public override string ToName(FishRecord item)
			{
				return item.FishingSpot?.Name ?? "Unknown";
			}
		}

		private sealed class CatchHeader : ColumnString<FishRecord>
		{
			public override float Width => 200f * ImGuiHelpers.GlobalScale;

			public CatchHeader()
			{
				//IL_0008: Unknown result type (might be due to invalid IL or missing references)
				//IL_000f: Unknown result type (might be due to invalid IL or missing references)
				//IL_0010: Unknown result type (might be due to invalid IL or missing references)
				//IL_0017: Unknown result type (might be due to invalid IL or missing references)
				//IL_001e: Unknown result type (might be due to invalid IL or missing references)
				//IL_001f: Unknown result type (might be due to invalid IL or missing references)
				Flags = (ImGuiTableColumnFlags)(Flags | 0x40);
				Flags = (ImGuiTableColumnFlags)(Flags | 0x20);
			}

			public override string ToName(FishRecord record)
			{
				//IL_0015: Unknown result type (might be due to invalid IL or missing references)
				return record.Catch?.Name[GatherBuddy.Language] ?? "None";
			}

			public override void DrawColumn(FishRecord record, int idx)
			{
				//IL_0008: Unknown result type (might be due to invalid IL or missing references)
				//IL_000d: Unknown result type (might be due to invalid IL or missing references)
				base.DrawColumn(record, idx);
				ImGuiIOPtr iO = ImGui.GetIO();
				if (((ImGuiIOPtr)(ref iO)).KeyCtrl && ImGui.IsItemClicked((ImGuiMouseButton)1))
				{
					_deleteIdx = idx;
				}
				ImGuiUtil.HoverTooltip("Hold Control and right-click to delete...", (ImGuiHoveredFlags)0);
			}
		}

		private sealed class CastStartHeader : ColumnString<FishRecord>
		{
			public override float Width => 80f * ImGuiHelpers.GlobalScale;

			public override string ToName(FishRecord record)
			{
				if (!GatherBuddy.Config.UseUnixTimeFishRecords)
				{
					return (record.TimeStamp.Time / 1000).ToString();
				}
				return DateTimeOffset.FromUnixTimeMilliseconds(record.TimeStamp.Time).ToLocalTime().ToString("g");
			}

			public override int Compare(FishRecord lhs, FishRecord rhs)
			{
				return lhs.TimeStamp.CompareTo(rhs.TimeStamp);
			}

			public override void DrawColumn(FishRecord record, int _)
			{
				base.DrawColumn(record, _);
				if (ImGui.IsItemHovered())
				{
					using (ImUtf8.Tooltip())
					{
						bool shouldAppend;
						Utf8StringHandler<TextStringHandlerBuffer> text = new Utf8StringHandler<TextStringHandlerBuffer>(0, 1, out shouldAppend);
						int num;
						if (shouldAppend)
						{
							text.AppendFormatted(record.TimeStamp);
						}
						else
							num = 0;
						ImUtf8.Text(ref text);
						TimeStamp timeStamp = record.TimeStamp.ConvertToEorzea().RoundToSecond();
						Utf8StringHandler<TextStringHandlerBuffer> text2 = new Utf8StringHandler<TextStringHandlerBuffer>(5, 3, out shouldAppend);
						int num2;
						if (shouldAppend && text2.AppendFormatted(timeStamp.CurrentHour, "D2") && text2.AppendLiteral(":") && text2.AppendFormatted(timeStamp.CurrentMinute, "D2") && text2.AppendLiteral(":") && text2.AppendFormatted(timeStamp.CurrentSecond, "D2"))
						{
							text2.AppendLiteral(" ET");
						}
						else
							num2 = 0;
						ImUtf8.Text(ref text2);
					}
				}
			}
		}

		[Flags]
		private enum TugTypeFilter : byte
		{
			Weak = 1,
			Strong = 2,
			Legendary = 4,
			Unknown = 8,
			None = 0x10
		}

		private sealed class BiteTypeHeader : ColumnFlags<TugTypeFilter, FishRecord>
		{
			private TugTypeFilter _filter;

			public override TugTypeFilter FilterValue => _filter;

			public override float Width => 60f * ImGuiHelpers.GlobalScale;

			public BiteTypeHeader()
			{
				AllFlags = TugTypeFilter.Weak | TugTypeFilter.Strong | TugTypeFilter.Legendary | TugTypeFilter.Unknown | TugTypeFilter.None;
				_filter = AllFlags;
			}

			public override int Compare(FishRecord lhs, FishRecord rhs)
			{
				return lhs.Tug.CompareTo(rhs.Tug);
			}

			public override void DrawColumn(FishRecord item, int idx)
			{
				//IL_0014: Unknown result type (might be due to invalid IL or missing references)
				ImGui.Text(ImU8String.op_Implicit(item.Tug.ToString()));
			}

			protected override void SetValue(TugTypeFilter value, bool enable)
			{
				if (enable)
				{
					_filter |= value;
				}
				else
				{
					_filter &= (TugTypeFilter)(byte)(~(int)value);
				}
			}

			public override bool FilterFunc(FishRecord item)
			{
				return item.Tug switch
				{
					BiteType.Weak => _filter.HasFlag(TugTypeFilter.Weak), 
					BiteType.Strong => _filter.HasFlag(TugTypeFilter.Strong), 
					BiteType.Legendary => _filter.HasFlag(TugTypeFilter.Legendary), 
					BiteType.None => _filter.HasFlag(TugTypeFilter.None), 
					_ => _filter.HasFlag(TugTypeFilter.Unknown), 
				};
			}
		}

		[Flags]
		private enum HookSetFilter : byte
		{
			Regular = 1,
			Precise = 2,
			Powerful = 4,
			Double = 8,
			Triple = 0x10,
			Unknown = 0x20,
			Stellar = 0x40,
			None = 0x80
		}

		private sealed class HookHeader : ColumnFlags<HookSetFilter, FishRecord>
		{
			private HookSetFilter _filter;

			public override HookSetFilter FilterValue => _filter;

			public override float Width => 75f * ImGuiHelpers.GlobalScale;

			public HookHeader()
			{
				AllFlags = HookSetFilter.Regular | HookSetFilter.Precise | HookSetFilter.Powerful | HookSetFilter.Double | HookSetFilter.Triple | HookSetFilter.Unknown | HookSetFilter.Stellar | HookSetFilter.None;
				_filter = AllFlags;
			}

			public override int Compare(FishRecord lhs, FishRecord rhs)
			{
				return lhs.Hook.CompareTo(rhs.Hook);
			}

			public override void DrawColumn(FishRecord item, int idx)
			{
				//IL_000b: Unknown result type (might be due to invalid IL or missing references)
				ImGui.Text(ImU8String.op_Implicit(item.Hook.ToName()));
			}

			protected override void SetValue(HookSetFilter value, bool enable)
			{
				if (enable)
				{
					_filter |= value;
				}
				else
				{
					_filter &= (HookSetFilter)(byte)(~(int)value);
				}
			}

			public override bool FilterFunc(FishRecord item)
			{
				return item.Hook switch
				{
					HookSet.Precise => _filter.HasFlag(HookSetFilter.Precise), 
					HookSet.Powerful => _filter.HasFlag(HookSetFilter.Powerful), 
					HookSet.Hook => _filter.HasFlag(HookSetFilter.Regular), 
					HookSet.DoubleHook => _filter.HasFlag(HookSetFilter.Double), 
					HookSet.TripleHook => _filter.HasFlag(HookSetFilter.Triple), 
					HookSet.Stellar => _filter.HasFlag(HookSetFilter.Stellar), 
					HookSet.None => _filter.HasFlag(HookSetFilter.None), 
					_ => _filter.HasFlag(HookSetFilter.Unknown), 
				};
			}
		}

		private sealed class DurationHeader : ColumnString<FishRecord>
		{
			public override float Width => 50f * ImGuiHelpers.GlobalScale;

			public override string ToName(FishRecord record)
			{
				return $"{record.Bite / 1000}.{record.Bite % 1000:D3}";
			}

			public override void DrawColumn(FishRecord record, int _)
			{
				ImGuiUtil.RightAlign(ToName(record));
			}

			public override int Compare(FishRecord lhs, FishRecord rhs)
			{
				return lhs.Bite.CompareTo(rhs.Bite);
			}
		}

		private class FlagHeader : TriStateColumnFlags<FlagHeader.ColumnEffects, FishRecord>
		{
			[Flags]
			public enum ColumnEffects : ulong
			{
				LargeCatch = 0x4000uL,
				AverageCatch = 0x400000000000uL,
				CollectibleOn = 0x2000uL,
				CollectibleOff = 0x200000000000uL,
				PatienceOn = 0x80uL,
				PatienceOff = 0x8000000000uL,
				Patience2On = 0x100uL,
				Patience2Off = 0x10000000000uL,
				IntuitionOn = 4uL,
				IntuitionOff = 0x400000000uL,
				SnaggingOn = 1uL,
				SnaggingOff = 0x100000000uL,
				FishEyesOn = 8uL,
				FishEyesOff = 0x800000000uL,
				ChumOn = 2uL,
				ChumOff = 0x200000000uL,
				PrizeCatchOn = 0x40uL,
				PrizeCatchOff = 0x4000000000uL,
				IdenticalCastOn = 0x10uL,
				IdenticalCastOff = 0x1000000000uL,
				SurfaceSlapOn = 0x20uL,
				SurfaceSlapOff = 0x2000000000uL,
				BigGameFishingOn = 0x20000uL,
				BigGameFishingOff = 0x2000000000000uL,
				AmbitiousLureOn = 0xC0000uL,
				AmbitiousLureOff = 0xC000000000000uL,
				ModestLureOn = 0x300000uL,
				ModestLureOff = 0x30000000000000uL
			}

			private float _iconScale;

			private readonly (ISharedImmediateTexture, Effects)[] _effects;

			private static readonly ColumnEffects Mask = Enum.GetValues<ColumnEffects>().Aggregate((ColumnEffects a, ColumnEffects b) => a | b);

			private static readonly (ColumnEffects On, ColumnEffects Off)[] _values = new(ColumnEffects, ColumnEffects)[14]
			{
				(ColumnEffects.LargeCatch, ColumnEffects.AverageCatch),
				(ColumnEffects.CollectibleOn, ColumnEffects.CollectibleOff),
				(ColumnEffects.PatienceOn, ColumnEffects.PatienceOff),
				(ColumnEffects.Patience2On, ColumnEffects.Patience2Off),
				(ColumnEffects.IntuitionOn, ColumnEffects.IntuitionOff),
				(ColumnEffects.SnaggingOn, ColumnEffects.SnaggingOff),
				(ColumnEffects.FishEyesOn, ColumnEffects.FishEyesOff),
				(ColumnEffects.ChumOn, ColumnEffects.ChumOff),
				(ColumnEffects.PrizeCatchOn, ColumnEffects.PrizeCatchOff),
				(ColumnEffects.IdenticalCastOn, ColumnEffects.IdenticalCastOff),
				(ColumnEffects.SurfaceSlapOn, ColumnEffects.SurfaceSlapOff),
				(ColumnEffects.BigGameFishingOn, ColumnEffects.BigGameFishingOff),
				(ColumnEffects.AmbitiousLureOn, ColumnEffects.AmbitiousLureOff),
				(ColumnEffects.ModestLureOn, ColumnEffects.ModestLureOff)
			};

			private static readonly string[] _names = new string[14]
			{
				"Large Catch", "Collectible", "Patience", "Patience II", "Intuition", "Snagging", "Fish Eyes", "Chum", "Prize Catch", "Identical Cast",
				"Surface Slap", "Big Game Fishing", "Ambitious Lure", "Modest Lure"
			};

			private ColumnEffects _filter;

			protected override IReadOnlyList<(ColumnEffects On, ColumnEffects Off)> Values => _values;

			protected override string[] Names => _names;

			public override float Width
			{
				get
				{
					if (_iconScale == 0f)
					{
						IDalamudTextureWrap val = default(IDalamudTextureWrap);
						Exception ex = default(Exception);
						float num = (_effects[0].Item1.TryGetWrap(ref val, ref ex) ? ((float)val.Width / (float)val.Height) : 0f);
						if (num == 0f)
						{
							return 10f * (TextHeight + 1f);
						}
						_iconScale = num;
					}
					return 14f * (_iconScale * TextHeight + 1f);
				}
			}

			public override ColumnEffects FilterValue => _filter;

			protected override void SetValue(ColumnEffects value, bool enable)
			{
				if (enable)
				{
					_filter |= value;
				}
				else
				{
					_filter &= ~value;
				}
			}

			protected override void SetValue((ColumnEffects On, ColumnEffects Off) value, bool? enable)
			{
				if (enable.HasValue)
				{
					if (enable == true)
					{
						_filter = (_filter | value.On) & ~value.Off;
					}
					else
					{
						_filter = (_filter | value.Off) & ~value.On;
					}
				}
				else
				{
					_filter |= value.On | value.Off;
				}
			}

			public FlagHeader()
			{
				//IL_001f: Unknown result type (might be due to invalid IL or missing references)
				//IL_0024: Unknown result type (might be due to invalid IL or missing references)
				//IL_0058: Unknown result type (might be due to invalid IL or missing references)
				//IL_005d: Unknown result type (might be due to invalid IL or missing references)
				//IL_0091: Unknown result type (might be due to invalid IL or missing references)
				//IL_0096: Unknown result type (might be due to invalid IL or missing references)
				//IL_00ca: Unknown result type (might be due to invalid IL or missing references)
				//IL_00cf: Unknown result type (might be due to invalid IL or missing references)
				//IL_0103: Unknown result type (might be due to invalid IL or missing references)
				//IL_0108: Unknown result type (might be due to invalid IL or missing references)
				//IL_013d: Unknown result type (might be due to invalid IL or missing references)
				//IL_0142: Unknown result type (might be due to invalid IL or missing references)
				//IL_0177: Unknown result type (might be due to invalid IL or missing references)
				//IL_017c: Unknown result type (might be due to invalid IL or missing references)
				//IL_01b1: Unknown result type (might be due to invalid IL or missing references)
				//IL_01b6: Unknown result type (might be due to invalid IL or missing references)
				//IL_01eb: Unknown result type (might be due to invalid IL or missing references)
				//IL_01f0: Unknown result type (might be due to invalid IL or missing references)
				//IL_0226: Unknown result type (might be due to invalid IL or missing references)
				//IL_022b: Unknown result type (might be due to invalid IL or missing references)
				//IL_0262: Unknown result type (might be due to invalid IL or missing references)
				//IL_0267: Unknown result type (might be due to invalid IL or missing references)
				//IL_029e: Unknown result type (might be due to invalid IL or missing references)
				//IL_02a3: Unknown result type (might be due to invalid IL or missing references)
				//IL_02e6: Unknown result type (might be due to invalid IL or missing references)
				//IL_02ec: Unknown result type (might be due to invalid IL or missing references)
				//IL_02ed: Unknown result type (might be due to invalid IL or missing references)
				(ISharedImmediateTexture, Effects)[] array = new(ISharedImmediateTexture, Effects)[12];
				ITextureProvider textureProvider = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val = GameIconLookup.op_Implicit(211112);
				array[0] = (textureProvider.GetFromGameIcon(ref val), (Effects)_values[0].On);
				ITextureProvider textureProvider2 = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val2 = GameIconLookup.op_Implicit(211008);
				array[1] = (textureProvider2.GetFromGameIcon(ref val2), (Effects)_values[1].On);
				ITextureProvider textureProvider3 = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val3 = GameIconLookup.op_Implicit(216023);
				array[2] = (textureProvider3.GetFromGameIcon(ref val3), (Effects)_values[2].On);
				ITextureProvider textureProvider4 = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val4 = GameIconLookup.op_Implicit(211106);
				array[3] = (textureProvider4.GetFromGameIcon(ref val4), (Effects)_values[3].On);
				ITextureProvider textureProvider5 = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val5 = GameIconLookup.op_Implicit(211101);
				array[4] = (textureProvider5.GetFromGameIcon(ref val5), (Effects)_values[4].On);
				ITextureProvider textureProvider6 = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val6 = GameIconLookup.op_Implicit(211102);
				array[5] = (textureProvider6.GetFromGameIcon(ref val6), (Effects)_values[5].On);
				ITextureProvider textureProvider7 = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val7 = GameIconLookup.op_Implicit(211103);
				array[6] = (textureProvider7.GetFromGameIcon(ref val7), (Effects)_values[6].On);
				ITextureProvider textureProvider8 = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val8 = GameIconLookup.op_Implicit(211104);
				array[7] = (textureProvider8.GetFromGameIcon(ref val8), (Effects)_values[7].On);
				ITextureProvider textureProvider9 = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val9 = GameIconLookup.op_Implicit(211119);
				array[8] = (textureProvider9.GetFromGameIcon(ref val9), (Effects)_values[8].On);
				ITextureProvider textureProvider10 = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val10 = GameIconLookup.op_Implicit(211116);
				array[9] = (textureProvider10.GetFromGameIcon(ref val10), (Effects)_values[9].On);
				ITextureProvider textureProvider11 = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val11 = GameIconLookup.op_Implicit(211115);
				array[10] = (textureProvider11.GetFromGameIcon(ref val11), (Effects)_values[10].On);
				ITextureProvider textureProvider12 = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val12 = GameIconLookup.op_Implicit(211122);
				array[11] = (textureProvider12.GetFromGameIcon(ref val12), (Effects)_values[11].On);
				_effects = array;
				AllFlags = Mask;
				_filter = AllFlags;
				ComboFlags = (ImGuiComboFlags)(ComboFlags | 8);
			}

			public override bool FilterFunc(FishRecord item)
			{
				Effects effects = (Effects)(_filter & Mask);
				Effects effects2 = (Effects)(((ulong)_filter >> 32) & (ulong)Mask);
				Effects effects3 = (Effects)((uint)item.Flags & (uint)(int)Mask);
				Effects effects4 = (Effects)((uint)(~effects3) & (uint)(int)Mask);
				if ((effects3 & effects) == effects3)
				{
					return (effects4 & effects2) == effects4;
				}
				return false;
			}

			public override int Compare(FishRecord lhs, FishRecord rhs)
			{
				return lhs.Flags.CompareTo(rhs.Flags);
			}

			private void DrawIcon(FishRecord item, ISharedImmediateTexture icon, Effects flag)
			{
				DrawIcon(icon, item.Flags.HasFlag(flag), flag.ToString());
			}

			private void DrawIcon(ISharedImmediateTexture icon, bool enabled, string tooltip)
			{
				//IL_0050: Unknown result type (might be due to invalid IL or missing references)
				//IL_0075: Unknown result type (might be due to invalid IL or missing references)
				Vector2 vector = new Vector2(TextHeight * _iconScale, TextHeight);
				Vector4 vector2 = (enabled ? Vector4.One : new Vector4(0.75f, 0.75f, 0.75f, 0.5f));
				IDalamudTextureWrap val = default(IDalamudTextureWrap);
				Exception ex = default(Exception);
				if (!icon.TryGetWrap(ref val, ref ex))
				{
					ImGui.Dummy(vector);
					return;
				}
				ImGui.Image(val.Handle, vector, Vector2.Zero, Vector2.One, vector2);
				if (!ImGui.IsItemHovered())
				{
					return;
				}
				using (ImRaii.Tooltip())
				{
					ImGui.Image(val.Handle, new Vector2(val.Width, val.Height));
					ImUtf8.Text(tooltip.AsSpan());
				}
			}

			public override void DrawColumn(FishRecord item, int idx)
			{
				//IL_0080: Unknown result type (might be due to invalid IL or missing references)
				//IL_0085: Unknown result type (might be due to invalid IL or missing references)
				//IL_018f: Unknown result type (might be due to invalid IL or missing references)
				//IL_0194: Unknown result type (might be due to invalid IL or missing references)
				//IL_01ba: Unknown result type (might be due to invalid IL or missing references)
				//IL_01bf: Unknown result type (might be due to invalid IL or missing references)
				//IL_01e5: Unknown result type (might be due to invalid IL or missing references)
				//IL_01ea: Unknown result type (might be due to invalid IL or missing references)
				//IL_00d7: Unknown result type (might be due to invalid IL or missing references)
				//IL_00dc: Unknown result type (might be due to invalid IL or missing references)
				//IL_0105: Unknown result type (might be due to invalid IL or missing references)
				//IL_010a: Unknown result type (might be due to invalid IL or missing references)
				//IL_0133: Unknown result type (might be due to invalid IL or missing references)
				//IL_0138: Unknown result type (might be due to invalid IL or missing references)
				//IL_0161: Unknown result type (might be due to invalid IL or missing references)
				//IL_0166: Unknown result type (might be due to invalid IL or missing references)
				//IL_0213: Unknown result type (might be due to invalid IL or missing references)
				//IL_0218: Unknown result type (might be due to invalid IL or missing references)
				using (ImRaii.PushStyle((ImGuiStyleVar)13, Vector2.One))
				{
					(ISharedImmediateTexture, Effects)[] effects = _effects;
					for (int i = 0; i < effects.Length; i++)
					{
						var (icon, flag) = effects[i];
						DrawIcon(item, icon, flag);
						ImGui.SameLine();
					}
					GameIconLookup val;
					switch (item.Flags.AmbitiousLure())
					{
					case 0:
					{
						ITextureProvider textureProvider4 = Icons.DefaultStorage.TextureProvider;
						val = GameIconLookup.op_Implicit(218905);
						DrawIcon(textureProvider4.GetFromGameIcon(ref val), enabled: false, "Ambitious Lure");
						ImGui.SameLine();
						switch (item.Flags.ModestLure())
						{
						case 0:
						{
							ITextureProvider textureProvider8 = Icons.DefaultStorage.TextureProvider;
							val = GameIconLookup.op_Implicit(218909);
							DrawIcon(textureProvider8.GetFromGameIcon(ref val), enabled: false, "Modest Lure");
							break;
						}
						case 1:
						{
							ITextureProvider textureProvider7 = Icons.DefaultStorage.TextureProvider;
							val = GameIconLookup.op_Implicit(218909);
							DrawIcon(textureProvider7.GetFromGameIcon(ref val), enabled: true, "Modest Lure");
							break;
						}
						case 2:
						{
							ITextureProvider textureProvider6 = Icons.DefaultStorage.TextureProvider;
							val = GameIconLookup.op_Implicit(218910);
							DrawIcon(textureProvider6.GetFromGameIcon(ref val), enabled: true, "Modest Lure");
							break;
						}
						case 3:
						{
							ITextureProvider textureProvider5 = Icons.DefaultStorage.TextureProvider;
							val = GameIconLookup.op_Implicit(218911);
							DrawIcon(textureProvider5.GetFromGameIcon(ref val), enabled: true, "Modest Lure");
							break;
						}
						}
						return;
					}
					case 1:
					{
						ITextureProvider textureProvider3 = Icons.DefaultStorage.TextureProvider;
						val = GameIconLookup.op_Implicit(218905);
						DrawIcon(textureProvider3.GetFromGameIcon(ref val), enabled: true, "Ambitious Lure");
						break;
					}
					case 2:
					{
						ITextureProvider textureProvider2 = Icons.DefaultStorage.TextureProvider;
						val = GameIconLookup.op_Implicit(218906);
						DrawIcon(textureProvider2.GetFromGameIcon(ref val), enabled: true, "Ambitious Lure");
						break;
					}
					case 3:
					{
						ITextureProvider textureProvider = Icons.DefaultStorage.TextureProvider;
						val = GameIconLookup.op_Implicit(218907);
						DrawIcon(textureProvider.GetFromGameIcon(ref val), enabled: true, "Ambitious Lure");
						break;
					}
					}
					ImGui.SameLine();
					ITextureProvider textureProvider9 = Icons.DefaultStorage.TextureProvider;
					val = GameIconLookup.op_Implicit(218909);
					DrawIcon(textureProvider9.GetFromGameIcon(ref val), enabled: false, "Modest Lure");
				}
			}
		}

		public const string FileNamePopup = "FileNamePopup";

		private int _lastCount;

		private static int _deleteIdx = -1;

		private static readonly ContentIdHeader _contentIdHeader = new ContentIdHeader
		{
			Label = "Content ID"
		};

		private static readonly BaitHeader _baitHeader = new BaitHeader
		{
			Label = "Bait"
		};

		private static readonly SpotHeader _spotHeader = new SpotHeader
		{
			Label = "Fishing Spot"
		};

		private static readonly CatchHeader _catchHeader = new CatchHeader
		{
			Label = "Caught Fish"
		};

		private static readonly CastStartHeader _castStartHeader = new CastStartHeader
		{
			Label = "TimeStamp"
		};

		private static readonly BiteTypeHeader _biteTypeHeader = new BiteTypeHeader
		{
			Label = "Tug"
		};

		private static readonly HookHeader _hookHeader = new HookHeader
		{
			Label = "Hookset"
		};

		private static readonly DurationHeader _durationHeader = new DurationHeader
		{
			Label = "Bite"
		};

		private static readonly GatheringHeader _gatheringHeader = new GatheringHeader
		{
			Label = "Gath."
		};

		private static readonly PerceptionHeader _perceptionHeader = new PerceptionHeader
		{
			Label = "Perc."
		};

		private static readonly AmountHeader _amountHeader = new AmountHeader
		{
			Label = "Amt"
		};

		private static readonly SizeHeader _sizeHeader = new SizeHeader
		{
			Label = "Ilm"
		};

		private static readonly FlagHeader _flagHeader = new FlagHeader
		{
			Label = "Flags"
		};

		public RecordTable()
			: base("Fish Records", (IReadOnlyCollection<FishRecord>)_plugin.FishRecorder.Records, new Column<FishRecord>[13]
			{
				_catchHeader, _baitHeader, _durationHeader, _castStartHeader, _biteTypeHeader, _hookHeader, _amountHeader, _spotHeader, _contentIdHeader, _gatheringHeader,
				_perceptionHeader, _sizeHeader, _flagHeader
			})
		{
			//IL_008f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0095: Unknown result type (might be due to invalid IL or missing references)
			//IL_0096: Unknown result type (might be due to invalid IL or missing references)
			Flags = (ImGuiTableFlags)(Flags | 7);
		}

		protected override void PreDraw()
		{
			base.ExtraHeight = ImGui.GetFrameHeightWithSpacing() / ImGuiHelpers.GlobalScale;
			if (_deleteIdx > -1)
			{
				_plugin.FishRecorder.Remove(_deleteIdx);
				_deleteIdx = -1;
			}
			if (_lastCount != Items.Count)
			{
				FilterDirty = true;
				_lastCount = Items.Count;
			}
		}

		public string CreateTsv()
		{
			StringBuilder stringBuilder = new StringBuilder(Items.Count * 128);
			stringBuilder.Append("Fish\tFishId\tBite\tBait\tBaitId\tSpot\tSpotId\tTug\tHookset\tTimestamp\tEorzea Time\tTransition\tWeather\tAmount\tIlm\tGathering\tPerception\tPatience\tPatience2\tIntuition\tSnagging\tFish Eyes\tChum\tPrize Catch\tIdentical Cast\tSurface Slap\tCollectible\tBig Game Fishing\tAmbitious Lure\tModest Lure\n");
			foreach (FishRecord item3 in Items.OrderBy((FishRecord r) => r.TimeStamp))
			{
				(int Hours, int Minutes) tuple = item3.TimeStamp.CurrentEorzeaTimeOfDay();
				int item = tuple.Hours;
				int item2 = tuple.Minutes;
				FishingSpot fishingSpot = item3.FishingSpot;
				string value = "Unknown";
				string value2 = "Unknown";
				if (fishingSpot != null)
				{
					WeatherListing[] forecast = WeatherManager.GetForecast(fishingSpot.Territory, 2u, item3.TimeStamp.AddEorzeaHours(-8L));
					value2 = forecast[0].Weather.Name;
					value = forecast[1].Weather.Name;
				}
				StringBuilder stringBuilder2 = stringBuilder.Append(_catchHeader.ToName(item3)).Append('\t').Append(item3.CatchId)
					.Append('\t')
					.Append(_durationHeader.ToName(item3))
					.Append('\t')
					.Append(_baitHeader.ToName(item3))
					.Append('\t')
					.Append(item3.BaitId)
					.Append('\t')
					.Append(_spotHeader.ToName(item3))
					.Append('\t')
					.Append(item3.SpotId)
					.Append('\t')
					.Append(item3.Tug.ToString())
					.Append('\t')
					.Append(item3.Hook.ToString())
					.Append('\t')
					.Append(_castStartHeader.ToName(item3))
					.Append('\t');
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(1, 2, stringBuilder2);
				handler.AppendFormatted(item);
				handler.AppendLiteral(":");
				handler.AppendFormatted(item2, "D2");
				StringBuilder stringBuilder3 = stringBuilder2.Append(ref handler).Append('\t').Append(value2)
					.Append('\t')
					.Append(value)
					.Append('\t')
					.Append(_amountHeader.ToName(item3))
					.Append('\t')
					.Append(_sizeHeader.ToName(item3))
					.Append('\t')
					.Append(_gatheringHeader.ToName(item3))
					.Append('\t')
					.Append(_perceptionHeader.ToName(item3))
					.Append('\t')
					.Append(item3.Flags.HasFlag(Effects.Patience) ? "x\t" : "\t")
					.Append(item3.Flags.HasFlag(Effects.Patience2) ? "x\t" : "\t")
					.Append(item3.Flags.HasFlag(Effects.Intuition) ? "x\t" : "\t")
					.Append(item3.Flags.HasFlag(Effects.Snagging) ? "x\t" : "\t")
					.Append(item3.Flags.HasFlag(Effects.FishEyes) ? "x\t" : "\t")
					.Append(item3.Flags.HasFlag(Effects.Chum) ? "x\t" : "\t")
					.Append(item3.Flags.HasFlag(Effects.PrizeCatch) ? "x\t" : "\t")
					.Append(item3.Flags.HasFlag(Effects.IdenticalCast) ? "x\t" : "\t")
					.Append(item3.Flags.HasFlag(Effects.SurfaceSlap) ? "x\t" : "\t")
					.Append(item3.Flags.HasFlag(Effects.Collectible) ? "x\t" : "\t")
					.Append(item3.Flags.HasFlag(Effects.BigGameFishing) ? "x\t" : "\t");
				StringBuilder.AppendInterpolatedStringHandler handler2 = new StringBuilder.AppendInterpolatedStringHandler(1, 1, stringBuilder3);
				handler2.AppendFormatted(item3.Flags.AmbitiousLure());
				handler2.AppendLiteral("\t");
				StringBuilder stringBuilder4 = stringBuilder3.Append(ref handler2);
				StringBuilder.AppendInterpolatedStringHandler handler3 = new StringBuilder.AppendInterpolatedStringHandler(1, 1, stringBuilder4);
				handler3.AppendFormatted(item3.Flags.ModestLure());
				handler3.AppendLiteral("\t");
				stringBuilder4.Append(ref handler3).Append('\n');
			}
			return stringBuilder.ToString();
		}
	}

	private readonly struct CachedWeather
	{
		public const int NumWeathers = 12;

		private readonly WeatherTimeline _timeline;

		public readonly (global::GatherBuddy.Structs.Weather, ISharedImmediateTexture)[] Weathers;

		public string Zone => _timeline.Territory.Name;

		private CachedWeather(WeatherTimeline t)
		{
			_timeline = t;
			Weathers = new(global::GatherBuddy.Structs.Weather, ISharedImmediateTexture)[12];
		}

		public void Update()
		{
			//IL_0044: Unknown result type (might be due to invalid IL or missing references)
			//IL_0049: Unknown result type (might be due to invalid IL or missing references)
			_timeline.Update(12u);
			for (int i = 0; i < 12; i++)
			{
				global::GatherBuddy.Structs.Weather weather = _timeline.List[i].Weather;
				(global::GatherBuddy.Structs.Weather, ISharedImmediateTexture)[] weathers = Weathers;
				int num = i;
				global::GatherBuddy.Structs.Weather item = weather;
				ITextureProvider textureProvider = Icons.DefaultStorage.TextureProvider;
				GameIconLookup val = GameIconLookup.op_Implicit(weather.Icon);
				weathers[num] = (item, textureProvider.GetFromGameIcon(ref val));
			}
		}

		public static CachedWeather[] CreateWeatherCache()
		{
			return GatherBuddy.WeatherManager.UniqueZones.Select(delegate(WeatherTimeline t)
			{
				CachedWeather result = new CachedWeather(t);
				result.Update();
				return result;
			}).ToArray();
		}
	}

	private sealed class WeatherTable : Table<CachedWeather>, IDisposable
	{
		private sealed class ZoneHeader : ColumnString<CachedWeather>
		{
			public override float Width => _zoneSize * ImGuiHelpers.GlobalScale;

			public ZoneHeader()
			{
				Label = "Filter Zone...";
			}

			public override string ToName(CachedWeather item)
			{
				return item.Zone;
			}

			public override void DrawColumn(CachedWeather item, int _)
			{
				//IL_0017: Unknown result type (might be due to invalid IL or missing references)
				ImGui.SetCursorPosY(ImGui.GetCursorPosY() + _textHeightIconOffset);
				ImGui.Text(ImU8String.op_Implicit(item.Zone));
			}
		}

		private sealed class WeatherHeader : Column<CachedWeather>
		{
			private readonly ColorId _headerColor;

			private readonly ColorId _cellColor;

			private readonly int _idx;

			public override float Width
			{
				get
				{
					if (!GatherBuddy.Config.ShowWeatherNames)
					{
						return _headerSize;
					}
					return _weatherSize * ImGuiHelpers.GlobalScale + WeatherIconSize.X + ItemSpacing.X;
				}
			}

			public WeatherHeader(int idx)
			{
				_idx = idx;
				_headerColor = idx switch
				{
					0 => ColorId.WeatherTabHeaderLast, 
					1 => ColorId.WeatherTabHeaderCurrent, 
					_ => ColorId.AvailableItem, 
				};
				_cellColor = idx switch
				{
					0 => ColorId.WeatherTabLast, 
					1 => ColorId.WeatherTabCurrent, 
					_ => ColorId.AvailableItem, 
				};
			}

			public override bool DrawFilter()
			{
				//IL_0025: Unknown result type (might be due to invalid IL or missing references)
				if (_headerColor != ColorId.AvailableItem)
				{
					ImGui.TableSetBgColor((ImGuiTableBgTarget)3, _headerColor.Value());
				}
				ImGui.Text(ImU8String.op_Implicit(WeatherTimeStrings[_idx]));
				return false;
			}

			public override void DrawColumn(CachedWeather line, int _)
			{
				if (_cellColor != ColorId.AvailableItem)
				{
					ImGui.TableSetBgColor((ImGuiTableBgTarget)3, _cellColor.Value());
				}
				var (weather, icon) = line.Weathers[_idx];
				if (GatherBuddy.Config.ShowWeatherNames)
				{
					NamedWeather(icon, weather.Name);
				}
				else
				{
					CenteredWeather(icon, weather, _centerOffset);
				}
			}
		}

		private static readonly string[] WeatherTimeStrings = new string[12];

		private static float _textHeightIconOffset;

		private static float _centerOffset;

		private static float _zoneSize;

		private static float _weatherSize;

		private static float _headerSize;

		private bool _weathersDirty = true;

		public WeatherTable()
			: base("WeatherTable", (IReadOnlyCollection<CachedWeather>)(object)CachedWeather.CreateWeatherCache(), Enumerable.Range(0, 12).Select((Func<int, Column<CachedWeather>>)((int i) => new WeatherHeader(i))).Prepend(new ZoneHeader())
				.ToArray())
		{
			//IL_006a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0074: Unknown result type (might be due to invalid IL or missing references)
			//IL_0075: Unknown result type (might be due to invalid IL or missing references)
			//IL_007c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0086: Unknown result type (might be due to invalid IL or missing references)
			//IL_0087: Unknown result type (might be due to invalid IL or missing references)
			GatherBuddy.Time.WeatherChanged += SetDirty;
			Flags = (ImGuiTableFlags)(Flags & -2049);
			Flags = (ImGuiTableFlags)(Flags & -129);
			base.Sortable = false;
		}

		public void Dispose()
		{
			GatherBuddy.Time.WeatherChanged -= SetDirty;
		}

		internal void SetDirty()
		{
			_weathersDirty = true;
		}

		protected override void PreDraw()
		{
			//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
			//IL_00c1: Unknown result type (might be due to invalid IL or missing references)
			//IL_008c: Unknown result type (might be due to invalid IL or missing references)
			if (_weatherSize == 0f)
			{
				_zoneSize = Items.Max((CachedWeather c) => ImGui.CalcTextSize(ImU8String.op_Implicit(c.Zone), false, -1f).X) / ImGuiHelpers.GlobalScale;
				_weatherSize = GatherBuddy.GameData.Weathers.Values.Max((global::GatherBuddy.Structs.Weather w) => ImGui.CalcTextSize(ImU8String.op_Implicit(w.Name), false, -1f).X) / ImGuiHelpers.GlobalScale;
				_headerSize = ImGui.CalcTextSize(ImU8String.op_Implicit(" 88:88:88 "), false, -1f).X / ImGuiHelpers.GlobalScale;
			}
			float num = _headerSize - WeatherIconSize.X;
			ImGuiStylePtr style = ImGui.GetStyle();
			_centerOffset = (num - ((ImGuiStylePtr)(ref style)).ItemInnerSpacing.X / 2f) / 2f;
			_textHeightIconOffset = (WeatherIconSize.Y - TextHeight) / 2f;
			if (!_weathersDirty)
			{
				return;
			}
			TimeStamp t = GatherBuddy.Time.ServerTime.SyncToEorzeaWeather();
			for (int num2 = 0; num2 < 12; num2++)
			{
				DateTime localTime = t.AddEorzeaHours((num2 - 1) * 8).LocalTime;
				WeatherTimeStrings[num2] = $" {localTime.TimeOfDay} ";
			}
			foreach (CachedWeather item in Items)
			{
				item.Update();
			}
			_weathersDirty = false;
		}

		private static void NamedWeather(ISharedImmediateTexture icon, string name)
		{
			//IL_0012: Unknown result type (might be due to invalid IL or missing references)
			//IL_005d: Unknown result type (might be due to invalid IL or missing references)
			Vector2 cursorPos = ImGui.GetCursorPos();
			IDalamudTextureWrap val = default(IDalamudTextureWrap);
			Exception ex = default(Exception);
			if (icon.TryGetWrap(ref val, ref ex))
			{
				ImGui.Image(val.Handle, WeatherIconSize);
			}
			else
			{
				ImGui.Dummy(WeatherIconSize);
			}
			ImGui.SetCursorPos(cursorPos + new Vector2(WeatherIconSize.X + ItemSpacing.X / 2f, _textHeightIconOffset));
			ImGui.Text(ImU8String.op_Implicit(name));
		}

		private static void CenteredWeather(ISharedImmediateTexture icon, global::GatherBuddy.Structs.Weather weather, float offset)
		{
			//IL_0019: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetCursorPosX(ImGui.GetCursorPosX() + offset);
			IDalamudTextureWrap val = default(IDalamudTextureWrap);
			Exception ex = default(Exception);
			if (icon.TryGetWrap(ref val, ref ex))
			{
				ImGui.Image(val.Handle, WeatherIconSize);
			}
			else
			{
				ImGui.Dummy(WeatherIconSize);
			}
			bool isEnabled;
			HoverTooltipStringHandler tooltip = new HoverTooltipStringHandler(3, 2, out isEnabled);
			if (isEnabled)
			{
				tooltip.AppendFormatted(weather.Name);
				tooltip.AppendLiteral(" (");
				tooltip.AppendFormatted(weather.Id);
				tooltip.AppendLiteral(")");
			}
			ImGuiUtil.HoverTooltip(tooltip);
		}
	}

	private readonly AlarmCache _alarmCache;

	private readonly AutoGatherListsCache _autoGatherListsCache;

	private static readonly (string name, uint id)[] CrystalTypes = new(string, uint)[3]
	{
		("Elemental Shards", 2u),
		("Elemental Crystals", 8u),
		("Elemental Clusters", 14u)
	};

	private readonly ConfigPresetsSelector _configPresetsSelector = new ConfigPresetsSelector();

	private (bool EditingName, bool ChangingMin) _configPresetsUIState;

	private const string AutomaticallyGenerated = "Automatically generated from context menu.";

	private const string PresetName = "From Gatherables List";

	private const string PluginName = "GatherBuddy Reborn";

	private const float MinSize = 700f;

	private static GatherBuddy _plugin = null;

	private TimeStamp _earliestKeyboardToggle = TimeStamp.Epoch;

	private static List<ExtendedFish>? _extendedFishList;

	private static uint _startId = 10031u;

	private static uint _endId = 10096u;

	private Dictionary<ushort, int>? _fishingSpotDataCounts;

	private string _identifyTest = string.Empty;

	private uint _lastItemIdentified;

	private bool _subscribeToAutoGatherWaiting;

	private bool _subscribeToAutoGatherEnabledChanged;

	private long _lastAutoGatherWaitingTime;

	private long _lastAutoGatherEnabledChangedTime;

	private bool _lastAutoGatherEnabledValue;

	private Action? _autoGatherWaitingHandler;

	private Action<bool>? _autoGatherEnabledChangedHandler;

	private readonly FishTable _fishTable = new FishTable();

	private readonly GatherGroupCache _gatherGroupCache;

	private readonly GatherWindowCache _gatherWindowCache;

	private readonly HeaderCache _headerCache = new HeaderCache();

	private readonly ItemTable _itemTable = new ItemTable();

	private readonly LocationTable _locationTable;

	private readonly RecordTable _recordTable;

	private bool WriteTsv;

	private bool WriteJson;

	private static readonly FrozenDictionary<uint, FishingSpot> Locations = GatherBuddy.GameData.FishingSpots;

	private static readonly FrozenDictionary<uint, Bait> Baits = GatherBuddy.GameData.Bait;

	private static readonly FrozenDictionary<ushort, CosmicMission> Missions = GatherBuddy.GameData.CosmicFishingMissions;

	private List<FishRecord> _records = new List<FishRecord>();

	private int _selectedFishingSpotIdx = GatherBuddy.Config.FishStatsSelectedIdx;

	private FishingSpot _selectedSpot = Locations.Values[GatherBuddy.Config.FishStatsSelectedIdx];

	private ClippedSelectableCombo<FishingSpot>? _fishingSpotCombo;

	public static Vector2 IconSize;

	public static Vector2 WeatherIconSize;

	public static Vector2 SmallIconSize;

	public static Vector2 LineIconSize;

	public static Vector2 ItemSpacing;

	public static Vector2 FramePadding;

	public static Vector2 IconButtonSize;

	public static float SelectorWidth;

	public static float SetInputWidth;

	public static Vector2 HorizontalSpace = Vector2.Zero;

	public static float TextHeight;

	public static float TextHeightSpacing;

	public static float Scale;

	private readonly WeatherTable _weatherTable = new WeatherTable();

	public AutoGatherList? CurrentAutoGatherList => _autoGatherListsCache.Selector.Selected;

	public IReadOnlyCollection<ConfigPreset> GatherActionsPresets => _configPresetsSelector.Presets;

	public static IReadOnlyList<ExtendedFish> ExtendedFishList => _extendedFishList ?? (_extendedFishList = (from f in GatherBuddy.GameData.Fishes.Values
		where f.FishingSpots.Count > 0
		select new ExtendedFish(f)).ToList());

	private static string CheckUnnamed(string name)
	{
		if (name.Length <= 0)
		{
			return "<Unnamed>";
		}
		return name;
	}

	private static string CheckUndescribed(string desc)
	{
		if (desc.Length <= 0)
		{
			return "<No Description>";
		}
		return desc;
	}

	private void DrawAlarmInfo(ref int alarmIdx, AlarmGroup group)
	{
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_018e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0201: Unknown result type (might be due to invalid IL or missing references)
		//IL_0215: Unknown result type (might be due to invalid IL or missing references)
		//IL_021b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0291: Unknown result type (might be due to invalid IL or missing references)
		//IL_02eb: Unknown result type (might be due to invalid IL or missing references)
		Alarm alarm = group.Alarms[alarmIdx];
		using (ImRaii.PushId(alarmIdx))
		{
			bool enabled = alarm.Enabled;
			ImGui.TableNextColumn();
			if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61944), IconButtonSize, "Delete this Alarm...", disabled: false, icon: true))
			{
				_plugin.AlarmManager.DeleteAlarm(group, alarmIdx--);
			}
			ImGui.TableNextColumn();
			ImGui.SetNextItemWidth(SetInputWidth);
			string name = alarm.Name;
			if (ImGui.InputTextWithHint(ImU8String.op_Implicit("##name"), ImU8String.op_Implicit(CheckUnnamed(string.Empty)), ref name, 64, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null))
			{
				_plugin.AlarmManager.ChangeAlarmName(group, alarmIdx, name);
			}
			ImGuiUtil.HoverTooltip("Names are optional and can be used in the alarm message that is printed to chat.", (ImGuiHoveredFlags)0);
			ImGui.TableNextColumn();
			if (ImGui.Checkbox(ImU8String.op_Implicit("##Enabled"), ref enabled) && enabled != alarm.Enabled)
			{
				_plugin.AlarmManager.ToggleAlarm(group, alarmIdx);
			}
			ImGuiUtil.HoverTooltip("Enable this Alarm.", (ImGuiHoveredFlags)0);
			ImGui.TableNextColumn();
			if (_alarmCache.ItemCombo.Draw(alarm.Item.InternalLocationId - 1, out var newIdx, (ImGuiComboFlags)0))
			{
				_plugin.AlarmManager.ChangeAlarmItem(group, alarmIdx, GatherBuddy.UptimeManager.TimedGatherables[newIdx]);
			}
			_alarmCache.Selector.CreateDropSource(new AlarmWindowDragDropData(group, alarm, alarmIdx), alarm.Item.Name[GatherBuddy.Language]);
			int localIdx = alarmIdx;
			_alarmCache.Selector.CreateDropTarget(delegate(AlarmWindowDragDropData d)
			{
				_plugin.AlarmManager.MoveAlarm(group, d.AlarmIdx, localIdx);
			});
			ImGui.TableNextColumn();
			int changedSecondOffset = ((_alarmCache.ChangedAlarmIdx == alarmIdx) ? _alarmCache.ChangedSecondOffset : alarm.SecondOffset);
			ImGui.SetNextItemWidth(SetInputWidth / 2f);
			if (ImGui.DragInt(ImU8String.op_Implicit("##Offset"), ref changedSecondOffset, 0.1f, 0, 86400, default(ImU8String), (ImGuiSliderFlags)0))
			{
				_alarmCache.ChangedAlarmIdx = alarmIdx;
				_alarmCache.ChangedSecondOffset = changedSecondOffset;
			}
			if (ImGui.IsItemDeactivated())
			{
				_plugin.AlarmManager.ChangeAlarmOffset(group, alarmIdx, System.Math.Clamp(_alarmCache.ChangedSecondOffset, 0, 86400));
			}
			ImGuiUtil.HoverTooltip("Trigger this alarm this many seconds before the item in question is next available.", (ImGuiHoveredFlags)0);
			ImGui.TableNextColumn();
			bool printMessage = alarm.PrintMessage;
			if (ImGui.Checkbox(ImU8String.op_Implicit("##PrintMessage"), ref printMessage))
			{
				_plugin.AlarmManager.ChangeAlarmMessage(group, alarmIdx, printMessage);
			}
			ImGuiUtil.HoverTooltip("Print a chat message when this alarm is triggered.", (ImGuiHoveredFlags)0);
			ImGui.TableNextColumn();
			int num = alarm.SoundId.ToIdx();
			ImGui.SetNextItemWidth(85f * ImGuiHelpers.GlobalScale);
			if (ImGui.Combo(ImU8String.op_Implicit("##Sound"), ref num, (ReadOnlySpan<string>)AlarmCache.SoundIdNames, -1))
			{
				_plugin.AlarmManager.ChangeAlarmSound(group, alarmIdx, AlarmCache.SoundIds[num]);
				AlarmManager.PreviewAlarm(AlarmCache.SoundIds[num]);
			}
			ImGuiUtil.HoverTooltip("Play this sound effect when this alarm is triggered.", (ImGuiHoveredFlags)0);
			ImGui.TableNextColumn();
			if (DrawLocationInput(alarm.Item, alarm.PreferLocation, out ILocation ret))
			{
				_plugin.AlarmManager.ChangeAlarmLocation(group, alarmIdx, ret);
			}
			ImGui.TableNextColumn();
			TimeInterval item = AlarmManager.GetUptime(alarm).Item2;
			TimeStamp timeStamp = GatherBuddy.Time.ServerTime.AddSeconds(alarm.SecondOffset);
			Vector2 size = Vector2.UnitX * 150f * ImGuiHelpers.GlobalScale;
			if (item.Start > timeStamp)
			{
				ImGuiUtil.DrawTextButton(TimeInterval.DurationString(item.Start, timeStamp, shortString: false), size, ColorId.WarningBg.Value());
			}
			else
			{
				ImGuiUtil.DrawTextButton("Currently Triggered", size, ColorId.ChangedLocationBg.Value());
			}
		}
	}

	private void DrawGroupData(AlarmGroup group, int idx)
	{
		//IL_00b9: Unknown result type (might be due to invalid IL or missing references)
		if (ImGuiUtil.DrawEditButtonText(0, _alarmCache.EditGroupName ? group.Name : CheckUnnamed(group.Name), out string newText, ref _alarmCache.EditGroupName, IconButtonSize, SetInputWidth, 64))
		{
			_plugin.AlarmManager.ChangeGroupName(idx, newText);
		}
		if (ImGuiUtil.DrawEditButtonText(1, _alarmCache.EditGroupDesc ? group.Description : CheckUndescribed(group.Description), out string newText2, ref _alarmCache.EditGroupDesc, IconButtonSize, 2f * SetInputWidth, 128))
		{
			_plugin.AlarmManager.ChangeGroupDescription(idx, newText2);
		}
		bool enabled = group.Enabled;
		if (ImGui.Checkbox(ImU8String.op_Implicit("Enabled"), ref enabled) && enabled != group.Enabled)
		{
			_plugin.AlarmManager.ToggleGroup(idx);
		}
		ImGuiUtil.HoverTooltip("Enable this alarm group. Only those alarms in the group that are enabled themselves will be counted as active.", (ImGuiHoveredFlags)0);
	}

	private void DrawToggleAll(AlarmGroup group)
	{
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		ImGui.TableNextColumn();
		ImGui.TableNextColumn();
		ImGui.TableNextColumn();
		bool flag = group.Alarms.All((Alarm a) => a.Enabled);
		bool num = ImGui.Checkbox(ImU8String.op_Implicit("##allEnabled"), ref flag);
		ImGuiUtil.HoverTooltip("Enable all disabled alarms, or disable all alarms.", (ImGuiHoveredFlags)0);
		if (!num)
		{
			return;
		}
		for (int num2 = 0; num2 < group.Alarms.Count; num2++)
		{
			if (group.Alarms[num2].Enabled != flag)
			{
				_plugin.AlarmManager.ToggleAlarm(group, num2);
			}
		}
	}

	private void DrawAlarmTable(AlarmGroup group, int _)
	{
		//IL_00e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_011d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0180: Unknown result type (might be due to invalid IL or missing references)
		//IL_019d: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d9: Unknown result type (might be due to invalid IL or missing references)
		//IL_020a: Unknown result type (might be due to invalid IL or missing references)
		float num = SetInputWidth * 3.35f + ImGui.GetFrameHeight() * 3f + 235f * ImGuiHelpers.GlobalScale + ItemSpacing.X * 8f;
		using ImRaii.IEndObject endObject = ImRaii.Table("##alarms", 9, (ImGuiTableFlags)270336, Vector2.UnitX * num);
		if (!endObject)
		{
			return;
		}
		DrawToggleAll(group);
		ImGui.TableNextRow();
		for (int i = 0; i < group.Alarms.Count; i++)
		{
			DrawAlarmInfo(ref i, group);
		}
		using (ImRaii.PushId(-1))
		{
			ImGui.TableNextColumn();
			if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61543), IconButtonSize, "Add new Alarm...", disabled: false, icon: true))
			{
				_plugin.AlarmManager.AddAlarm(group, _alarmCache.CreateAlarm());
			}
			ImGui.TableNextColumn();
			ImGui.SetNextItemWidth(SetInputWidth);
			ImGui.InputTextWithHint(ImU8String.op_Implicit("##name"), ImU8String.op_Implicit(CheckUnnamed(string.Empty)), ref _alarmCache.NewName, 64, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
			ImGui.TableNextColumn();
			ImGui.Checkbox(ImU8String.op_Implicit("##enabled"), ref _alarmCache.NewEnabled);
			ImGui.TableNextColumn();
			if (_alarmCache.ItemCombo.Draw(_alarmCache.NewItemIdx, out var newIdx, (ImGuiComboFlags)0))
			{
				_alarmCache.NewItemIdx = newIdx;
			}
			ImGui.TableNextColumn();
			ImGui.SetNextItemWidth(SetInputWidth / 2f);
			if (ImGui.DragInt(ImU8String.op_Implicit("##Offset"), ref _alarmCache.NewSecondOffset, 0.1f, 0, 86400, default(ImU8String), (ImGuiSliderFlags)0))
			{
				_alarmCache.NewSecondOffset = System.Math.Clamp(_alarmCache.NewSecondOffset, 0, 86400);
			}
			ImGui.TableNextColumn();
			ImGui.Checkbox(ImU8String.op_Implicit("##print"), ref _alarmCache.NewPrintMessage);
			ImGui.TableNextColumn();
			ImGui.SetNextItemWidth(85f * ImGuiHelpers.GlobalScale);
			ImGui.Combo(ImU8String.op_Implicit("##Sound"), ref _alarmCache.NewSoundIdx, (ReadOnlySpan<string>)AlarmCache.SoundIdNames, -1);
		}
	}

	private void DrawAlarmInfo(AlarmGroup group, int idx)
	{
		using ImRaii.IEndObject endObject = ImRaii.Child("##alarmInfo", -Vector2.One, border: false, (ImGuiWindowFlags)2048);
		if (!(!endObject))
		{
			DrawGroupData(group, idx);
			ImGui.NewLine();
			DrawAlarmTable(group, idx);
		}
	}

	private void DrawAlarmGroupHeaderLine()
	{
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61637), IconButtonSize, "Copy current Alarm Group to clipboard.", _alarmCache.Selector.Current == null, icon: true))
		{
			AlarmGroup current = _alarmCache.Selector.Current;
			try
			{
				ImGui.SetClipboardText(ImU8String.op_Implicit(new AlarmGroup.Config(current).ToBase64()));
				Communicator.PrintClipboardMessage("Alarm Group ", current.Name);
			}
			catch (Exception ex)
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(43, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Could not write Alarm Group ");
					builder.AppendFormatted(current.Name);
					builder.AppendLiteral(" to Clipboard:\n");
					builder.AppendFormatted(ex);
				}
				log.Error(builder);
				Communicator.PrintClipboardMessage("Alarm Group ", current.Name, ex);
			}
		}
		if (ImGuiUtil.DrawDisabledButton("Create Preset", Vector2.Zero, "Create a new Gather Window Preset from this alarm group.", _alarmCache.Selector.Current == null))
		{
			GatherWindowPreset preset = new GatherWindowPreset(_alarmCache.Selector.Current);
			_plugin.GatherWindowManager.AddPreset(preset);
		}
		ImGui.SameLine();
		ImGuiComponents.HelpMarker("Use /gather alarm to gather the last item alarm triggered.\nUse /gatherfish alarm to gather the last fish alarm triggered.");
	}

	private void DrawAlarmTab()
	{
		using (ImRaii.PushId("Alarms"))
		{
			using ImRaii.IEndObject endObject = ImRaii.TabItem("Alarms");
			ImGuiUtil.HoverTooltip("Do you often find yourself late for a very important date with no time to say hello or goodbye?\nSet up your very own alarm clock. Viera might even be able to wear it around their neck.", (ImGuiHoveredFlags)0);
			if (!endObject)
			{
				return;
			}
			_alarmCache.Selector.Draw(SelectorWidth);
			ImGui.SameLine();
			ItemDetailsWindow.Draw("Alarm Group Details", DrawAlarmGroupHeaderLine, delegate
			{
				if (_alarmCache.Selector.Current != null)
				{
					DrawAlarmInfo(_alarmCache.Selector.Current, _alarmCache.Selector.CurrentIdx);
				}
			});
		}
	}

	private void DrawAutoGatherListsLine()
	{
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d2: Unknown result type (might be due to invalid IL or missing references)
		//IL_014f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0154: Unknown result type (might be due to invalid IL or missing references)
		//IL_017a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0376: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01dc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0415: Unknown result type (might be due to invalid IL or missing references)
		//IL_0467: Unknown result type (might be due to invalid IL or missing references)
		if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61637), IconButtonSize, "Copy current auto-gather list to clipboard.", _autoGatherListsCache.Selector.Selected == null, icon: true))
		{
			AutoGatherList selected = _autoGatherListsCache.Selector.Selected;
			try
			{
				ImGui.SetClipboardText(ImU8String.op_Implicit(new AutoGatherList.Config(selected).ToBase64()));
				Communicator.PrintClipboardMessage("Auto-gather list ", selected.Name);
			}
			catch (Exception e)
			{
				Communicator.PrintClipboardMessage("Auto-gather list ", selected.Name, e);
			}
		}
		if (GatherBuddy.AutoGather.ArtisanExporter.ArtisanAssemblyEnabled)
		{
			if (ImGuiUtil.DrawDisabledButton("Import From Artisan", Vector2.Zero, "Import your lists from Artisan into GBR\nBrings up a dropdown to select which list to import.\nA new list will be created in GBR when you click on the name of the list in the dropdown.", !GatherBuddy.AutoGather.ArtisanExporter.ArtisanAssemblyEnabled))
			{
				ImU8String val = default(ImU8String);
				((ImU8String)(ref val))._002Ector(13, 0);
				((ImU8String)(ref val)).AppendLiteral("artisanImport");
				ImGui.OpenPopup(val, (ImGuiPopupFlags)0);
			}
			ImU8String val2 = default(ImU8String);
			((ImU8String)(ref val2))._002Ector(13, 0);
			((ImU8String)(ref val2)).AppendLiteral("artisanImport");
			if (ImGui.BeginPopup(val2, (ImGuiWindowFlags)0))
			{
				Dictionary<int, string> artisanListNames = GatherBuddy.AutoGather.ArtisanExporter.GetArtisanListNames();
				float textLineHeightWithSpacing = ImGui.GetTextLineHeightWithSpacing();
				float val3 = (float)artisanListNames.Count * textLineHeightWithSpacing;
				float x = artisanListNames.Max((KeyValuePair<int, string> n) => ImGui.CalcTextSize(ImU8String.op_Implicit(n.Value), false, -1f).X) + 40f;
				ImGuiIOPtr iO = ImGui.GetIO();
				float val4 = ((ImGuiIOPtr)(ref iO)).DisplaySize.Y * 0.4f;
				float y = System.Math.Min(val3, val4);
				if (ImGui.BeginChild(ImU8String.op_Implicit("ArtisanListsChild"), new Vector2(x, y), true, (ImGuiWindowFlags)0))
				{
					foreach (KeyValuePair<int, string> item in artisanListNames)
					{
						ImU8String val5 = new ImU8String(2, 2);
						((ImU8String)(ref val5)).AppendFormatted<string>(item.Value);
						((ImU8String)(ref val5)).AppendLiteral("##");
						((ImU8String)(ref val5)).AppendFormatted<int>(item.Key);
						if (ImGui.Selectable(val5, false, (ImGuiSelectableFlags)0, default(Vector2)))
						{
							Communicator.Print("Importing '" + item.Value + "' from Artisan...");
							GatherBuddy.AutoGather.ArtisanExporter.StartArtisanImport(item);
						}
						bool isEnabled;
						HoverTooltipStringHandler tooltip = new HoverTooltipStringHandler(45, 2, out isEnabled);
						if (isEnabled)
						{
							tooltip.AppendFormatted(item.Value);
							tooltip.AppendLiteral(" (");
							tooltip.AppendFormatted(item.Key);
							tooltip.AppendLiteral(")\n(Click to import to new auto-gather list)");
						}
						ImGuiUtil.HoverTooltip(tooltip);
					}
				}
				ImGui.EndChild();
				ImGui.EndPopup();
			}
		}
		if (ImGuiUtil.DrawDisabledButton("Import from TeamCraft", Vector2.Zero, "Populate list from clipboard contents (TeamCraft format)", _autoGatherListsCache.Selector.Selected == null))
		{
			string clipboardText = ImGuiUtil.GetClipboardText();
			if (!string.IsNullOrEmpty(clipboardText))
			{
				try
				{
					string pattern = "\\b(\\d+)x\\s(.+)\\b";
					MatchCollection matchCollection = Regex.Matches(clipboardText, pattern);
					AutoGatherList selected2 = _autoGatherListsCache.Selector.Selected;
					Dictionary<ReadOnlySeString, uint> dictionary = null;
					ExcelSheet<Item> itemSheet = null;
					Dictionary<string, IGatherable> dictionary2 = new Dictionary<string, IGatherable>(GatherBuddy.GameData.Gatherables.Count + GatherBuddy.GameData.Fishes.Count);
					foreach (IGatherable item2 in ((IEnumerable<IGatherable>)GatherBuddy.GameData.Gatherables.Values).Concat((IEnumerable<IGatherable>)GatherBuddy.GameData.Fishes.Values))
					{
						dictionary2[item2.Name[GatherBuddy.Language]] = item2;
					}
					foreach (Match item3 in matchCollection)
					{
						uint num = uint.Parse(item3.Groups[1].Value);
						string value = item3.Groups[2].Value;
						if (dictionary2.TryGetValue(value, out var value2))
						{
							if (!value2.Locations.Any())
							{
								continue;
							}
						}
						else
						{
							if (itemSheet == null)
							{
								itemSheet = Dalamud.GameData.GetExcelSheet<Item>((ClientLanguage?)GatherBuddy.Language, (string)null);
							}
							if (dictionary == null)
							{
								dictionary = Diadem.ApprovedToRawItemIds.Select(delegate(KeyValuePair<uint, uint> kv)
								{
									//IL_000d: Unknown result type (might be due to invalid IL or missing references)
									//IL_0012: Unknown result type (might be due to invalid IL or missing references)
									//IL_0015: Unknown result type (might be due to invalid IL or missing references)
									Item row = itemSheet.GetRow(kv.Key);
									return (Name: ((Item)(ref row)).Name, Value: kv.Value);
								}).ToDictionary();
							}
							if (!dictionary.TryGetValue(ReadOnlySeString.op_Implicit(value), out var value3))
							{
								continue;
							}
							if (GatherBuddy.GameData.Gatherables.TryGetValue(value3, out Gatherable value4))
							{
								value2 = value4;
							}
							else
							{
								if (!GatherBuddy.GameData.Fishes.TryGetValue(value3, out Fish value5))
								{
									continue;
								}
								value2 = value5;
							}
						}
						if (!selected2.Add(value2, num))
						{
							selected2.SetQuantity(value2, num + selected2.Quantities[value2]);
						}
					}
					_plugin.AutoGatherListsManager.Save();
					if (selected2.Enabled)
					{
						_plugin.AutoGatherListsManager.SetActiveItems();
					}
				}
				catch (Exception ex)
				{
					Communicator.PrintClipboardMessage("Error importing auto-gather list", ex.ToString());
				}
			}
		}
		ImGui.SetCursorPosX(ImGui.GetWindowSize().X - 50f);
		ImGuiEx.InfoMarker("If the config option to sort by location is not selected, items are gathered in the order of the enabled lists, then in the order of items in each list, but timed nodes and fish are always prioritized.\nYou can drag and drop lists to move them.\nYou can drag and drop items within a specific list to rearrange them.\nYou can drag and drop an item onto a different list from the selector to move it between lists.\nIn the Gather Window, you can hold Control and Right-Click an item to delete it from the list it belongs to.", null, FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61530), sameLine: false);
		ImGuiEx.InfoMarker("Auto-Gather Support Discord", null, FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61574), sameLine: false);
		if (ImGuiEx.HoveredAndClicked(null, (ImGuiMouseButton)0))
		{
			Process.Start(new ProcessStartInfo
			{
				FileName = "https://discord.gg/p54TZMPnC9",
				UseShellExecute = true
			});
		}
	}

	private void DrawAutoGatherList(AutoGatherList list)
	{
		//IL_00e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0174: Unknown result type (might be due to invalid IL or missing references)
		//IL_0185: Unknown result type (might be due to invalid IL or missing references)
		//IL_018a: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_0287: Unknown result type (might be due to invalid IL or missing references)
		//IL_028c: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0629: Unknown result type (might be due to invalid IL or missing references)
		//IL_02de: Unknown result type (might be due to invalid IL or missing references)
		//IL_0304: Unknown result type (might be due to invalid IL or missing references)
		//IL_031e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0323: Unknown result type (might be due to invalid IL or missing references)
		//IL_0331: Unknown result type (might be due to invalid IL or missing references)
		//IL_0345: Unknown result type (might be due to invalid IL or missing references)
		//IL_034a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0361: Unknown result type (might be due to invalid IL or missing references)
		//IL_037b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0380: Unknown result type (might be due to invalid IL or missing references)
		//IL_0397: Unknown result type (might be due to invalid IL or missing references)
		//IL_03df: Unknown result type (might be due to invalid IL or missing references)
		//IL_03eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_03f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_048a: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_04b5: Unknown result type (might be due to invalid IL or missing references)
		if (ImGuiUtil.DrawEditButtonText(0, _autoGatherListsCache.EditName ? list.Name : CheckUnnamed(list.Name), out string newText, ref _autoGatherListsCache.EditName, IconButtonSize, SetInputWidth, 64))
		{
			_plugin.AutoGatherListsManager.ChangeName(list, newText);
		}
		if (ImGuiUtil.DrawEditButtonText(1, _autoGatherListsCache.EditDesc ? list.Description : CheckUndescribed(list.Description), out string newText2, ref _autoGatherListsCache.EditDesc, IconButtonSize, 2f * SetInputWidth, 128))
		{
			_plugin.AutoGatherListsManager.ChangeDescription(list, newText2);
		}
		bool enabled = list.Enabled;
		if (ImGui.Checkbox(ImU8String.op_Implicit("Enabled##list"), ref enabled) && enabled != list.Enabled)
		{
			_plugin.AutoGatherListsManager.ToggleList(list);
		}
		ImGui.SameLine();
		ImGuiUtil.Checkbox("Fallback##list", "Items from fallback lists won't be auto-gathered.\nBut if a node doesn't contain any items from regular lists or if you gathered enough of them,\nitems from fallback lists would be gathered instead if they could be found in that node.", list.Fallback, delegate(bool v)
		{
			_plugin.AutoGatherListsManager.SetFallback(list, v);
		}, (ImGuiHoveredFlags)0);
		ImU8String val = default(ImU8String);
		((ImU8String)(ref val))._002Ector(14, 1);
		((ImU8String)(ref val)).AppendFormatted<int>(list.Items.Count);
		((ImU8String)(ref val)).AppendLiteral(" Items in List");
		ImGui.Text(val);
		ImGui.NewLine();
		float cursorPosX = ImGui.GetCursorPosX();
		ImGuiStylePtr style = ImGui.GetStyle();
		ImGui.SetCursorPosX(cursorPosX - ((ImGuiStylePtr)(ref style)).ItemInnerSpacing.X);
		style = ImGui.GetStyle();
		using ImRaii.IEndObject endObject = ImRaii.ListBox("##gatherWindowList", new Vector2(-1.5f * ((ImGuiStylePtr)(ref style)).ItemSpacing.X, -1f));
		if (!endObject)
		{
			return;
		}
		_autoGatherListsCache.SetExcludedGatherbales(list.Items.OfType<Gatherable>());
		ReadOnlyCollection<IGatherable> filteredGatherables = _autoGatherListsCache.FilteredGatherables;
		ClippedSelectableCombo<IGatherable> gatherableSelector = _autoGatherListsCache.GatherableSelector;
		int num = -1;
		int index = -1;
		int num2 = -1;
		for (int num3 = 0; num3 < list.Items.Count; num3++)
		{
			IGatherable gatherable = list.Items[num3];
			using (ImRaii.PushId((int)gatherable.ItemId))
			{
				using ImRaii.IEndObject endObject2 = ImRaii.Group();
				if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61944), IconButtonSize, "Delete this item from the list", disabled: false, icon: true))
				{
					num2 = num3;
				}
				ImGui.SameLine();
				bool enabled2 = list.EnabledItems[gatherable];
				ImU8String val2 = new ImU8String(2, 1);
				((ImU8String)(ref val2)).AppendLiteral("##");
				((ImU8String)(ref val2)).AppendFormatted<uint>(gatherable.ItemId);
				if (ImGui.Checkbox(val2, ref enabled2))
				{
					_plugin.AutoGatherListsManager.ChangeEnabled(list, gatherable, enabled2);
				}
				ImGui.SameLine();
				if (gatherableSelector.Draw(gatherable.Name[GatherBuddy.Language], out var newIdx, (ImGuiComboFlags)0))
				{
					num = num3;
					index = newIdx;
				}
				ImGui.SameLine();
				ImGui.Text(ImU8String.op_Implicit("Inventory: "));
				int totalCount = gatherable.GetTotalCount();
				ImU8String val3 = new ImU8String(7, 0);
				((ImU8String)(ref val3)).AppendLiteral("0000 / ");
				float x = ImGui.CalcTextSize(val3, false, -1f).X;
				ImU8String val4 = new ImU8String(3, 1);
				((ImU8String)(ref val4)).AppendFormatted<int>(totalCount);
				((ImU8String)(ref val4)).AppendLiteral(" / ");
				ImGui.SameLine(0f, x - ImGui.CalcTextSize(val4, false, -1f).X);
				ImU8String val5 = new ImU8String(3, 1);
				((ImU8String)(ref val5)).AppendFormatted<int>(totalCount);
				((ImU8String)(ref val5)).AppendLiteral(" / ");
				ImGui.Text(val5);
				ImGui.SameLine(0f, 3f);
				uint value;
				int quantity = (int)((!list.Quantities.TryGetValue(gatherable, out value)) ? 1 : value);
				ImGui.SetNextItemWidth(100f * Scale);
				if (ImGui.InputInt(ImU8String.op_Implicit("##quantity"), ref quantity, 1, 10, default(ImU8String), (ImGuiInputTextFlags)0))
				{
					_plugin.AutoGatherListsManager.ChangeQuantity(list, gatherable, (uint)quantity);
				}
				ImGui.SameLine();
				if (DrawLocationInput(gatherable, list.PreferredLocations.GetValueOrDefault(gatherable), out ILocation ret))
				{
					_plugin.AutoGatherListsManager.ChangePreferredLocation(list, gatherable, ret);
				}
				endObject2.Dispose();
				using (ImRaii.IEndObject endObject3 = ImRaii.DragDropSource())
				{
					if (endObject3.Success)
					{
						_autoGatherListsCache.Selector.DragDropItem = new AutoGatherListsDragDropData(list, gatherable, num3);
						ImGui.SetDragDropPayload(ImU8String.op_Implicit(AutoGatherListsDragDropData.Label), default(ReadOnlySpan<byte>), (ImGuiCond)0);
						ImGui.TextUnformatted(ImU8String.op_Implicit(gatherable.Name[GatherBuddy.Language]));
					}
				}
				int idx = num3;
				using ImRaii.IEndObject endObject4 = ImRaii.DragDropTarget();
				AutoGatherListsDragDropData dragDropItem = _autoGatherListsCache.Selector.DragDropItem;
				if (endObject4.Success && ImGuiUtil.IsDropping(AutoGatherListsDragDropData.Label) && dragDropItem != null)
				{
					_plugin.AutoGatherListsManager.MoveItem(dragDropItem.List, dragDropItem.ItemIdx, idx);
					_autoGatherListsCache.Selector.DragDropItem = null;
				}
			}
		}
		if (num2 >= 0)
		{
			_plugin.AutoGatherListsManager.RemoveItem(list, num2);
		}
		if (num >= 0)
		{
			_plugin.AutoGatherListsManager.ChangeItem(list, filteredGatherables[index], num);
		}
		if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61543), IconButtonSize, "Add this item at the end of the list", disabled: false, icon: true))
		{
			_plugin.AutoGatherListsManager.AddItem(list, filteredGatherables[_autoGatherListsCache.NewGatherableIdx]);
		}
		ImGui.SameLine();
		bool flag = list.Items.All((IGatherable i) => list.EnabledItems[i]);
		if (ImGui.Checkbox(ImU8String.op_Implicit("##AllEnabled"), ref flag))
		{
			foreach (IGatherable item in list.Items)
			{
				_plugin.AutoGatherListsManager.ChangeEnabled(list, item, flag);
			}
		}
		ImGuiUtil.HoverTooltip((flag ? "Disable" : "Enable") + " all items in the list", (ImGuiHoveredFlags)0);
		ImGui.SameLine();
		if (gatherableSelector.Draw(_autoGatherListsCache.NewGatherableIdx, out var newIdx2, (ImGuiComboFlags)0))
		{
			_autoGatherListsCache.NewGatherableIdx = newIdx2;
			_plugin.AutoGatherListsManager.AddItem(list, filteredGatherables[_autoGatherListsCache.NewGatherableIdx]);
		}
	}

	private void DrawAutoGatherTab()
	{
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b0: Unknown result type (might be due to invalid IL or missing references)
		using (ImRaii.PushId("AutoGatherLists"))
		{
			using ImRaii.IEndObject endObject = ImRaii.TabItem("Auto-Gather");
			ImGuiUtil.HoverTooltip("You read that right! Auto-gather!", (ImGuiHoveredFlags)0);
			if (!endObject)
			{
				return;
			}
			AutoGatherUI.DrawAutoGatherStatus();
			float selectorWidth = _autoGatherListsCache.Selector.SelectorWidth;
			using (ImRaii.IEndObject endObject2 = ImRaii.Child("AutoGatherListSelector", new Vector2(selectorWidth, -1f), border: false))
			{
				if (endObject2)
				{
					_autoGatherListsCache.Selector.Draw();
				}
			}
			ImGui.SameLine();
			ImGui.Button(ImU8String.op_Implicit("##splitter"), new Vector2(4f, -1f));
			if (ImGui.IsItemActive())
			{
				ImGuiIOPtr iO = ImGui.GetIO();
				float x = ((ImGuiIOPtr)(ref iO)).MouseDelta.X;
				selectorWidth += x;
				selectorWidth = System.Math.Clamp(selectorWidth, 150f * Scale, ImGui.GetWindowWidth() * 0.5f);
				_autoGatherListsCache.Selector.SelectorWidth = selectorWidth;
			}
			ImGui.SameLine();
			ItemDetailsWindow.Draw("List Details", DrawAutoGatherListsLine, delegate
			{
				if (_autoGatherListsCache.Selector.Selected != null)
				{
					DrawAutoGatherList(_autoGatherListsCache.Selector.Selected);
				}
			});
		}
	}

	public ConfigPreset MatchConfigPreset(IGatherable? item)
	{
		return _configPresetsSelector.Match(item);
	}

	public void DrawConfigPresetsTab()
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		IEndObject val = ImRaii.TabItem(ImU8String.op_Implicit("Config Presets"));
		try
		{
			ImGuiUtil.HoverTooltip("Configure what actions to use with Auto-Gather.", (ImGuiHoveredFlags)0);
			if (!(!val))
			{
				ConfigPresetsSelector selector = _configPresetsSelector;
				selector.Draw(SelectorWidth);
				ImGui.SameLine();
				ItemDetailsWindow.Draw("Preset Details", DrawConfigPresetHeader, delegate
				{
					DrawConfigPreset(selector.EnsureCurrent(), selector.CurrentIdx == selector.Presets.Count - 1);
				});
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private void DrawConfigPresetHeader()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_0105: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0207: Unknown result type (might be due to invalid IL or missing references)
		//IL_0224: Unknown result type (might be due to invalid IL or missing references)
		//IL_027b: Unknown result type (might be due to invalid IL or missing references)
		//IL_028d: Unknown result type (might be due to invalid IL or missing references)
		//IL_02aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_02dc: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f6: Unknown result type (might be due to invalid IL or missing references)
		//IL_033d: Unknown result type (might be due to invalid IL or missing references)
		if (ImGui.Button(ImU8String.op_Implicit("Export"), default(Vector2)))
		{
			ConfigPreset current = _configPresetsSelector.Current;
			if (current == null)
			{
				Communicator.PrintError("No config preset selected.");
				return;
			}
			ImGui.SetClipboardText(ImU8String.op_Implicit(current.ToBase64String()));
			Communicator.Print("Successfully copied " + current.Name + " to clipboard.");
		}
		if (ImGui.Button(ImU8String.op_Implicit("Check"), default(Vector2)))
		{
			ImGui.OpenPopup(ImU8String.op_Implicit("Config Presets Checker"), (ImGuiPopupFlags)0);
		}
		ImGuiUtil.HoverTooltip("Check what presets are used for items from the auto-gather list", (ImGuiHoveredFlags)0);
		bool flag = true;
		IEndObject val = ImRaii.PopupModal(ImU8String.op_Implicit("Config Presets Checker"), ref flag, (ImGuiWindowFlags)321);
		try
		{
			if (val)
			{
				IEndObject val2 = ImRaii.Table(ImU8String.op_Implicit("Items"), 3, (ImGuiTableFlags)1984);
				try
				{
					ImGui.TableSetupColumn(ImU8String.op_Implicit("Gather List"), (ImGuiTableColumnFlags)0, 0f, 0u);
					ImGui.TableSetupColumn(ImU8String.op_Implicit("Item"), (ImGuiTableColumnFlags)0, 0f, 0u);
					ImGui.TableSetupColumn(ImU8String.op_Implicit("Config Preset"), (ImGuiTableColumnFlags)0, 0f, 0u);
					ImGui.TableHeadersRow();
					IEnumerable<(string, string, Gatherable)> enumerable = from tuple3 in CrystalTypes
						where GatherBuddy.GameData.Gatherables.ContainsKey(tuple3.id)
						select ("", name: tuple3.name, GatherBuddy.GameData.Gatherables[tuple3.id]);
					foreach (var (text, text2, item) in _plugin.AutoGatherListsManager.Lists.Where((AutoGatherList autoGatherList) => autoGatherList.Enabled && !autoGatherList.Fallback).SelectMany((AutoGatherList autoGatherList) => autoGatherList.Items.Select((IGatherable i) => (Name: autoGatherList.Name, i.Name[GatherBuddy.Language], i: i))))
					{
						ImGui.TableNextRow();
						ImGui.TableNextColumn();
						ImGui.Text(ImU8String.op_Implicit(text));
						ImGui.TableNextColumn();
						ImGui.Text(ImU8String.op_Implicit(text2));
						ImGui.TableNextColumn();
						ImGui.Text(ImU8String.op_Implicit(MatchConfigPreset(item).Name));
					}
					foreach (var (text3, text4, item2) in enumerable)
					{
						ImGui.TableNextRow();
						ImGui.TableNextColumn();
						ImGui.Text(ImU8String.op_Implicit(text3));
						ImGui.TableNextColumn();
						ImGui.Text(ImU8String.op_Implicit(text4));
						ImGui.TableNextColumn();
						ImGui.Text(ImU8String.op_Implicit(MatchConfigPreset(item2).Name));
					}
				}
				finally
				{
					((IDisposable)val2)?.Dispose();
				}
				float x = ImGui.CalcTextSize(ImU8String.op_Implicit("Close"), false, -1f).X;
				ImGuiStylePtr style = ImGui.GetStyle();
				float num = x + ((ImGuiStylePtr)(ref style)).FramePadding.X * 2f;
				float num2 = (ImGui.GetContentRegionAvail().X - num) * 0.5f;
				if (num2 > 0f)
				{
					ImGui.SetCursorPosX(ImGui.GetCursorPosX() + num2);
				}
				if (ImGui.Button(ImU8String.op_Implicit("Close"), default(Vector2)))
				{
					ImGui.CloseCurrentPopup();
				}
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
		ImGuiComponents.HelpMarker("Presets are checked against the current target item in order from top to bottom.\nOnly the first matched preset is used, the rest are ignored.\nThe Default preset is always last and is used if no other preset matches the item.");
	}

	private void DrawConfigPreset(ConfigPreset preset, bool isDefault)
	{
		//IL_07e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_008b: Unknown result type (might be due to invalid IL or missing references)
		//IL_081d: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f0: Unknown result type (might be due to invalid IL or missing references)
		//IL_014a: Unknown result type (might be due to invalid IL or missing references)
		//IL_014f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0172: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b5f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b64: Unknown result type (might be due to invalid IL or missing references)
		//IL_086c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0880: Unknown result type (might be due to invalid IL or missing references)
		//IL_0886: Unknown result type (might be due to invalid IL or missing references)
		//IL_018e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0194: Unknown result type (might be due to invalid IL or missing references)
		//IL_01cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_08d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_08e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_08eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bb2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_0efb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0921: Unknown result type (might be due to invalid IL or missing references)
		//IL_0935: Unknown result type (might be due to invalid IL or missing references)
		//IL_093b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0dc5: Unknown result type (might be due to invalid IL or missing references)
		//IL_029a: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ae: Unknown result type (might be due to invalid IL or missing references)
		//IL_02d7: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a07: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a1b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a21: Unknown result type (might be due to invalid IL or missing references)
		//IL_04a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a55: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a5a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a80: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a91: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a97: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_0507: Unknown result type (might be due to invalid IL or missing references)
		//IL_056b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0585: Unknown result type (might be due to invalid IL or missing references)
		//IL_05e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0603: Unknown result type (might be due to invalid IL or missing references)
		//IL_069b: Unknown result type (might be due to invalid IL or missing references)
		//IL_06af: Unknown result type (might be due to invalid IL or missing references)
		//IL_06c9: Unknown result type (might be due to invalid IL or missing references)
		ConfigPresetsSelector configPresetsSelector = _configPresetsSelector;
		ref(bool, bool) configPresetsUIState = ref _configPresetsUIState;
		ImGuiStylePtr style;
		ImU8String val4;
		if (!isDefault)
		{
			if (ImGuiUtil.DrawEditButtonText(0, CheckUnnamed(preset.Name), out string newText, ref configPresetsUIState.Item1, IconButtonSize, SetInputWidth, 64) && newText != CheckUnnamed(preset.Name))
			{
				preset.Name = newText;
				configPresetsSelector.Save();
			}
			bool enabled = preset.Enabled;
			if (ImGui.Checkbox(ImU8String.op_Implicit("Enabled"), ref enabled) && enabled != preset.Enabled)
			{
				preset.Enabled = enabled;
				configPresetsSelector.Save();
			}
			ImGui.Spacing();
			ImGui.Separator();
			ImGui.Spacing();
			bool flag = preset.ItemLevel.UseGlv;
			ImU8String val = ImU8String.op_Implicit("##ConfigPresetListbox");
			style = ImGui.GetStyle();
			IEndObject val2 = ImRaii.ListBox(val, new Vector2(-1.5f * ((ImGuiStylePtr)(ref style)).ItemSpacing.X, ImGui.GetFrameHeightWithSpacing() * 3f + ItemSpacing.Y));
			try
			{
				int min = preset.ItemLevel.Min;
				int max = preset.ItemLevel.Max;
				float setInputWidth = SetInputWidth;
				style = ImGui.GetStyle();
				float nextItemWidth = (setInputWidth - ((ImGuiStylePtr)(ref style)).ItemSpacing.X) / 2f;
				ImGui.SetNextItemWidth(nextItemWidth);
				ImU8String val3 = ImU8String.op_Implicit("##MinItemLvl");
				int num = (flag ? 1000 : 100);
				val4 = default(ImU8String);
				if (ImGui.DragInt(val3, ref min, 0.2f, 1, num, val4, (ImGuiSliderFlags)0))
				{
					configPresetsUIState.Item2 = true;
					preset.ItemLevel.Min = min;
				}
				bool num2 = ImGui.IsItemDeactivatedAfterEdit();
				ImGui.SameLine();
				ImGui.SetNextItemWidth(nextItemWidth);
				ImU8String val5 = ImU8String.op_Implicit("##MaxItemLvl");
				int num3 = (flag ? 1000 : 100);
				val4 = default(ImU8String);
				if (ImGui.DragInt(val5, ref max, 0.2f, 1, num3, val4, (ImGuiSliderFlags)0))
				{
					configPresetsUIState.Item2 = false;
					preset.ItemLevel.Max = max;
				}
				if (num2 || ImGui.IsItemDeactivatedAfterEdit())
				{
					if (preset.ItemLevel.Min > preset.ItemLevel.Max)
					{
						if (configPresetsUIState.Item2)
						{
							preset.ItemLevel.Max = preset.ItemLevel.Min;
						}
						else
						{
							preset.ItemLevel.Min = preset.ItemLevel.Max;
						}
					}
					configPresetsSelector.Save();
				}
				ImGui.SameLine();
				ImGui.TextUnformatted(ImU8String.op_Implicit("Minimum and maximum item"));
				ImGui.SameLine();
				if (ImGui.RadioButton(ImU8String.op_Implicit("level"), !flag))
				{
					flag = false;
				}
				ImGuiUtil.HoverTooltip("Level as shown in the gathering log and the gathering window.", (ImGuiHoveredFlags)0);
				ImGui.SameLine();
				if (ImGui.RadioButton(ImU8String.op_Implicit("glv"), flag))
				{
					flag = true;
				}
				ImGuiUtil.HoverTooltip("Gathering level (hidden stat). Use it to distinguish between different tiers of legendary nodes.", (ImGuiHoveredFlags)0);
				if (flag != preset.ItemLevel.UseGlv)
				{
					if (flag)
					{
						min = GatherBuddy.GameData.Gatherables.Values.Where((Gatherable i) => i.Level >= preset.ItemLevel.Min).Select(delegate(Gatherable i)
						{
							//IL_0001: Unknown result type (might be due to invalid IL or missing references)
							//IL_0006: Unknown result type (might be due to invalid IL or missing references)
							//IL_0009: Unknown result type (might be due to invalid IL or missing references)
							//IL_000e: Unknown result type (might be due to invalid IL or missing references)
							GatheringItem gatheringData = i.GatheringData;
							return (int)((GatheringItem)(ref gatheringData)).GatheringItemLevel.RowId;
						}).DefaultIfEmpty(1000)
							.Min();
						max = GatherBuddy.GameData.Gatherables.Values.Where((Gatherable i) => i.Level <= preset.ItemLevel.Max).Select(delegate(Gatherable i)
						{
							//IL_0001: Unknown result type (might be due to invalid IL or missing references)
							//IL_0006: Unknown result type (might be due to invalid IL or missing references)
							//IL_0009: Unknown result type (might be due to invalid IL or missing references)
							//IL_000e: Unknown result type (might be due to invalid IL or missing references)
							GatheringItem gatheringData = i.GatheringData;
							return (int)((GatheringItem)(ref gatheringData)).GatheringItemLevel.RowId;
						}).DefaultIfEmpty(1)
							.Max();
					}
					else
					{
						min = (from i in GatherBuddy.GameData.Gatherables.Values.Where(delegate(Gatherable i)
							{
								//IL_0001: Unknown result type (might be due to invalid IL or missing references)
								//IL_0006: Unknown result type (might be due to invalid IL or missing references)
								//IL_0009: Unknown result type (might be due to invalid IL or missing references)
								//IL_000e: Unknown result type (might be due to invalid IL or missing references)
								GatheringItem gatheringData = i.GatheringData;
								return ((GatheringItem)(ref gatheringData)).GatheringItemLevel.RowId >= preset.ItemLevel.Min;
							})
							select i.Level).DefaultIfEmpty(100).Min();
						max = (from i in GatherBuddy.GameData.Gatherables.Values.Where(delegate(Gatherable i)
							{
								//IL_0001: Unknown result type (might be due to invalid IL or missing references)
								//IL_0006: Unknown result type (might be due to invalid IL or missing references)
								//IL_0009: Unknown result type (might be due to invalid IL or missing references)
								//IL_000e: Unknown result type (might be due to invalid IL or missing references)
								GatheringItem gatheringData = i.GatheringData;
								return ((GatheringItem)(ref gatheringData)).GatheringItemLevel.RowId <= preset.ItemLevel.Max;
							})
							select i.Level).DefaultIfEmpty(1).Max();
					}
					preset.ItemLevel.UseGlv = flag;
					preset.ItemLevel.Min = min;
					preset.ItemLevel.Max = max;
					configPresetsSelector.Save();
				}
				ImGui.Text(ImU8String.op_Implicit("Node types:"));
				ImGui.SameLine();
				if (ImGuiUtil.Checkbox("Regular", "", preset.NodeType.Regular, delegate(bool x)
				{
					preset.NodeType.Regular = x;
				}, (ImGuiHoveredFlags)0))
				{
					configPresetsSelector.Save();
				}
				ImGui.SameLine(0f, ImGui.CalcTextSize(ImU8String.op_Implicit("Crystals"), false, -1f).X - ImGui.CalcTextSize(ImU8String.op_Implicit("Regular"), false, -1f).X + ItemSpacing.X);
				if (ImGuiUtil.Checkbox("Unspoiled", "", preset.NodeType.Unspoiled, delegate(bool x)
				{
					preset.NodeType.Unspoiled = x;
				}, (ImGuiHoveredFlags)0))
				{
					configPresetsSelector.Save();
				}
				ImGui.SameLine(0f, ImGui.CalcTextSize(ImU8String.op_Implicit("Collectables"), false, -1f).X - ImGui.CalcTextSize(ImU8String.op_Implicit("Unspoiled"), false, -1f).X + ItemSpacing.X);
				if (ImGuiUtil.Checkbox("Legendary", "", preset.NodeType.Legendary, delegate(bool x)
				{
					preset.NodeType.Legendary = x;
				}, (ImGuiHoveredFlags)0))
				{
					configPresetsSelector.Save();
				}
				ImGui.SameLine(0f, ImGui.CalcTextSize(ImU8String.op_Implicit("Gatherables"), false, -1f).X - ImGui.CalcTextSize(ImU8String.op_Implicit("Legendary"), false, -1f).X + ItemSpacing.X);
				if (ImGuiUtil.Checkbox("Ephemeral", "", preset.NodeType.Ephemeral, delegate(bool x)
				{
					preset.NodeType.Ephemeral = x;
				}, (ImGuiHoveredFlags)0))
				{
					configPresetsSelector.Save();
				}
				ImGui.SameLine();
				if (ImGuiUtil.Checkbox("Clouded", "", preset.NodeType.Clouded, delegate(bool x)
				{
					preset.NodeType.Clouded = x;
				}, (ImGuiHoveredFlags)0))
				{
					configPresetsSelector.Save();
				}
				ImGui.Text(ImU8String.op_Implicit("Item types:"));
				ImGui.SameLine(0f, ImGui.CalcTextSize(ImU8String.op_Implicit("Node types:"), false, -1f).X - ImGui.CalcTextSize(ImU8String.op_Implicit("Item types:"), false, -1f).X + ItemSpacing.X);
				if (ImGuiUtil.Checkbox("Crystals", "", preset.ItemType.Crystals, delegate(bool x)
				{
					preset.ItemType.Crystals = x;
				}, (ImGuiHoveredFlags)0))
				{
					configPresetsSelector.Save();
				}
				ImGui.SameLine();
				if (ImGuiUtil.Checkbox("Collectables", "", preset.ItemType.Collectables, delegate(bool x)
				{
					preset.ItemType.Collectables = x;
				}, (ImGuiHoveredFlags)0))
				{
					configPresetsSelector.Save();
				}
				ImGui.SameLine();
				if (ImGuiUtil.Checkbox("Gatherables", "", preset.ItemType.Other, delegate(bool x)
				{
					preset.ItemType.Other = x;
				}, (ImGuiHoveredFlags)0))
				{
					configPresetsSelector.Save();
				}
				ImGui.SameLine();
				if (ImGuiUtil.Checkbox("Fish", "", preset.ItemType.Fish, delegate(bool x)
				{
					preset.ItemType.Fish = x;
				}, (ImGuiHoveredFlags)0))
				{
					configPresetsSelector.Save();
				}
			}
			finally
			{
				((IDisposable)val2)?.Dispose();
			}
		}
		IEndObject val6 = ImRaii.Child(ImU8String.op_Implicit("ConfigPresetSettings"), new Vector2(-1.5f * ItemSpacing.X, 0f - ItemSpacing.Y));
		try
		{
			IEndObject val7 = ImRaii.ItemWidth(SetInputWidth);
			try
			{
				IEndObject val8 = ImRaii.TreeNode(ImU8String.op_Implicit("General Settings"), (ImGuiTreeNodeFlags)2);
				try
				{
					if (val8)
					{
						if (preset.ItemType.Crystals || preset.ItemType.Other)
						{
							int gatherableMinGP = preset.GatherableMinGP;
							ImU8String val9 = ImU8String.op_Implicit("Minimum GP for gathering regular items or crystals");
							val4 = default(ImU8String);
							if (ImGui.DragInt(val9, ref gatherableMinGP, 1f, 0, 2000, val4, (ImGuiSliderFlags)0))
							{
								preset.GatherableMinGP = gatherableMinGP;
							}
							if (ImGui.IsItemDeactivatedAfterEdit())
							{
								configPresetsSelector.Save();
							}
						}
						if (preset.ItemType.Collectables)
						{
							int collectableMinGP = preset.CollectableMinGP;
							ImU8String val10 = ImU8String.op_Implicit("Minimum GP for collecting collectables");
							val4 = default(ImU8String);
							if (ImGui.DragInt(val10, ref collectableMinGP, 1f, 0, 2000, val4, (ImGuiSliderFlags)0))
							{
								preset.CollectableMinGP = collectableMinGP;
							}
							if (ImGui.IsItemDeactivatedAfterEdit())
							{
								configPresetsSelector.Save();
							}
							collectableMinGP = preset.CollectableActionsMinGP;
							ImU8String val11 = ImU8String.op_Implicit("Minimum GP for using actions on collectables");
							val4 = default(ImU8String);
							if (ImGui.DragInt(val11, ref collectableMinGP, 1f, 0, 2000, val4, (ImGuiSliderFlags)0))
							{
								preset.CollectableActionsMinGP = collectableMinGP;
							}
							if (ImGui.IsItemDeactivatedAfterEdit())
							{
								configPresetsSelector.Save();
							}
							ImGui.SameLine();
							if (ImGuiUtil.Checkbox("Always use " + ConcatNames(global::GatherBuddy.AutoGather.AutoGather.Actions.SolidAge), "Use " + ConcatNames(global::GatherBuddy.AutoGather.AutoGather.Actions.SolidAge) + " regardless of starting GP if the target collectability score is reached", preset.CollectableAlwaysUseSolidAge, delegate(bool x)
							{
								preset.CollectableAlwaysUseSolidAge = x;
							}, (ImGuiHoveredFlags)0))
							{
								configPresetsSelector.Save();
							}
							if (ImGuiUtil.Checkbox("Manually set collectability scores", "When disabled, collectability scores will be automatically detected from the game UI.\nWhen enabled, you can manually specify the target and minimum scores below.", preset.CollectableManualScores, delegate(bool x)
							{
								preset.CollectableManualScores = x;
							}, (ImGuiHoveredFlags)0))
							{
								configPresetsSelector.Save();
							}
							if (preset.CollectableManualScores)
							{
								collectableMinGP = preset.CollectableTagetScore;
								ImU8String val12 = ImU8String.op_Implicit("Target collectability score to reach before collecting");
								val4 = default(ImU8String);
								if (ImGui.DragInt(val12, ref collectableMinGP, 1f, 0, 1000, val4, (ImGuiSliderFlags)0))
								{
									preset.CollectableTagetScore = collectableMinGP;
								}
								if (ImGui.IsItemDeactivatedAfterEdit())
								{
									configPresetsSelector.Save();
								}
								collectableMinGP = preset.CollectableMinScore;
								val4 = new ImU8String(88, 1);
								((ImU8String)(ref val4)).AppendLiteral("Minimum collectability score to collect at the last integrity point (set to ");
								((ImU8String)(ref val4)).AppendFormatted<int>(1000);
								((ImU8String)(ref val4)).AppendLiteral(" to disable)");
								if (ImGui.DragInt(val4, ref collectableMinGP, 1f, 0, 1000, default(ImU8String), (ImGuiSliderFlags)0))
								{
									preset.CollectableMinScore = collectableMinGP;
								}
								if (ImGui.IsItemDeactivatedAfterEdit())
								{
									configPresetsSelector.Save();
								}
							}
						}
						if (ImGuiUtil.Checkbox("Automatically decide what actions to use", "This setting works differently depending on item or node type.\nFor collectables: the usual collectable rotation is used with all actions enabled.\nFor unspoiled and legendary nodes: actions are chosen to maximise the yield.\nFor regular nodes: actions are chosen to maximise the yield per GP spent.\n", preset.ChooseBestActionsAutomatically, delegate(bool x)
						{
							preset.ChooseBestActionsAutomatically = x;
						}, (ImGuiHoveredFlags)0))
						{
							configPresetsSelector.Save();
						}
						if (preset.ChooseBestActionsAutomatically && preset.NodeType.Regular && ImGuiUtil.Checkbox("Hold off spending GP until a node with the best bonuses", "This setting is for regular nodes only. When enabled, GP would be kept for nodes with bonuses\nthat would give the best possible yield per GP spent. Make sure that nodes with +2 integrity,\n+3 yield, and +100% boon chance hidden bonuses do exist, and you can meet their requirements.\nIt is ignored if " + ConcatNames(global::GatherBuddy.AutoGather.AutoGather.Actions.Bountiful) + " gives +3 bonus, because nothing can beat that.\nNot recommended if you have the Revisit trait (level 91+).", preset.SpendGPOnBestNodesOnly, delegate(bool x)
						{
							preset.SpendGPOnBestNodesOnly = x;
						}, (ImGuiHoveredFlags)0))
						{
							configPresetsSelector.Save();
						}
					}
				}
				finally
				{
					((IDisposable)val8)?.Dispose();
				}
				float setInputWidth2 = SetInputWidth;
				style = ImGui.GetStyle();
				IEndObject val13 = ImRaii.ItemWidth(setInputWidth2 - ((ImGuiStylePtr)(ref style)).IndentSpacing);
				try
				{
					if ((preset.ItemType.Crystals || preset.ItemType.Other) && !preset.ChooseBestActionsAutomatically)
					{
						IEndObject val14 = ImRaii.TreeNode(ImU8String.op_Implicit("Gathering Actions"), (ImGuiTreeNodeFlags)2);
						try
						{
							if (val14)
							{
								DrawActionConfig(ConcatNames(global::GatherBuddy.AutoGather.AutoGather.Actions.Bountiful), preset.GatherableActions.Bountiful, configPresetsSelector.Save);
								DrawActionConfig(ConcatNames(global::GatherBuddy.AutoGather.AutoGather.Actions.Yield1), preset.GatherableActions.Yield1, configPresetsSelector.Save);
								DrawActionConfig(ConcatNames(global::GatherBuddy.AutoGather.AutoGather.Actions.Yield2), preset.GatherableActions.Yield2, configPresetsSelector.Save);
								DrawActionConfig(ConcatNames(global::GatherBuddy.AutoGather.AutoGather.Actions.SolidAge), preset.GatherableActions.SolidAge, configPresetsSelector.Save);
								DrawActionConfig(ConcatNames(global::GatherBuddy.AutoGather.AutoGather.Actions.Gift1), preset.GatherableActions.Gift1, configPresetsSelector.Save);
								DrawActionConfig(ConcatNames(global::GatherBuddy.AutoGather.AutoGather.Actions.Gift2), preset.GatherableActions.Gift2, configPresetsSelector.Save);
								DrawActionConfig(ConcatNames(global::GatherBuddy.AutoGather.AutoGather.Actions.Tidings), preset.GatherableActions.Tidings, configPresetsSelector.Save);
								if (preset.ItemType.Crystals)
								{
									DrawActionConfig(global::GatherBuddy.AutoGather.AutoGather.Actions.TwelvesBounty.Names.Botanist, preset.GatherableActions.TwelvesBounty, configPresetsSelector.Save);
									DrawActionConfig(global::GatherBuddy.AutoGather.AutoGather.Actions.GivingLand.Names.Botanist, preset.GatherableActions.GivingLand, configPresetsSelector.Save);
								}
							}
						}
						finally
						{
							((IDisposable)val14)?.Dispose();
						}
					}
					if (preset.ItemType.Collectables && !preset.ChooseBestActionsAutomatically)
					{
						IEndObject val15 = ImRaii.TreeNode(ImU8String.op_Implicit("Collectable Actions"), (ImGuiTreeNodeFlags)2);
						try
						{
							if (val15)
							{
								DrawActionConfig(global::GatherBuddy.AutoGather.AutoGather.Actions.Scour.Names.Botanist, preset.CollectableActions.Scour, configPresetsSelector.Save);
								DrawActionConfig(global::GatherBuddy.AutoGather.AutoGather.Actions.Brazen.Names.Botanist, preset.CollectableActions.Brazen, configPresetsSelector.Save);
								DrawActionConfig(global::GatherBuddy.AutoGather.AutoGather.Actions.Meticulous.Names.Botanist, preset.CollectableActions.Meticulous, configPresetsSelector.Save);
								DrawActionConfig(global::GatherBuddy.AutoGather.AutoGather.Actions.Scrutiny.Names.Botanist, preset.CollectableActions.Scrutiny, configPresetsSelector.Save);
								DrawActionConfig(ConcatNames(global::GatherBuddy.AutoGather.AutoGather.Actions.SolidAge), preset.CollectableActions.SolidAge, configPresetsSelector.Save);
							}
						}
						finally
						{
							((IDisposable)val15)?.Dispose();
						}
					}
					IEndObject val16 = ImRaii.TreeNode(ImU8String.op_Implicit("Consumables"), (ImGuiTreeNodeFlags)2);
					try
					{
						if (val16)
						{
							DrawActionConfig("Cordial", preset.Consumables.Cordial, configPresetsSelector.Save, global::GatherBuddy.AutoGather.AutoGather.PossibleCordials);
							DrawActionConfig("Food", preset.Consumables.Food, configPresetsSelector.Save, global::GatherBuddy.AutoGather.AutoGather.PossibleFoods, hideGP: true);
							DrawActionConfig("Potion", preset.Consumables.Potion, configPresetsSelector.Save, global::GatherBuddy.AutoGather.AutoGather.PossiblePotions, hideGP: true);
							DrawActionConfig("Manual", preset.Consumables.Manual, configPresetsSelector.Save, global::GatherBuddy.AutoGather.AutoGather.PossibleManuals, hideGP: true);
							DrawActionConfig("Squadron Manual", preset.Consumables.SquadronManual, configPresetsSelector.Save, global::GatherBuddy.AutoGather.AutoGather.PossibleSquadronManuals, hideGP: true);
							DrawActionConfig("Squadron Pass", preset.Consumables.SquadronPass, configPresetsSelector.Save, global::GatherBuddy.AutoGather.AutoGather.PossibleSquadronPasses, hideGP: true);
						}
					}
					finally
					{
						((IDisposable)val16)?.Dispose();
					}
				}
				finally
				{
					((IDisposable)val13)?.Dispose();
				}
			}
			finally
			{
				((IDisposable)val7)?.Dispose();
			}
		}
		finally
		{
			((IDisposable)val6)?.Dispose();
		}
		static string ConcatNames(global::GatherBuddy.AutoGather.AutoGather.Actions.BaseAction action)
		{
			return action.Names.Miner + " / " + action.Names.Botanist;
		}
	}

	private void DrawActionConfig(string name, ConfigPreset.ActionConfig action, Action save, IEnumerable<Item>? items = null, bool hideGP = false)
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_0102: Unknown result type (might be due to invalid IL or missing references)
		//IL_0116: Unknown result type (might be due to invalid IL or missing references)
		//IL_011c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0244: Unknown result type (might be due to invalid IL or missing references)
		//IL_0255: Unknown result type (might be due to invalid IL or missing references)
		//IL_025b: Unknown result type (might be due to invalid IL or missing references)
		//IL_014f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0163: Unknown result type (might be due to invalid IL or missing references)
		//IL_0169: Unknown result type (might be due to invalid IL or missing references)
		//IL_0358: Unknown result type (might be due to invalid IL or missing references)
		//IL_0369: Unknown result type (might be due to invalid IL or missing references)
		//IL_036f: Unknown result type (might be due to invalid IL or missing references)
		//IL_028a: Unknown result type (might be due to invalid IL or missing references)
		//IL_029b: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a1: Unknown result type (might be due to invalid IL or missing references)
		//IL_03b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_0417: Unknown result type (might be due to invalid IL or missing references)
		//IL_0428: Unknown result type (might be due to invalid IL or missing references)
		//IL_042e: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_0209: Unknown result type (might be due to invalid IL or missing references)
		//IL_0308: Unknown result type (might be due to invalid IL or missing references)
		//IL_030d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0325: Unknown result type (might be due to invalid IL or missing references)
		//IL_05ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_05b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_05cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_05d0: Unknown result type (might be due to invalid IL or missing references)
		//IL_05ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_067a: Unknown result type (might be due to invalid IL or missing references)
		IEndObject val = ImRaii.TreeNode(ImU8String.op_Implicit(name));
		try
		{
			if (!val)
			{
				return;
			}
			ref(bool, bool) configPresetsUIState = ref _configPresetsUIState;
			float setInputWidth = SetInputWidth;
			ImGuiStylePtr style = ImGui.GetStyle();
			float nextItemWidth = (setInputWidth - ((ImGuiStylePtr)(ref style)).ItemSpacing.X) / 2f;
			if (ImGuiUtil.Checkbox("Enabled", "", action.Enabled, delegate(bool x)
			{
				action.Enabled = x;
			}, (ImGuiHoveredFlags)0))
			{
				save();
			}
			if (!action.Enabled)
			{
				return;
			}
			ConfigPreset.ActionConfigIntegrity action2 = action as ConfigPreset.ActionConfigIntegrity;
			if ((object)action2 != null && ImGuiUtil.Checkbox("Use only on first step", "Use only if no items have been gathered from the node yet", action2.FirstStepOnly, delegate(bool x)
			{
				action2.FirstStepOnly = x;
			}, (ImGuiHoveredFlags)0))
			{
				save();
			}
			ImU8String val3;
			if (!hideGP)
			{
				int minGP = action.MinGP;
				int maxGP = action.MaxGP;
				ImGui.SetNextItemWidth(nextItemWidth);
				ImU8String val2 = ImU8String.op_Implicit("##MinGP");
				val3 = default(ImU8String);
				if (ImGui.DragInt(val2, ref minGP, 1f, 0, 2000, val3, (ImGuiSliderFlags)0))
				{
					configPresetsUIState.Item2 = true;
					action.MinGP = minGP;
				}
				bool num = ImGui.IsItemDeactivatedAfterEdit();
				ImGui.SameLine();
				ImGui.SetNextItemWidth(nextItemWidth);
				ImU8String val4 = ImU8String.op_Implicit("##MaxGP");
				val3 = default(ImU8String);
				if (ImGui.DragInt(val4, ref maxGP, 1f, 0, 2000, val3, (ImGuiSliderFlags)0))
				{
					configPresetsUIState.Item2 = false;
					action.MaxGP = maxGP;
				}
				if (num || ImGui.IsItemDeactivatedAfterEdit())
				{
					if (action.MinGP > action.MaxGP)
					{
						if (configPresetsUIState.Item2)
						{
							action.MaxGP = action.MinGP;
						}
						else
						{
							action.MinGP = action.MaxGP;
						}
					}
					save();
				}
				style = ImGui.GetStyle();
				ImGui.SameLine(0f, ((ImGuiStylePtr)(ref style)).ItemInnerSpacing.X);
				ImGui.TextUnformatted(ImU8String.op_Implicit("Minimum and maximum GP"));
			}
			if (action is ConfigPreset.ActionConfigBoon { MinBoonChance: var minBoonChance, MaxBoonChance: var maxBoonChance } actionConfigBoon)
			{
				ImGui.SetNextItemWidth(nextItemWidth);
				ImU8String val5 = ImU8String.op_Implicit("##MinBoonChance");
				val3 = default(ImU8String);
				if (ImGui.DragInt(val5, ref minBoonChance, 0.2f, 0, 100, val3, (ImGuiSliderFlags)0))
				{
					configPresetsUIState.Item2 = true;
					actionConfigBoon.MinBoonChance = minBoonChance;
				}
				bool num2 = ImGui.IsItemDeactivatedAfterEdit();
				ImGui.SameLine();
				ImGui.SetNextItemWidth(nextItemWidth);
				ImU8String val6 = ImU8String.op_Implicit("##MaxBoonChance");
				val3 = default(ImU8String);
				if (ImGui.DragInt(val6, ref maxBoonChance, 0.2f, 0, 100, val3, (ImGuiSliderFlags)0))
				{
					configPresetsUIState.Item2 = false;
					actionConfigBoon.MaxBoonChance = maxBoonChance;
				}
				if (num2 || ImGui.IsItemDeactivatedAfterEdit())
				{
					if (actionConfigBoon.MinBoonChance > actionConfigBoon.MaxBoonChance)
					{
						if (configPresetsUIState.Item2)
						{
							actionConfigBoon.MaxBoonChance = actionConfigBoon.MinBoonChance;
						}
						else
						{
							actionConfigBoon.MinBoonChance = actionConfigBoon.MaxBoonChance;
						}
					}
					save();
				}
				style = ImGui.GetStyle();
				ImGui.SameLine(0f, ((ImGuiStylePtr)(ref style)).ItemInnerSpacing.X);
				ImGui.TextUnformatted(ImU8String.op_Implicit("Minimum and maximum boon chance"));
			}
			if (action is ConfigPreset.ActionConfigIntegrity { MinIntegrity: var minIntegrity } actionConfigIntegrity)
			{
				ImGui.SetNextItemWidth(SetInputWidth);
				ImU8String val7 = ImU8String.op_Implicit("Minimum initial node integrity");
				val3 = default(ImU8String);
				if (ImGui.DragInt(val7, ref minIntegrity, 0.1f, 1, 10, val3, (ImGuiSliderFlags)0))
				{
					actionConfigIntegrity.MinIntegrity = minIntegrity;
				}
				if (ImGui.IsItemDeactivatedAfterEdit())
				{
					save();
				}
			}
			if (action is ConfigPreset.ActionConfigYieldBonus { MinYieldBonus: var minYieldBonus } actionConfigYieldBonus)
			{
				ImGui.SetNextItemWidth(SetInputWidth);
				ImU8String val8 = ImU8String.op_Implicit("Minimum yield bonus");
				val3 = default(ImU8String);
				if (ImGui.DragInt(val8, ref minYieldBonus, 0.1f, 1, 3, val3, (ImGuiSliderFlags)0))
				{
					actionConfigYieldBonus.MinYieldBonus = minYieldBonus;
				}
				if (ImGui.IsItemDeactivatedAfterEdit())
				{
					save();
				}
			}
			if (action is ConfigPreset.ActionConfigYieldTotal { MinYieldTotal: var minYieldTotal } actionConfigYieldTotal)
			{
				ImGui.SetNextItemWidth(SetInputWidth);
				ImU8String val9 = ImU8String.op_Implicit("Minimum total yield");
				val3 = default(ImU8String);
				if (ImGui.DragInt(val9, ref minYieldTotal, 0.1f, 1, 30, val3, (ImGuiSliderFlags)0))
				{
					actionConfigYieldTotal.MinYieldTotal = minYieldTotal;
				}
				if (ImGui.IsItemDeactivatedAfterEdit())
				{
					save();
				}
			}
			ConfigPreset.ActionConfigConsumable action7 = action as ConfigPreset.ActionConfigConsumable;
			if ((object)action7 == null || items == null)
			{
				return;
			}
			List<(string, uint, int)> list = (from x in (from x in items.SelectMany((Item item) => new(Item, uint, bool)[2]
					{
						(item, ((Item)(ref item)).RowId, false),
						(item, ((Item)(ref item)).RowId + 1000000, true)
					})
					where !x.isHq || ((Item)(ref x.item)).CanBeHq
					select x).Select<(Item, uint, bool), (string, uint, int)>(delegate((Item item, uint rowid, bool isHq) x)
				{
					//IL_0010: Unknown result type (might be due to invalid IL or missing references)
					//IL_0015: Unknown result type (might be due to invalid IL or missing references)
					ReadOnlySeString itemName = ItemUtil.GetItemName(x.rowid, true, (ClientLanguage?)null);
					return (name: ((ReadOnlySeString)(ref itemName)).ExtractText(), rowid: x.rowid, count: global::GatherBuddy.AutoGather.AutoGather.GetInventoryItemCount(x.rowid));
				})
				where !string.IsNullOrEmpty(x.name)
				orderby x.count == 0, x.name
				select x).Select<(string, uint, int), (string, uint, int)>(delegate((string name, uint rowid, int count) x)
			{
				(string, uint, int) result = x;
				result.Item1 = $"{x.name} ({x.count})";
				return ((string name, uint rowid, int count))result;
			}).ToList();
			string text = ((action7.ItemId != 0) ? list.FirstOrDefault<(string, uint, int)>(((string name, uint rowid, int count) x) => x.rowid == action7.ItemId).Item1 : null) ?? string.Empty;
			val3 = new ImU8String(7, 1);
			((ImU8String)(ref val3)).AppendLiteral("Select ");
			((ImU8String)(ref val3)).AppendFormatted<string>(name.ToLower());
			IEndObject val10 = ImRaii.Combo(val3, ImU8String.op_Implicit(text));
			try
			{
				if (!IEndObject.op_True(val10))
				{
					return;
				}
				if (ImGui.Selectable(ImU8String.op_Implicit(string.Empty), action7.ItemId == 0, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					action7.ItemId = 0u;
					save();
				}
				bool? flag = null;
				foreach (var item in list)
				{
					var (text2, num3, _) = item;
					if (item.Item3 != 0)
					{
						flag = true;
					}
					else if (flag == true)
					{
						ImGui.Separator();
						flag = false;
					}
					if (ImGui.Selectable(ImU8String.op_Implicit(text2), action7.ItemId == num3, (ImGuiSelectableFlags)0, default(Vector2)))
					{
						action7.ItemId = num3;
						save();
					}
				}
			}
			finally
			{
				((IDisposable)val10)?.Dispose();
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private void DrawConfigTab()
	{
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_027c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		//IL_006f: Unknown result type (might be due to invalid IL or missing references)
		//IL_041b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0291: Unknown result type (might be due to invalid IL or missing references)
		//IL_0299: Unknown result type (might be due to invalid IL or missing references)
		//IL_029f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00db: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_05c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0430: Unknown result type (might be due to invalid IL or missing references)
		//IL_0438: Unknown result type (might be due to invalid IL or missing references)
		//IL_043e: Unknown result type (might be due to invalid IL or missing references)
		//IL_02de: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_014d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0155: Unknown result type (might be due to invalid IL or missing references)
		//IL_015b: Unknown result type (might be due to invalid IL or missing references)
		//IL_047e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0486: Unknown result type (might be due to invalid IL or missing references)
		//IL_048c: Unknown result type (might be due to invalid IL or missing references)
		//IL_039a: Unknown result type (might be due to invalid IL or missing references)
		//IL_03a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_03a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0200: Unknown result type (might be due to invalid IL or missing references)
		//IL_0208: Unknown result type (might be due to invalid IL or missing references)
		//IL_020e: Unknown result type (might be due to invalid IL or missing references)
		//IL_04e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_04f2: Unknown result type (might be due to invalid IL or missing references)
		//IL_03d3: Unknown result type (might be due to invalid IL or missing references)
		//IL_03db: Unknown result type (might be due to invalid IL or missing references)
		//IL_03e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_051d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0525: Unknown result type (might be due to invalid IL or missing references)
		//IL_052b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0579: Unknown result type (might be due to invalid IL or missing references)
		//IL_0581: Unknown result type (might be due to invalid IL or missing references)
		//IL_0587: Unknown result type (might be due to invalid IL or missing references)
		//IL_0260: Unknown result type (might be due to invalid IL or missing references)
		using (ImRaii.PushId("Config"))
		{
			using ImRaii.IEndObject endObject = ImRaii.TabItem("Config");
			ImGuiUtil.HoverTooltip("Set up your very own GatherBuddy to your meticulous specifications.\nIf you treat him well, he might even become a real boy.", (ImGuiHoveredFlags)0);
			if (!endObject)
			{
				return;
			}
			using ImRaii.IEndObject endObject2 = ImRaii.Child("ConfigTab");
			if (!endObject2)
			{
				return;
			}
			if (ImGui.CollapsingHeader(ImU8String.op_Implicit("Auto-Gather"), (ImGuiTreeNodeFlags)0))
			{
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("General##autoGeneral"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					AutoGatherUI.DrawMountSelector();
					ConfigFunctions.DrawMountUpDistance();
					ConfigFunctions.DrawLandingDistance();
					ConfigFunctions.DrawMoveWhileMounting();
					ConfigFunctions.DrawHonkModeBox();
					if (GatherBuddy.Config.AutoGatherConfig.HonkMode)
					{
						ConfigFunctions.DrawHonkVolumeSlider();
					}
					ConfigFunctions.DrawCheckRetainersBox();
					ConfigFunctions.DrawTeleportToNextNodeBox();
					ConfigFunctions.DrawGoHomeBox();
					ConfigFunctions.DrawUseGivingLandOnCooldown();
					ConfigFunctions.DrawUseSkillsForFallabckBox();
					ConfigFunctions.DrawAbandonNodesBox();
					ConfigFunctions.DrawAlwaysMapsBox();
					ImGui.TreePop();
				}
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("Fishing"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					ConfigFunctions.DrawUseExistingAutoHookPresetsBox();
					ConfigFunctions.DrawFishingSpotMinutes();
					ConfigFunctions.DrawFishCollectionBox();
					ConfigFunctions.DrawAutoCollectablesFishingBox();
					ConfigFunctions.DrawDeferRepairDuringFishingBuffsBox();
					ConfigFunctions.DrawDeferReductionDuringFishingBuffsBox();
					ConfigFunctions.DrawDeferMateriaExtractionDuringFishingBuffsBox();
					ConfigFunctions.DrawFishingCordialConfig();
					ConfigFunctions.DrawFishingConsumablesConfig();
					ConfigFunctions.DrawUseHookTimersBox();
					ConfigFunctions.DrawUsePatienceBox();
					ConfigFunctions.DrawPrizeCatchConfig();
					ConfigFunctions.DrawChumConfig();
					ConfigFunctions.DrawSurfaceSlapConfig();
					ConfigFunctions.DrawIdenticalCastConfig();
					ConfigFunctions.DrawAmbitiousLureConfig();
					ConfigFunctions.DrawModestLureConfig();
					ConfigFunctions.DrawManualPresetGenerator();
					ImGui.TreePop();
				}
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("Advanced"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					ConfigFunctions.DrawRepairBox();
					if (GatherBuddy.Config.AutoGatherConfig.DoRepair)
					{
						ConfigFunctions.DrawRepairThreshold();
					}
					ConfigFunctions.DrawMaterialExtraction();
					ConfigFunctions.DrawAetherialReduction();
					ConfigFunctions.DrawAlwaysReduceAllItemsBox();
					ConfigFunctions.DrawAutoretainerBox();
					if (GatherBuddy.Config.AutoGatherConfig.AutoRetainerMultiMode)
					{
						ConfigFunctions.DrawAutoretainerThreshold();
						ConfigFunctions.DrawAutoretainerTimedNodeDelayBox();
					}
					ConfigFunctions.DrawDiademAutoAetherCannonBox();
					ConfigFunctions.DrawDiademWindmireJumps();
					ConfigFunctions.DrawDiademFarmCloudedNodes();
					ConfigFunctions.DrawSortingMethodCombo();
					ConfigFunctions.DrawLifestreamCommandTextInput();
					ConfigFunctions.DrawAntiStuckCooldown();
					ConfigFunctions.DrawStuckThreshold();
					ConfigFunctions.DrawTimedNodePrecog();
					ConfigFunctions.DrawExecutionDelay();
					ConfigFunctions.DrawAutoGatherBox();
					ConfigFunctions.DrawUseFlagBox();
					ConfigFunctions.DrawUseNavigationBox();
					ConfigFunctions.DrawForceWalkingBox();
					ConfigFunctions.DrawDisableRandomLandingPositionsBox();
					ImGui.TreePop();
				}
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("Collectable"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					ConfigFunctions.DrawCollectableAutoTurninBox();
					if (GatherBuddy.Config.CollectableConfig.AutoTurnInCollectables)
					{
						ConfigFunctions.DrawCollectableThreshold();
					}
					ConfigFunctions.DrawBuyAfterEachCollectBox();
					if (GatherBuddy.Config.CollectableConfig.BuyAfterEachCollect)
					{
						ConfigFunctions.DrawScripReserveAmount();
					}
					ImGui.Spacing();
					ImGui.Separator();
					ImGui.Spacing();
					if (ImGui.CollapsingHeader(ImU8String.op_Implicit("Scrip Shop Purchase List"), (ImGuiTreeNodeFlags)0))
					{
						ConfigFunctions.DrawScripShopItemManager();
					}
					ImGui.TreePop();
				}
			}
			if (ImGui.CollapsingHeader(ImU8String.op_Implicit("General"), (ImGuiTreeNodeFlags)0))
			{
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("Gather Command"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					ConfigFunctions.DrawPreferredJobSelect();
					ConfigFunctions.DrawGearChangeBox();
					ConfigFunctions.DrawTeleportBox();
					ConfigFunctions.DrawMapOpenBox();
					ConfigFunctions.DrawPlaceMarkerBox();
					ConfigFunctions.DrawPlaceWaymarkBox();
					ConfigFunctions.DrawAetherytePreference();
					ConfigFunctions.DrawSkipTeleportBox();
					ConfigFunctions.DrawContextMenuBox();
					ImGui.TreePop();
				}
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("Set Names"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					ConfigFunctions.DrawSetInput("Miner", GatherBuddy.Config.MinerSetName, delegate(string s)
					{
						GatherBuddy.Config.MinerSetName = s;
					});
					ConfigFunctions.DrawSetInput("Botanist", GatherBuddy.Config.BotanistSetName, delegate(string s)
					{
						GatherBuddy.Config.BotanistSetName = s;
					});
					ConfigFunctions.DrawSetInput("Fisher", GatherBuddy.Config.FisherSetName, delegate(string s)
					{
						GatherBuddy.Config.FisherSetName = s;
					});
					ImGui.TreePop();
				}
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("Alarms"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					ConfigFunctions.DrawAlarmToggle();
					ConfigFunctions.DrawAlarmsInDutyToggle();
					ConfigFunctions.DrawAlarmsOnlyWhenLoggedInToggle();
					ConfigFunctions.DrawWeatherAlarmPicker();
					ConfigFunctions.DrawHourAlarmPicker();
					ImGui.TreePop();
				}
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("Messages"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					ConfigFunctions.DrawPrintTypeSelector();
					ConfigFunctions.DrawErrorTypeSelector();
					ConfigFunctions.DrawMapMarkerPrintBox();
					ConfigFunctions.DrawPrintUptimesBox();
					ConfigFunctions.DrawPrintClipboardBox();
					ConfigFunctions.DrawAlarmFormatInput();
					ConfigFunctions.DrawIdentifiedGatherableFormatInput();
					ImGui.TreePop();
				}
				ImGui.NewLine();
			}
			if (ImGui.CollapsingHeader(ImU8String.op_Implicit("Interface"), (ImGuiTreeNodeFlags)0))
			{
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("Config Window"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					ConfigFunctions._base = this;
					ConfigFunctions.DrawOpenOnStartBox();
					ConfigFunctions.DrawRespectEscapeBox();
					ConfigFunctions.DrawLockPositionBox();
					ConfigFunctions.DrawLockResizeBox();
					ConfigFunctions.DrawWeatherTabNamesBox();
					ConfigFunctions.DrawShowStatusLineBox();
					ConfigFunctions.DrawHideClippyBox();
					ConfigFunctions.DrawMainInterfaceHotkeyInput();
					ImGui.TreePop();
				}
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("Fish Timer"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					ConfigFunctions.DrawKeepRecordsBox();
					ConfigFunctions.DrawShowLocalTimeInRecordsBox();
					ConfigFunctions.DrawFishTimerBox();
					ConfigFunctions.DrawFishTimerEditBox();
					ConfigFunctions.DrawFishTimerClickthroughBox();
					ConfigFunctions.DrawFishTimerHideBox();
					ConfigFunctions.DrawFishTimerHideBox2();
					ConfigFunctions.DrawFishTimerUptimesBox();
					ConfigFunctions.DrawFishTimerScale();
					ConfigFunctions.DrawFishTimerIntervals();
					ConfigFunctions.DrawFishTimerIntervalsRounding();
					ConfigFunctions.DrawHideFishPopupBox();
					ConfigFunctions.DrawCollectableHintPopupBox();
					ConfigFunctions.DrawDoubleHookHintPopupBox();
					ImGui.TreePop();
				}
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("Fish Stats [Testing]"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					ConfigFunctions.DrawEnableFishStats();
					ConfigFunctions.DrawEnableReportTime();
					ConfigFunctions.DrawEnableReportSize();
					ConfigFunctions.DrawEnableReportMulti();
					ConfigFunctions.DrawEnableGraphs();
					ImGui.TreePop();
				}
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("Gather Window"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					ConfigFunctions.DrawShowGatherWindowBox();
					ConfigFunctions.DrawGatherWindowAnchorBox();
					ConfigFunctions.DrawGatherWindowTimersBox();
					ConfigFunctions.DrawGatherWindowAlarmsBox();
					ConfigFunctions.DrawSortGatherWindowBox();
					ConfigFunctions.DrawGatherWindowShowOnlyAvailableBox();
					ConfigFunctions.DrawHideGatherWindowCompletedItemsBox();
					ConfigFunctions.DrawHideGatherWindowInDutyBox();
					ConfigFunctions.DrawGatherWindowHoldKey();
					ConfigFunctions.DrawGatherWindowLockBox();
					ConfigFunctions.DrawGatherWindowHotkeyInput();
					ConfigFunctions.DrawGatherWindowDeleteModifierInput();
					ImGui.TreePop();
				}
				if (ImGui.TreeNodeEx(ImU8String.op_Implicit("Spearfishing Helper"), (ImGuiTreeNodeFlags)0, default(ImU8String)))
				{
					ConfigFunctions.DrawSpearfishHelperBox();
					ConfigFunctions.DrawSpearfishNamesBox();
					ConfigFunctions.DrawSpearfishSpeedBox();
					ConfigFunctions.DrawAvailableSpearfishBox();
					ConfigFunctions.DrawSpearfishIconsAsTextBox();
					ConfigFunctions.DrawSpearfishCenterLineBox();
					ConfigFunctions.DrawSpearfishFishNameFixed();
					ConfigFunctions.DrawSpearfishFishNamePercentage();
					ImGui.TreePop();
				}
				ImGui.NewLine();
			}
			if (!ImGui.CollapsingHeader(ImU8String.op_Implicit("Colors"), (ImGuiTreeNodeFlags)0))
			{
				return;
			}
			ColorId[] values = Enum.GetValues<ColorId>();
			foreach (ColorId color in values)
			{
				(uint DefaultColor, string Name, string Description) tuple = color.Data();
				uint item = tuple.DefaultColor;
				string item2 = tuple.Name;
				string item3 = tuple.Description;
				uint value;
				uint currentColor = (GatherBuddy.Config.Colors.TryGetValue(color, out value) ? value : item);
				if (Widget.ColorPicker(item2, item3, currentColor, delegate(uint c)
				{
					GatherBuddy.Config.Colors[color] = c;
				}, item))
				{
					GatherBuddy.Config.Save();
				}
			}
			ImGui.NewLine();
			if (Widget.PaletteColorPicker("Names in Chat", Vector2.One * ImGui.GetFrameHeight(), GatherBuddy.Config.SeColorNames, 504, Configuration.ForegroundColors, out var newColorIdx))
			{
				GatherBuddy.Config.SeColorNames = newColorIdx;
			}
			if (Widget.PaletteColorPicker("Commands in Chat", Vector2.One * ImGui.GetFrameHeight(), GatherBuddy.Config.SeColorCommands, 31, Configuration.ForegroundColors, out newColorIdx))
			{
				GatherBuddy.Config.SeColorCommands = newColorIdx;
			}
			if (Widget.PaletteColorPicker("Arguments in Chat", Vector2.One * ImGui.GetFrameHeight(), GatherBuddy.Config.SeColorArguments, 546, Configuration.ForegroundColors, out newColorIdx))
			{
				GatherBuddy.Config.SeColorArguments = newColorIdx;
			}
			if (Widget.PaletteColorPicker("Alarm Message in Chat", Vector2.One * ImGui.GetFrameHeight(), GatherBuddy.Config.SeColorAlarm, 518, Configuration.ForegroundColors, out newColorIdx))
			{
				GatherBuddy.Config.SeColorAlarm = newColorIdx;
			}
			ImGui.NewLine();
		}
	}

	private void DrawAddAlarm(IGatherable item)
	{
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_0105: Unknown result type (might be due to invalid IL or missing references)
		if (item.InternalLocationId <= 0)
		{
			return;
		}
		AlarmGroup alarmGroup = _alarmCache.Selector.EnsureCurrent();
		if (ImGui.Selectable(ImU8String.op_Implicit("Add to Alarm Preset"), false, (ImGuiSelectableFlags)0, default(Vector2)))
		{
			if (alarmGroup == null)
			{
				_plugin.AlarmManager.AddGroup(new AlarmGroup
				{
					Description = "Automatically generated from context menu.",
					Enabled = true,
					Alarms = new List<Alarm>
					{
						new Alarm(item)
						{
							Enabled = true
						}
					}
				});
				alarmGroup = _alarmCache.Selector.EnsureCurrent();
			}
			else
			{
				_plugin.AlarmManager.AddAlarm(alarmGroup, new Alarm(item));
			}
		}
		if (ImGui.IsItemHovered())
		{
			ImU8String tooltip = default(ImU8String);
			((ImU8String)(ref tooltip))._002Ector(8, 2);
			((ImU8String)(ref tooltip)).AppendLiteral("Add ");
			((ImU8String)(ref tooltip)).AppendFormatted<string>(item.Name[GatherBuddy.Language]);
			((ImU8String)(ref tooltip)).AppendLiteral(" to ");
			((ImU8String)(ref tooltip)).AppendFormatted<string>((alarmGroup == null) ? "a new alarm preset." : CheckUnnamed(alarmGroup.Name));
			ImGui.SetTooltip(tooltip);
		}
	}

	private void DrawAddToGatherGroup(IGatherable item)
	{
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
		TimedGroup timedGroup = _gatherGroupCache.Selector.EnsureCurrent();
		using ImRaii.Color color = ImRaii.PushColor((ImGuiCol)0, ColorId.DisabledText.Value(), timedGroup == null);
		if (ImGui.Selectable(ImU8String.op_Implicit("Add to Gather Group"), false, (ImGuiSelectableFlags)0, default(Vector2)) && timedGroup != null && _plugin.GatherGroupManager.ChangeGroupNode(timedGroup, timedGroup.Nodes.Count, item, null, null, null, delete: false))
		{
			_plugin.GatherGroupManager.Save();
		}
		color.Pop();
		if (ImGui.IsItemHovered())
		{
			ImGui.SetTooltip(ImU8String.op_Implicit((timedGroup == null) ? "Requires a Gather Group to be setup and selected." : ("Add " + item.Name[GatherBuddy.Language] + " to " + timedGroup.Name)));
		}
	}

	private void DrawAddGatherWindow(IGatherable item)
	{
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d9: Unknown result type (might be due to invalid IL or missing references)
		GatherWindowPreset gatherWindowPreset = _gatherWindowCache.Selector.EnsureCurrent();
		if (ImGui.Selectable(ImU8String.op_Implicit("Add to Gather Window Preset"), false, (ImGuiSelectableFlags)0, default(Vector2)))
		{
			if (gatherWindowPreset == null)
			{
				_plugin.GatherWindowManager.AddPreset(new GatherWindowPreset
				{
					Enabled = true,
					Items = new List<IGatherable> { item },
					Description = "Automatically generated from context menu."
				});
			}
			else
			{
				_plugin.GatherWindowManager.AddItem(gatherWindowPreset, item);
			}
		}
		if (ImGui.IsItemHovered())
		{
			ImU8String tooltip = default(ImU8String);
			((ImU8String)(ref tooltip))._002Ector(8, 2);
			((ImU8String)(ref tooltip)).AppendLiteral("Add ");
			((ImU8String)(ref tooltip)).AppendFormatted<string>(item.Name[GatherBuddy.Language]);
			((ImU8String)(ref tooltip)).AppendLiteral(" to ");
			((ImU8String)(ref tooltip)).AppendFormatted<string>((gatherWindowPreset == null) ? "a new gather window preset." : CheckUnnamed(gatherWindowPreset.Name));
			ImGui.SetTooltip(tooltip);
		}
	}

	private static string TeamCraftAddressEnd(string type, uint id)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Expected I4, but got Unknown
		ClientLanguage language = GatherBuddy.Language;
		string value = (int)language switch
		{
			1 => "en", 
			2 => "de", 
			3 => "fr", 
			0 => "ja", 
			_ => "en", 
		};
		return $"db/{value}/{type}/{id}";
	}

	private static string TeamCraftAddressEnd(FishingSpot s)
	{
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		if (!s.Spearfishing)
		{
			return TeamCraftAddressEnd("fishing-spot", s.Id);
		}
		SpearfishingNotebook value = s.SpearfishingSpotData.Value;
		return TeamCraftAddressEnd("spearfishing-spot", ((SpearfishingNotebook)(ref value)).GatheringPointBase.RowId);
	}

	private static string GarlandToolsItemAddress(uint itemId)
	{
		return $"https://www.garlandtools.org/db/#item/{itemId}";
	}

	private static void DrawOpenInGarlandTools(uint itemId)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		if (itemId == 0 || !ImGui.Selectable(ImU8String.op_Implicit("Open in GarlandTools"), false, (ImGuiSelectableFlags)0, default(Vector2)))
		{
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(GarlandToolsItemAddress(itemId))
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(29, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Could not open GarlandTools:\n");
				builder.AppendFormatted(ex.Message);
			}
			log.Error(builder);
		}
	}

	private static void DrawOpenInTeamCraft(uint itemId)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		if (itemId != 0)
		{
			if (ImGui.Selectable(ImU8String.op_Implicit("Open in TeamCraft (Browser)"), false, (ImGuiSelectableFlags)0, default(Vector2)))
			{
				OpenInTeamCraftWeb(TeamCraftAddressEnd("item", itemId));
			}
			if (ImGui.Selectable(ImU8String.op_Implicit("Open in TeamCraft (App)"), false, (ImGuiSelectableFlags)0, default(Vector2)))
			{
				OpenInTeamCraftLocal(TeamCraftAddressEnd("item", itemId));
			}
		}
	}

	private static void OpenInTeamCraftWeb(string addressEnd)
	{
		Process.Start(new ProcessStartInfo("https://ffxivteamcraft.com/" + addressEnd)
		{
			UseShellExecute = true
		});
	}

	private static void OpenInTeamCraftLocal(string addressEnd)
	{
		Task.Run(delegate
		{
			try
			{
				using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "http://localhost:14500/" + addressEnd);
				using (GatherBuddy.HttpClient.Send(request))
				{
				}
			}
			catch
			{
				try
				{
					if (Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ffxiv-teamcraft")))
					{
						Process.Start(new ProcessStartInfo("teamcraft:///" + addressEnd)
						{
							UseShellExecute = true
						});
					}
				}
				catch
				{
					GatherBuddy.Log.Error("Could not open local teamcraft.");
				}
			}
		});
	}

	private static void DrawOpenInTeamCraft(FishingSpot fs)
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		if (fs.Id != 0)
		{
			if (ImGui.Selectable(ImU8String.op_Implicit("Open in TeamCraft (Browser)"), false, (ImGuiSelectableFlags)0, default(Vector2)))
			{
				OpenInTeamCraftWeb(TeamCraftAddressEnd(fs));
			}
			if (ImGui.Selectable(ImU8String.op_Implicit("Open in TeamCraft (App)"), false, (ImGuiSelectableFlags)0, default(Vector2)))
			{
				OpenInTeamCraftLocal(TeamCraftAddressEnd(fs));
			}
		}
	}

	public void CreateContextMenu(IGatherable item)
	{
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_006a: Unknown result type (might be due to invalid IL or missing references)
		if (ImGui.IsItemClicked((ImGuiMouseButton)1))
		{
			ImGui.OpenPopup(ImU8String.op_Implicit(item.Name[GatherBuddy.Language]), (ImGuiPopupFlags)0);
		}
		using ImRaii.IEndObject endObject = ImRaii.Popup(item.Name[GatherBuddy.Language]);
		if (!(!endObject))
		{
			DrawAddAlarm(item);
			DrawAddToGatherGroup(item);
			DrawAddGatherWindow(item);
			DrawAddToAutoGather(item);
			if (ImGui.Selectable(ImU8String.op_Implicit("Create Link"), false, (ImGuiSelectableFlags)0, default(Vector2)))
			{
				Communicator.Print(SeString.CreateItemLink(item.ItemId, (ItemKind)0, (string)null));
			}
			DrawOpenInGarlandTools(item.ItemId);
			DrawOpenInTeamCraft(item.ItemId);
		}
	}

	private void DrawAddToAutoGather(IGatherable item)
	{
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_0071: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		AutoGatherList selected = _autoGatherListsCache.Selector.Selected;
		if (ImGui.Selectable(ImU8String.op_Implicit("Add to Auto-Gather List"), false, (ImGuiSelectableFlags)0, default(Vector2)))
		{
			if (selected == null)
			{
				CreateAndAddPreset(item);
			}
			else
			{
				_plugin.AutoGatherListsManager.AddItem(selected, item);
			}
		}
		if (ImGui.IsItemHovered())
		{
			ImU8String tooltip = default(ImU8String);
			((ImU8String)(ref tooltip))._002Ector(8, 2);
			((ImU8String)(ref tooltip)).AppendLiteral("Add ");
			((ImU8String)(ref tooltip)).AppendFormatted<string>(item.Name[GatherBuddy.Language]);
			((ImU8String)(ref tooltip)).AppendLiteral(" to ");
			((ImU8String)(ref tooltip)).AppendFormatted<string>((selected == null) ? "a new gather window preset." : CheckUnnamed(selected.Name));
			ImGui.SetTooltip(tooltip);
		}
	}

	private static AutoGatherList CreateAndAddPreset(IGatherable item)
	{
		AutoGatherList autoGatherList = new AutoGatherList
		{
			Enabled = true,
			Description = "Automatically generated from context menu.",
			Name = "From Gatherables List"
		};
		autoGatherList.Add(item);
		_plugin.AutoGatherListsManager.AddList(autoGatherList);
		return autoGatherList;
	}

	public static void CreateGatherWindowContextMenu(IGatherable item, bool clicked)
	{
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		if (clicked)
		{
			ImGui.OpenPopup(ImU8String.op_Implicit(item.Name[GatherBuddy.Language]), (ImGuiPopupFlags)0);
		}
		using ImRaii.IEndObject endObject = ImRaii.Popup(item.Name[GatherBuddy.Language]);
		if (!(!endObject))
		{
			if (ImGui.Selectable(ImU8String.op_Implicit("Create Link"), false, (ImGuiSelectableFlags)0, default(Vector2)))
			{
				Communicator.Print(SeString.CreateItemLink(item.ItemId, (ItemKind)0, (string)null));
			}
			DrawOpenInGarlandTools(item.ItemId);
			DrawOpenInTeamCraft(item.ItemId);
		}
	}

	public static void CreateContextMenu(Bait bait)
	{
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		if (bait.Id == 0)
		{
			return;
		}
		if (ImGui.IsItemClicked((ImGuiMouseButton)1))
		{
			ImGui.OpenPopup(ImU8String.op_Implicit(bait.Name), (ImGuiPopupFlags)0);
		}
		using ImRaii.IEndObject endObject = ImRaii.Popup(bait.Name);
		if (!(!endObject))
		{
			if (ImGui.Selectable(ImU8String.op_Implicit("Create Link"), false, (ImGuiSelectableFlags)0, default(Vector2)))
			{
				Communicator.Print(SeString.CreateItemLink(bait.Id, (ItemKind)0, (string)null));
			}
			DrawOpenInGarlandTools(bait.Id);
			DrawOpenInTeamCraft(bait.Id);
		}
	}

	public static void CreateContextMenu(FishingSpot? spot)
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		if (spot == null)
		{
			return;
		}
		if (ImGui.IsItemClicked((ImGuiMouseButton)1))
		{
			ImGui.OpenPopup(ImU8String.op_Implicit(spot.Name), (ImGuiPopupFlags)0);
		}
		using ImRaii.IEndObject endObject = ImRaii.Popup(spot.Name);
		if (!(!endObject))
		{
			DrawOpenInTeamCraft(spot);
		}
	}

	public Interface(GatherBuddy plugin)
		: base((GatherBuddy.Version.Length > 0) ? ("GatherBuddy Reborn v" + GatherBuddy.Version + "###GatherBuddyMain") : "GatherBuddy Reborn")
	{
		_plugin = plugin;
		_gatherGroupCache = new GatherGroupCache(_plugin.GatherGroupManager);
		_autoGatherListsCache = new AutoGatherListsCache();
		_gatherWindowCache = new GatherWindowCache();
		_locationTable = new LocationTable();
		_alarmCache = new AlarmCache(_plugin.AlarmManager);
		_recordTable = new RecordTable();
		((Window)this).IsOpen = GatherBuddy.Config.OpenOnStart;
		UpdateFlags();
	}

	public override void PreDraw()
	{
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		SetupValues();
		Vector2 vector = new Vector2(700f, 17f * ImGui.GetTextLineHeightWithSpacing());
		ImGuiIOPtr iO = ImGui.GetIO();
		Vector2 vector2 = new Vector2(2800f, ((ImGuiIOPtr)(ref iO)).DisplaySize.Y * 15f / 16f);
		ImGui.SetNextWindowSizeConstraints(vector, vector2);
	}

	public override void Draw()
	{
		DrawHeader();
		using ImRaii.IEndObject endObject = ImRaii.TabBar("ConfigTabs###GatherBuddyConfigTabs", (ImGuiTabBarFlags)1);
		if (!(!endObject))
		{
			DrawItemTab();
			DrawFishTab();
			DrawWeatherTab();
			DrawAlarmTab();
			DrawGatherGroupTab();
			DrawGatherWindowTab();
			DrawAutoGatherTab();
			DrawConfigTab();
			DrawConfigPresetsTab();
			DrawLocationsTab();
			DrawRecordTab();
			DrawStatsPageTab();
			DrawDebugTab();
		}
	}

	public void UpdateFlags()
	{
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		if (GatherBuddy.Config.MainWindowLockPosition)
		{
			((Window)this).Flags = (ImGuiWindowFlags)(((Window)this).Flags | 4);
		}
		else
		{
			((Window)this).Flags = (ImGuiWindowFlags)(((Window)this).Flags & -5);
		}
		if (GatherBuddy.Config.MainWindowLockResize)
		{
			((Window)this).Flags = (ImGuiWindowFlags)(((Window)this).Flags | 2);
		}
		else
		{
			((Window)this).Flags = (ImGuiWindowFlags)(((Window)this).Flags & -3);
		}
	}

	public override void PreOpenCheck()
	{
		if (!(_earliestKeyboardToggle > GatherBuddy.Time.ServerTime) && global::GatherBuddy.Plugin.Functions.CheckKeyState(GatherBuddy.Config.MainInterfaceHotkey, noKey: false))
		{
			_earliestKeyboardToggle = GatherBuddy.Time.ServerTime.AddMilliseconds(500L);
			((Window)this).IsOpen = !((Window)this).IsOpen;
		}
	}

	public void Dispose()
	{
		_headerCache.Dispose();
		_weatherTable.Dispose();
		_itemTable.Dispose();
		_autoGatherListsCache.Dispose();
	}

	[GeneratedRegex("(?<Name>.*) \\((?<Id>\\d{5})\\)$", RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.7603")]
	private static Regex CosmicMissionRegex()
	{
		return _003CRegexGenerator_g_003EF26DD0CAF62D6E73D36746A1A38F883F75DF90E3A0D11825F7FF84BC6976BA8C4__CosmicMissionRegex_1.Instance;
	}

	private static void DrawDebugAetheryte(Aetheryte a)
	{
		ImGuiUtil.DrawTableColumn(a.Id.ToString());
		ImGuiUtil.DrawTableColumn(a.Name);
		ImGuiUtil.DrawTableColumn(a.Territory.Name);
		ImGuiUtil.DrawTableColumn($"{a.XCoord}-{a.YCoord}");
		ImGuiUtil.DrawTableColumn($"{a.XStream}-{a.YStream}-{a.Plane}");
	}

	private static void DrawDebugTerritory(Territory t)
	{
		ImGuiUtil.DrawTableColumn(t.Id.ToString());
		ImGuiUtil.DrawTableColumn(t.Name);
		ImGuiUtil.DrawTableColumn(t.SizeFactor.ToString(CultureInfo.InvariantCulture));
		ImGuiUtil.DrawTableColumn(t.WeatherRates.Rates.Length.ToString());
		ImGuiUtil.DrawTableColumn(string.Join(", ", t.WeatherRates.Rates.Select(((global::GatherBuddy.Structs.Weather Weather, byte CumulativeRate) r) => $"{r.Weather.Name} ({r.Weather.Id})")));
	}

	private static void DrawDebugBait(Bait b)
	{
		ImGuiUtil.DrawTableColumn(b.Id.ToString());
		ImGuiUtil.DrawTableColumn(b.Name);
	}

	private static void DrawGatherableDebug(Gatherable g)
	{
		ImGuiUtil.DrawTableColumn(g.ItemId.ToString());
		ImGuiUtil.DrawTableColumn(g.GatheringId.ToString());
		ImGuiUtil.DrawTableColumn(g.Name.English);
		ImGuiUtil.DrawTableColumn(g.LevelString());
		ImGuiUtil.DrawTableColumn(g.NodeList.Count.ToString());
	}

	private static void DrawGatheringNodeDebug(GatheringNode n)
	{
		ImGuiUtil.DrawTableColumn(n.Id.ToString());
		ImGuiUtil.DrawTableColumn(n.Name);
		ImGuiUtil.DrawTableColumn(n.GatheringType.ToString());
		ImGuiUtil.DrawTableColumn(n.Level.ToString());
		ImGuiUtil.DrawTableColumn(n.NodeType.ToString());
		ImGuiUtil.DrawTableColumn($"{n.Territory.Name} ({n.Territory.Id})");
		ImGuiUtil.DrawTableColumn($"{n.IntegralXCoord}-{n.IntegralYCoord}");
		ImGuiUtil.DrawTableColumn(n.ClosestAetheryte?.Name ?? "Unknown");
		ImGuiUtil.DrawTableColumn(n.Folklore);
		ImGuiUtil.DrawTableColumn(n.Times.PrintHours(simple: true));
		ImGuiUtil.DrawTableColumn(n.PrintItems("|", (ClientLanguage)1));
		ImGuiUtil.DrawTableColumn(ToCoordString(n.WorldPositions));
	}

	private static string ToCoordString(Dictionary<uint, List<Vector3>> worldCoords)
	{
		string text = string.Empty;
		foreach (KeyValuePair<uint, List<Vector3>> worldCoord in worldCoords)
		{
			worldCoord.Deconstruct(out var key, out var value);
			uint value2 = key;
			List<Vector3> values = value;
			text += $"{value2}: {string.Join('|', values)} ";
		}
		return text;
	}

	private static void DrawFishDebug(Fish f)
	{
		ImGuiUtil.DrawTableColumn(f.ItemId.ToString());
		ImGuiUtil.DrawTableColumn($"{f.FishId}{(f.IsSpearFish ? " (sf)" : "")}");
		ImGuiUtil.DrawTableColumn(f.Name.English);
		ImGuiUtil.DrawTableColumn(f.FishRestrictions.ToString());
		ImGuiUtil.DrawTableColumn(f.Folklore);
		ImGuiUtil.DrawTableColumn(f.InLog.ToString());
		ImGuiUtil.DrawTableColumn(f.IsBigFish.ToString());
		ImGuiUtil.DrawTableColumn(string.Join('|', f.FishingSpots.Select((FishingSpot s) => s.Name)));
	}

	private static bool ArePositionsIdentical(Vector3 pos1, Vector3 pos2)
	{
		if (System.Math.Abs(pos1.X - pos2.X) < 1f && System.Math.Abs(pos1.Y - pos2.Y) < 1f)
		{
			return System.Math.Abs(pos1.Z - pos2.Z) < 1f;
		}
		return false;
	}

	private void DrawFishingSpotDebug(FishingSpot s)
	{
		//IL_01f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_01fd: Unknown result type (might be due to invalid IL or missing references)
		if (_fishingSpotDataCounts == null)
		{
			_fishingSpotDataCounts = (from r in _plugin.FishRecorder.RemoteRecords
				where r.PositionDataValid
				group r by r.SpotId).ToDictionary((IGrouping<ushort, FishRecord> g) => g.Key, (IGrouping<ushort, FishRecord> g) => g.Select((FishRecord r) => r.Position).Distinct(new Vector3Comparer()).Count());
		}
		ImGuiUtil.DrawTableColumn($"{s.Id}{(s.Spearfishing ? " (sf)" : "")}");
		ImGuiUtil.DrawTableColumn(s.Name);
		ImGuiUtil.DrawTableColumn(_fishingSpotDataCounts.GetValueOrDefault((ushort)s.Id, 0).ToString());
		ImGuiUtil.DrawTableColumn($"{s.Territory.Name} ({s.Territory.Id})");
		ImGuiUtil.DrawTableColumn(s.ClosestAetheryte?.Name ?? "Unknown");
		ImGuiUtil.DrawTableColumn($"{(float)s.IntegralXCoord / 100f:00.00}-{(float)s.IntegralYCoord / 100f:00.00}");
		DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(0, 1);
		SpearfishingNotebook? spearfishingSpotData = s.SpearfishingSpotData;
		int value;
		if (!spearfishingSpotData.HasValue)
		{
			value = 0;
		}
		else
		{
			SpearfishingNotebook valueOrDefault = spearfishingSpotData.GetValueOrDefault();
			value = (((SpearfishingNotebook)(ref valueOrDefault)).IsShadowNode ? 1 : 0);
		}
		defaultInterpolatedStringHandler.AppendFormatted((byte)value != 0);
		ImGuiUtil.DrawTableColumn(defaultInterpolatedStringHandler.ToStringAndClear());
		ImGuiUtil.DrawTableColumn(string.Join('|', s.Items.Select((Fish fish) => fish.Name)));
	}

	private static void PrintNode<T>(PatriciaTrie<T>.Node node)
	{
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		string text = node.TotalWord.ToString();
		if (text.Length == 0)
		{
			text = "Root";
		}
		if (node.Children.Count == 0)
		{
			ImGui.Text(ImU8String.op_Implicit(text));
		}
		else
		{
			if (!ImGui.TreeNodeEx(ImU8String.op_Implicit(text), (ImGuiTreeNodeFlags)0, default(ImU8String)))
			{
				return;
			}
			foreach (PatriciaTrie<T>.Node child in node.Children)
			{
				PrintNode(child);
			}
			ImGui.TreePop();
		}
	}

	private void DrawDebugButtons()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Unknown result type (might be due to invalid IL or missing references)
		//IL_0128: Unknown result type (might be due to invalid IL or missing references)
		//IL_025a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0280: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_02cc: Unknown result type (might be due to invalid IL or missing references)
		if (!ImGui.CollapsingHeader(ImU8String.op_Implicit("Debug"), (ImGuiTreeNodeFlags)0))
		{
			return;
		}
		if (ImGui.Button(ImU8String.op_Implicit("Set Weather Dirty"), default(Vector2)))
		{
			_weatherTable.SetDirty();
		}
		if (ImGui.Button(ImU8String.op_Implicit("Set Locations Dirty"), default(Vector2)))
		{
			GatherBuddy.UptimeManager.ResetLocations();
		}
		if (ImGui.Button(ImU8String.op_Implicit("Populate Diadem List"), default(Vector2)))
		{
			IEnumerable<Gatherable> enumerable = GatherBuddy.GameData.Gatherables.Values.Where((Gatherable g) => g.Name[(ClientLanguage)1].Contains("Grade 4 Skybuilder", StringComparison.InvariantCultureIgnoreCase));
			AutoGatherList autoGatherList = new AutoGatherList
			{
				Name = "Diadem Debug",
				Description = "Debug list for diadem gatherables"
			};
			foreach (Gatherable item in enumerable)
			{
				autoGatherList.Add(item);
				autoGatherList.SetQuantity(item, 1000u);
			}
			_plugin.AutoGatherListsManager.AddList(autoGatherList);
		}
		if (ImGui.Button(ImU8String.op_Implicit("Test Enhanced Weather"), default(Vector2)))
		{
			byte currentWeatherWithDebug = EnhancedCurrentWeather.GetCurrentWeatherWithDebug();
			byte b = GatherBuddy.CurrentWeather?.Current ?? 0;
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			bool isEnabled;
			Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(37, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[Weather Test] Enhanced: ");
				builder.AppendFormatted(currentWeatherWithDebug);
				builder.AppendLiteral(", Original: ");
				builder.AppendFormatted(b);
			}
			logger.Information(builder);
			if (GatherBuddy.GameData.Weathers.TryGetValue(currentWeatherWithDebug, out var value))
			{
				log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.InformationInterpolatedStringHandler builder2 = new Logger.InformationInterpolatedStringHandler(38, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("[Weather Test] Enhanced Weather Name: ");
					builder2.AppendFormatted(value.Name);
				}
				logger2.Information(builder2);
			}
			if (GatherBuddy.GameData.Weathers.TryGetValue(b, out var value2))
			{
				log = GatherBuddy.Log;
				Logger logger3 = log;
				Logger.InformationInterpolatedStringHandler builder3 = new Logger.InformationInterpolatedStringHandler(38, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder3.AppendLiteral("[Weather Test] Original Weather Name: ");
					builder3.AppendFormatted(value2.Name);
				}
				logger3.Information(builder3);
			}
		}
		IDalamudTextureWrap val = default(IDalamudTextureWrap);
		Exception ex = default(Exception);
		if (FishTimerWindow.CollectableIcon.TryGetWrap(ref val, ref ex))
		{
			ImGui.Image(val.Handle, val.Size);
		}
		ImGui.SameLine();
		IDalamudTextureWrap val2 = default(IDalamudTextureWrap);
		if (FishTimerWindow.DoubleHookIcon.TryGetWrap(ref val2, ref ex))
		{
			ImGui.Image(val2.Handle, val2.Size);
		}
		ImGui.SameLine();
		IDalamudTextureWrap val3 = default(IDalamudTextureWrap);
		if (FishTimerWindow.TripleHookIcon.TryGetWrap(ref val3, ref ex))
		{
			ImGui.Image(val3.Handle, val3.Size);
		}
		ImGui.SameLine();
		IDalamudTextureWrap val4 = default(IDalamudTextureWrap);
		if (FishTimerWindow.QuadHookIcon.TryGetWrap(ref val4, ref ex))
		{
			ImGui.Image(val4.Handle, val4.Size);
		}
	}

	private unsafe static void DrawDebugTime()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		if (!ImGui.CollapsingHeader(ImU8String.op_Implicit("Time"), (ImGuiTreeNodeFlags)0))
		{
			return;
		}
		using ImRaii.IEndObject endObject = ImRaii.Table("##Times", 2);
		if (!(!endObject))
		{
			Framework* ptr = Framework.Instance();
			ImGuiUtil.DrawTableColumn("Framework Timestamp");
			ImGuiUtil.DrawTableColumn((ptr == null) ? "NULL" : ((TimePoint)(&((Framework)ptr).UtcTime)).Timestamp.ToString());
			ImGuiUtil.DrawTableColumn("Framework Eorzea");
			ImGuiUtil.DrawTableColumn((ptr == null) ? "NULL" : ((ClientTime)(&((Framework)ptr).ClientTime)).EorzeaTime.ToString());
			ImGuiUtil.DrawTableColumn("Framework Func");
			ImGuiUtil.DrawTableColumn(Framework.GetServerTime().ToString());
			ImGuiUtil.DrawTableColumn("DateTimeOffset");
			ImGuiUtil.DrawTableColumn(DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
			ImGuiUtil.DrawTableColumn("GatherBuddy TimeStamp");
			ImGuiUtil.DrawTableColumn(GatherBuddy.Time.ServerTime.Time.ToString());
			ImGuiUtil.DrawTableColumn("GatherBuddy EorzeaTime");
			ImGuiUtil.DrawTableColumn(GatherBuddy.Time.EorzeaTime.Time.ToString());
			ImGuiUtil.DrawTableColumn("Current Computed Weather");
			ImGuiUtil.DrawTableColumn((Dalamud.ClientState.TerritoryType != 0) ? GatherBuddy.WeatherManager.FindLastCurrentNextWeather(Dalamud.ClientState.TerritoryType).Current.Name : "None");
			ImGuiUtil.DrawTableColumn("Current True Weather");
			ImGuiUtil.DrawTableColumn((Dalamud.ClientState.TerritoryType != 0 && GatherBuddy.CurrentWeather != null && GatherBuddy.GameData.Weathers.TryGetValue(GatherBuddy.CurrentWeather.Current, out var value)) ? value.Name : "None");
			ImGuiUtil.DrawTableColumn("Enhanced Weather (ClientStructs)");
			byte currentWeatherId = EnhancedCurrentWeather.GetCurrentWeatherId();
			ImGuiUtil.DrawTableColumn((Dalamud.ClientState.TerritoryType != 0 && GatherBuddy.GameData.Weathers.TryGetValue(currentWeatherId, out var value2)) ? $"{value2.Name} ({currentWeatherId})" : $"None ({currentWeatherId})");
		}
	}

	private unsafe static void DrawDebugFishingState()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_04f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_04fe: Unknown result type (might be due to invalid IL or missing references)
		if (!ImGui.CollapsingHeader(ImU8String.op_Implicit("Fishing State"), (ImGuiTreeNodeFlags)0))
		{
			return;
		}
		ImU8String val = default(ImU8String);
		((ImU8String)(ref val))._002Ector(28, 1);
		((ImU8String)(ref val)).AppendLiteral("Remote Task State (Upload): ");
		((ImU8String)(ref val)).AppendFormatted<TaskStatus>(_plugin.FishRecorder.RemoteRecordsUploadTask.Status);
		ImGui.Text(val);
		if (ImGui.Button(ImU8String.op_Implicit("Force Cancellation"), default(Vector2)))
		{
			_plugin.FishRecorder.StopRemoteRecordsRequests();
		}
		using ImRaii.IEndObject endObject = ImRaii.Table("##Framework", 2);
		if (!endObject)
		{
			return;
		}
		ImGuiUtil.DrawTableColumn("Current Save Changes");
		ImGuiUtil.DrawTableColumn(_plugin.FishRecorder.Changes.ToString());
		ImGuiUtil.DrawTableColumn("Next Timed Save");
		ImGuiUtil.DrawTableColumn((_plugin.FishRecorder.SaveTime == TimeStamp.MaxValue) ? "Never" : TimeInterval.DurationString(_plugin.FishRecorder.SaveTime, TimeStamp.UtcNow, shortString: false));
		ImGuiUtil.DrawTableColumn("UiState Address");
		ImGuiUtil.DrawTableColumn($"{UIState.Instance():X}");
		ImGuiUtil.DrawTableColumn("Event Framework Address");
		ImGuiUtil.DrawTableColumn(((IntPtr)GatherBuddy.EventFramework.Address).ToString("X"));
		ImGuiUtil.DrawTableColumn("Fishing Manager Address");
		ImGuiUtil.DrawTableColumn($"0x{GatherBuddy.EventFramework.FishingManager:X}");
		ImGuiUtil.DrawTableColumn("Fishing State");
		ImGuiUtil.DrawTableColumn(GatherBuddy.EventFramework.FishingState.ToString());
		ImGuiUtil.DrawTableColumn("Num SwimBait");
		ImGuiUtil.DrawTableColumn(GatherBuddy.EventFramework.NumSwimBait.ToString());
		ImGuiUtil.DrawTableColumn("Selected SwimBait");
		ImGuiUtil.DrawTableColumn(GatherBuddy.EventFramework.CurrentSwimBait?.ToString() ?? "NULL");
		ImGuiUtil.DrawTableColumn("SwimBait 1");
		ImGuiUtil.DrawTableColumn(GatherBuddy.EventFramework.SwimBait(0)?.ToString() ?? "NULL");
		ImGuiUtil.DrawTableColumn("SwimBait 2");
		ImGuiUtil.DrawTableColumn(GatherBuddy.EventFramework.SwimBait(1)?.ToString() ?? "NULL");
		ImGuiUtil.DrawTableColumn("SwimBait 3");
		ImGuiUtil.DrawTableColumn(GatherBuddy.EventFramework.SwimBait(2)?.ToString() ?? "NULL");
		ImGuiUtil.DrawTableColumn("Bite Type Address");
		ImGuiUtil.DrawTableColumn(((IntPtr)GatherBuddy.TugType.Address).ToString("X"));
		ImGuiUtil.DrawTableColumn("Bite Type");
		ImGuiUtil.DrawTableColumn(GatherBuddy.TugType.Bite.ToString());
		FishRecord record = _plugin.FishRecorder.Record;
		ImGuiUtil.DrawTableColumn("Last Fishing State");
		ImGuiUtil.DrawTableColumn(_plugin.FishRecorder.LastState.ToString());
		ImGuiUtil.DrawTableColumn("Current Step");
		ImGuiUtil.DrawTableColumn(_plugin.FishRecorder.Step.ToString());
		ImGuiUtil.DrawTableColumn("Gathering");
		ImGuiUtil.DrawTableColumn(record.Gathering.ToString());
		ImGuiUtil.DrawTableColumn("Perception");
		ImGuiUtil.DrawTableColumn(record.Perception.ToString());
		ImGuiUtil.DrawTableColumn("Start Time");
		ImGuiUtil.DrawTableColumn(((long)record.TimeStamp / 1000).ToString());
		ImGuiUtil.DrawTableColumn("Current Spot");
		ImGuiUtil.DrawTableColumn($"{record.FishingSpot?.Name ?? "Unknown"} ({record.FishingSpot?.Id ?? 0})");
		System.Text.RegularExpressions.Group obj = CosmicMissionRegex().Match(record.FishingSpot?.Name ?? string.Empty).Groups["Id"];
		if (obj != null && obj.Success)
		{
			string value = obj.Value;
			if (value != null)
			{
				uint num = uint.Parse(value);
				WKSMissionUnit val2 = default(WKSMissionUnit);
				if (Dalamud.GameData.GetExcelSheet<WKSMissionUnit>((ClientLanguage?)null, (string)null).TryGetRow(num, ref val2))
				{
					ImGuiUtil.DrawTableColumn("Current Mission");
					DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(3, 2);
					ReadOnlySeString name = ((WKSMissionUnit)(ref val2)).Name;
					defaultInterpolatedStringHandler.AppendFormatted(((ReadOnlySeString)(ref name)).ExtractText());
					defaultInterpolatedStringHandler.AppendLiteral(" (");
					defaultInterpolatedStringHandler.AppendFormatted(num);
					defaultInterpolatedStringHandler.AppendLiteral(")");
					ImGuiUtil.DrawTableColumn(defaultInterpolatedStringHandler.ToStringAndClear());
				}
			}
		}
		ImGuiUtil.DrawTableColumn("Selected Bait");
		uint current = GatherBuddy.CurrentBait.Current;
		ImGuiUtil.DrawTableColumn($"{GatherBuddy.GameData.Bait.GetValueOrDefault(current, Bait.Unknown).Name} ({current})");
		ImGuiUtil.DrawTableColumn("Current Bait");
		ImGuiUtil.DrawTableColumn($"{record.Bait.Name} ({record.Bait.Id})");
		ImGuiUtil.DrawTableColumn("Duration");
		ImGuiUtil.DrawTableColumn(_plugin.FishRecorder.Timer.ElapsedMilliseconds.ToString());
		ImGuiUtil.DrawTableColumn("BiteType");
		ImGuiUtil.DrawTableColumn(record.Tug.ToString());
		ImGuiUtil.DrawTableColumn("HookSet");
		ImGuiUtil.DrawTableColumn(record.Hook.ToString());
		ImGuiUtil.DrawTableColumn("Last Catch");
		ImGuiUtil.DrawTableColumn($"{_plugin.FishRecorder.LastCatch?.Name[(ClientLanguage)1] ?? "None"} ({_plugin.FishRecorder.LastCatch?.ItemId ?? 0} - {_plugin.FishRecorder.LastCatch?.FishId ?? 0})");
		ImGuiUtil.DrawTableColumn("Current Catch");
		ImGuiUtil.DrawTableColumn($"{record.Catch?.Name[(ClientLanguage)1] ?? "None"} ({record.Catch?.ItemId ?? 0} - {record.Catch?.FishId ?? 0}) - of size {(float)(int)record.Size / 10f} times {record.Amount}");
		Effects[] values = Enum.GetValues<Effects>();
		for (int i = 0; i < values.Length; i++)
		{
			Effects effects = values[i];
			ImGuiUtil.DrawTableColumn(effects.ToString());
			ImGuiUtil.DrawTableColumn(record.Flags.HasFlag(effects).ToString());
		}
	}

	private void DrawDebugFishingTimes()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0134: Unknown result type (might be due to invalid IL or missing references)
		if (!ImGui.CollapsingHeader(ImU8String.op_Implicit("Fishing Times"), (ImGuiTreeNodeFlags)0))
		{
			return;
		}
		using ImRaii.IEndObject endObject = ImRaii.Table("##Fishing Times", 6);
		if (!endObject)
		{
			return;
		}
		foreach (KeyValuePair<uint, FishRecordTimes> time in _plugin.FishRecorder.Times)
		{
			time.Deconstruct(out var key, out var value);
			uint key2 = key;
			FishRecordTimes fishRecordTimes = value;
			ImGuiUtil.DrawTableColumn(GatherBuddy.GameData.Fishes[key2].Name[(ClientLanguage)1]);
			ImGuiUtil.DrawTableColumn("Overall");
			ImGuiUtil.DrawTableColumn(fishRecordTimes.All.Min.ToString());
			ImGuiUtil.DrawTableColumn(fishRecordTimes.All.Max.ToString());
			ImGuiUtil.DrawTableColumn(fishRecordTimes.All.MinChum.ToString());
			ImGuiUtil.DrawTableColumn(fishRecordTimes.All.MaxChum.ToString());
			foreach (KeyValuePair<uint, FishRecordTimes.Times> datum in fishRecordTimes.Data)
			{
				datum.Deconstruct(out key, out var value2);
				uint key3 = key;
				FishRecordTimes.Times times = value2;
				Bait value3;
				Bait obj = (GatherBuddy.GameData.Bait.TryGetValue(key3, out value3) ? value3 : new Bait(GatherBuddy.GameData.Fishes[key2].ItemData));
				ImGui.TableNextColumn();
				ImGuiUtil.DrawTableColumn(obj.Name);
				ImGuiUtil.DrawTableColumn(times.Min.ToString());
				ImGuiUtil.DrawTableColumn(times.Max.ToString());
				ImGuiUtil.DrawTableColumn(times.MinChum.ToString());
				ImGuiUtil.DrawTableColumn(times.MaxChum.ToString());
			}
		}
	}

	private static void DrawUptimeManagerTable()
	{
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		ImU8String val = default(ImU8String);
		((ImU8String)(ref val))._002Ector(10, 1);
		((ImU8String)(ref val)).AppendLiteral("Uptimes (");
		((ImU8String)(ref val)).AppendFormatted<int>(GatherBuddy.GameData.TimedGatherables);
		((ImU8String)(ref val)).AppendLiteral(")");
		if (!ImGui.CollapsingHeader(val, (ImGuiTreeNodeFlags)0))
		{
			return;
		}
		using ImRaii.IEndObject endObject = ImRaii.Table("##Uptimes", 6, (ImGuiTableFlags)8256);
		if (!endObject)
		{
			return;
		}
		ImmutableArray<Gatherable>.Enumerator enumerator = GatherBuddy.GameData.Gatherables.Values.GetEnumerator();
		while (enumerator.MoveNext())
		{
			Gatherable current = enumerator.Current;
			if (current.InternalLocationId == 0)
			{
				continue;
			}
			ImGuiUtil.DrawTableColumn(System.Math.Abs(current.InternalLocationId).ToString("0000"));
			ImGuiUtil.DrawTableColumn(current.Name[(ClientLanguage)1]);
			ImGuiUtil.DrawTableColumn(current.NodeList.Count.ToString());
			var (location, timeInterval) = GatherBuddy.UptimeManager.BestLocation(current);
			ImGuiUtil.DrawTableColumn(location.Name);
			if (current.InternalLocationId > 0)
			{
				if (timeInterval == TimeInterval.Invalid)
				{
					ImGuiUtil.DrawTableColumn("Invalid");
					ImGuiUtil.DrawTableColumn(string.Empty);
				}
				else if (timeInterval == TimeInterval.Never)
				{
					ImGuiUtil.DrawTableColumn("Never");
					ImGuiUtil.DrawTableColumn(string.Empty);
				}
				else
				{
					ImGuiUtil.DrawTableColumn(timeInterval.Start.ToString());
					ImGuiUtil.DrawTableColumn(timeInterval.End.ToString());
				}
			}
			else
			{
				ImGuiUtil.DrawTableColumn("Always");
				ImGui.TableNextColumn();
			}
		}
		ImmutableArray<Fish>.Enumerator enumerator2 = GatherBuddy.GameData.Fishes.Values.GetEnumerator();
		while (enumerator2.MoveNext())
		{
			Fish current2 = enumerator2.Current;
			if (current2.InternalLocationId == 0)
			{
				continue;
			}
			ImGuiUtil.DrawTableColumn(System.Math.Abs(current2.InternalLocationId).ToString("0000"));
			ImGuiUtil.DrawTableColumn(current2.Name[(ClientLanguage)1]);
			ImGuiUtil.DrawTableColumn(current2.FishingSpots.Count.ToString());
			var (location2, timeInterval2) = GatherBuddy.UptimeManager.BestLocation(current2);
			ImGuiUtil.DrawTableColumn(location2.Name);
			if (current2.InternalLocationId > 0)
			{
				if (timeInterval2 == TimeInterval.Invalid)
				{
					ImGuiUtil.DrawTableColumn("Invalid");
					ImGuiUtil.DrawTableColumn(string.Empty);
				}
				else if (timeInterval2 == TimeInterval.Never)
				{
					ImGuiUtil.DrawTableColumn("Never");
					ImGuiUtil.DrawTableColumn(string.Empty);
				}
				else
				{
					ImGuiUtil.DrawTableColumn(timeInterval2.Start.ToString());
					ImGuiUtil.DrawTableColumn(timeInterval2.End.ToString());
				}
			}
			else
			{
				ImGuiUtil.DrawTableColumn("Always");
				ImGui.TableNextColumn();
			}
		}
	}

	private void DrawAlarmDebug()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		if (!ImGui.CollapsingHeader(ImU8String.op_Implicit("Alarms##AlarmDebug"), (ImGuiTreeNodeFlags)0))
		{
			return;
		}
		using ImRaii.IEndObject endObject = ImRaii.Table("##Alarms", 2, (ImGuiTableFlags)8256);
		if (!endObject)
		{
			return;
		}
		TimeStamp timeStamp = ((_plugin.AlarmManager.ActiveAlarms.Count > 0) ? _plugin.AlarmManager.ActiveAlarms[0].Item2 : TimeStamp.Epoch);
		string text;
		string text2;
		if (!(timeStamp != TimeStamp.Epoch))
		{
			text = "Never";
			text2 = "Never";
		}
		else
		{
			string text3 = timeStamp.LocalTime.ToString(CultureInfo.InvariantCulture);
			string text4 = TimeInterval.DurationString(timeStamp, GatherBuddy.Time.ServerTime, shortString: false);
			text2 = text4;
			text = text3;
		}
		ImGuiUtil.DrawTableColumn("Enabled");
		ImGuiUtil.DrawTableColumn(GatherBuddy.Config.AlarmsEnabled.ToString());
		ImGuiUtil.DrawTableColumn("Dirty");
		ImGuiUtil.DrawTableColumn(_plugin.AlarmManager.Dirty.ToString());
		ImGuiUtil.DrawTableColumn("Next Change (Absolute)");
		ImGuiUtil.DrawTableColumn(text);
		ImGuiUtil.DrawTableColumn("Next Change (Relative)");
		ImGuiUtil.DrawTableColumn(text2);
		ImGuiUtil.DrawTableColumn("#Alarm Groups");
		ImGuiUtil.DrawTableColumn(_plugin.AlarmManager.Alarms.Count.ToString());
		ImGuiUtil.DrawTableColumn("#Enabled Alarms");
		ImGuiUtil.DrawTableColumn(_plugin.AlarmManager.ActiveAlarms.Count.ToString());
		foreach (var (alarm, timeStamp2) in _plugin.AlarmManager.ActiveAlarms)
		{
			ImGuiUtil.DrawTableColumn(alarm.Name.Any() ? alarm.Name : alarm.Item.Name[(ClientLanguage)1]);
			ImGuiUtil.DrawTableColumn($"{timeStamp2} ({TimeInterval.DurationString(timeStamp2, GatherBuddy.Time.ServerTime, shortString: false)})");
		}
	}

	private void DrawWaymarkTab()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0090: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_010d: Unknown result type (might be due to invalid IL or missing references)
		if (!ImGui.CollapsingHeader(ImU8String.op_Implicit("Waymarks##WaymarkDebug"), (ImGuiTreeNodeFlags)0))
		{
			return;
		}
		ImU8String val = default(ImU8String);
		((ImU8String)(ref val))._002Ector(19, 1);
		((ImU8String)(ref val)).AppendLiteral("Waymark Manager: 0x");
		((ImU8String)(ref val)).AppendFormatted<nint>(GatherBuddy.WaymarkManager.Address, "X");
		ImGui.TextUnformatted(val);
		nint num = Process.GetCurrentProcess().MainModule?.BaseAddress ?? IntPtr.Zero;
		ImU8String val2 = default(ImU8String);
		((ImU8String)(ref val2))._002Ector(27, 1);
		((ImU8String)(ref val2)).AppendLiteral("Waymark Manager Offset: +0x");
		((ImU8String)(ref val2)).AppendFormatted<ulong>((ulong)GatherBuddy.WaymarkManager.Address - (ulong)num, "X");
		ImGui.TextUnformatted(val2);
		using ImRaii.IEndObject endObject = ImRaii.Table("##Waymarks", 9, (ImGuiTableFlags)8256);
		if (!endObject)
		{
			return;
		}
		for (int i = 0; i < GatherBuddy.WaymarkManager.Count; i++)
		{
			using (ImRaii.PushId(i))
			{
				FieldMarker val3 = GatherBuddy.WaymarkManager[i];
				ImGui.TableNextColumn();
				if (ImGui.Button(ImU8String.op_Implicit("Clear"), default(Vector2)))
				{
					GatherBuddy.WaymarkManager.ClearWaymark(i);
				}
				ImGui.TableNextColumn();
				if (ImGui.Button(ImU8String.op_Implicit("Set"), default(Vector2)))
				{
					GatherBuddy.WaymarkManager.SetWaymark(i);
				}
				ImGuiUtil.DrawTableColumn(val3.Active.ToString());
				ImGuiUtil.DrawTableColumn(val3.Position.X.ToString());
				ImGuiUtil.DrawTableColumn(val3.Position.Y.ToString());
				ImGuiUtil.DrawTableColumn(val3.Position.Z.ToString());
				ImGuiUtil.DrawTableColumn(val3.X.ToString());
				ImGuiUtil.DrawTableColumn(val3.Y.ToString());
				ImGuiUtil.DrawTableColumn(val3.Z.ToString());
			}
		}
	}

	private static void DrawOceanTab()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		if (!ImGui.CollapsingHeader(ImU8String.op_Implicit("Ocean Routes##OceanDebug"), (ImGuiTreeNodeFlags)0))
		{
			return;
		}
		using (ImRaii.IEndObject endObject = ImRaii.Table("##Ocean", 8, (ImGuiTableFlags)8256))
		{
			if (endObject)
			{
				foreach (OceanRoute oceanRoute3 in GatherBuddy.GameData.OceanRoutes)
				{
					ImGuiUtil.DrawTableColumn(oceanRoute3.ToString());
					ImGuiUtil.DrawTableColumn(oceanRoute3.StartTime.ToString());
					ImGuiUtil.DrawTableColumn(oceanRoute3.GetSpots(0).Normal.Name);
					ImGuiUtil.DrawTableColumn(oceanRoute3.GetSpots(0).Spectral.Name);
					ImGuiUtil.DrawTableColumn(oceanRoute3.GetSpots(1).Normal.Name);
					ImGuiUtil.DrawTableColumn(oceanRoute3.GetSpots(1).Spectral.Name);
					ImGuiUtil.DrawTableColumn(oceanRoute3.GetSpots(2).Normal.Name);
					ImGuiUtil.DrawTableColumn(oceanRoute3.GetSpots(2).Spectral.Name);
				}
			}
		}
		using ImRaii.IEndObject endObject2 = ImRaii.Table("##OceanTimeline", 9, (ImGuiTableFlags)8256);
		if (endObject2)
		{
			for (int i = 0; i < GatherBuddy.GameData.OceanTimeline.Count; i++)
			{
				OceanRoute oceanRoute = GatherBuddy.GameData.OceanTimeline[OceanArea.Aldenard][i];
				OceanRoute oceanRoute2 = GatherBuddy.GameData.OceanTimeline[OceanArea.Othard][i];
				ImGuiUtil.DrawTableColumn(i.ToString());
				ImGuiUtil.DrawTableColumn(oceanRoute.ToString());
				ImGuiUtil.DrawTableColumn(oceanRoute.GetSpots(0).Normal.Name);
				ImGuiUtil.DrawTableColumn(oceanRoute.GetSpots(1).Normal.Name);
				ImGuiUtil.DrawTableColumn(oceanRoute.GetSpots(2).Normal.Name);
				ImGuiUtil.DrawTableColumn(oceanRoute2.ToString());
				ImGuiUtil.DrawTableColumn(oceanRoute2.GetSpots(0).Normal.Name);
				ImGuiUtil.DrawTableColumn(oceanRoute2.GetSpots(1).Normal.Name);
				ImGuiUtil.DrawTableColumn(oceanRoute2.GetSpots(2).Normal.Name);
			}
		}
	}

	private static void DrawCosmicTab()
	{
		if (!ImUtf8.CollapsingHeader("Cosmic Exploration Fishing Missions##CosmicDebug"u8, (ImGuiTreeNodeFlags)0))
		{
			return;
		}
		using ElliLib.Text.EndObjects.Table table = ImUtf8.Table("##Cosmic".AsSpan(), 2, (ImGuiTableFlags)8256);
		if (!(bool)table)
		{
			return;
		}
		foreach (CosmicMission item in GatherBuddy.GameData.CosmicFishingMissions.Values.OrderBy((CosmicMission m) => m.Id))
		{
			bool shouldAppend;
			Utf8StringHandler<TextStringHandlerBuffer> text = new Utf8StringHandler<TextStringHandlerBuffer>(0, 1, out shouldAppend);
			if (shouldAppend)
			{
				text.AppendFormatted(item.Id);
			}
			else
				_ = 0;
			ImUtf8.DrawTableColumn(ref text);
			ImUtf8.DrawTableColumn(item.Name.AsSpan());
		}
	}

	private void DrawDebugTab()
	{
		//IL_056c: Unknown result type (might be due to invalid IL or missing references)
		//IL_05a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_05e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b71: Unknown result type (might be due to invalid IL or missing references)
		//IL_0cc8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b8d: Unknown result type (might be due to invalid IL or missing references)
		//IL_067d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0682: Unknown result type (might be due to invalid IL or missing references)
		//IL_06a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_06b7: Unknown result type (might be due to invalid IL or missing references)
		//IL_06cf: Unknown result type (might be due to invalid IL or missing references)
		//IL_06d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_06fa: Unknown result type (might be due to invalid IL or missing references)
		//IL_070e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0713: Unknown result type (might be due to invalid IL or missing references)
		//IL_0724: Unknown result type (might be due to invalid IL or missing references)
		//IL_073f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0749: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ce4: Unknown result type (might be due to invalid IL or missing references)
		//IL_078d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0792: Unknown result type (might be due to invalid IL or missing references)
		//IL_07b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_07cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_07e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_07e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_080f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0823: Unknown result type (might be due to invalid IL or missing references)
		//IL_083b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0840: Unknown result type (might be due to invalid IL or missing references)
		//IL_0866: Unknown result type (might be due to invalid IL or missing references)
		//IL_0875: Unknown result type (might be due to invalid IL or missing references)
		//IL_088d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0892: Unknown result type (might be due to invalid IL or missing references)
		//IL_08b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_08ca: Unknown result type (might be due to invalid IL or missing references)
		//IL_0907: Unknown result type (might be due to invalid IL or missing references)
		//IL_090c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0932: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d18: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d24: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d29: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d39: Unknown result type (might be due to invalid IL or missing references)
		//IL_0be5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c0c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c11: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c63: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c74: Unknown result type (might be due to invalid IL or missing references)
		//IL_09d5: Unknown result type (might be due to invalid IL or missing references)
		//IL_09da: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d60: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d65: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d70: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a14: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a29: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a2e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a54: Unknown result type (might be due to invalid IL or missing references)
		//IL_0afe: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b03: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b57: Unknown result type (might be due to invalid IL or missing references)
		using ImRaii.Id id = ImRaii.PushId("Debug");
		using ImRaii.IEndObject endObject = ImRaii.TabItem("Debug");
		ImGuiUtil.HoverTooltip("I really hope there is a good reason for you seeing this.", (ImGuiHoveredFlags)0);
		if (!endObject)
		{
			return;
		}
		using ImRaii.IEndObject endObject2 = ImRaii.Child(string.Empty);
		if (!endObject2)
		{
			return;
		}
		DrawDebugButtons();
		DrawDebugTime();
		DrawDebugFishingState();
		DrawDebugFishingTimes();
		DrawAlarmDebug();
		DrawAutoGatherDebug();
		DrawReflectionDebug();
		ImGuiTable.DrawTabbedTable($"Aetherytes ({GatherBuddy.GameData.Aetherytes.Count})", GatherBuddy.GameData.Aetherytes.Values, DrawDebugAetheryte, (ImGuiTableFlags)8256, "Id", "Name", "Territory", "Coords", "Aetherstream");
		ImGuiTable.DrawTabbedTable($"Territories ({GatherBuddy.GameData.WeatherTerritories.Length})", GatherBuddy.GameData.WeatherTerritories, DrawDebugTerritory, (ImGuiTableFlags)8256, "Id", "Name", "SizeFactor", "#Weathers", "Weathers");
		ImGuiTable.DrawTabbedTable($"Bait ({GatherBuddy.GameData.Bait.Count})", GatherBuddy.GameData.Bait.Values, DrawDebugBait, (ImGuiTableFlags)8256, "Id", "Name");
		ImGuiTable.DrawTabbedTable($"Gatherables ({GatherBuddy.GameData.Gatherables.Count})", GatherBuddy.GameData.Gatherables.Values.OrderBy((Gatherable g) => g.ItemId), DrawGatherableDebug, (ImGuiTableFlags)8256, "ItemId", "GatheringId", "Name", "Level", "#Nodes");
		ImGuiTable.DrawTabbedTable($"Gathering Nodes ({GatherBuddy.GameData.GatheringNodes.Count})", GatherBuddy.GameData.GatheringNodes.Values, DrawGatheringNodeDebug, (ImGuiTableFlags)8256, "Id", "Name", "Job", "Level", "Type", "Territory", "Coords", "Aetheryte", "Folklore", "Times", "Items", "World Coords");
		ImGuiTable.DrawTabbedTable($"Fish ({GatherBuddy.GameData.Fishes.Count})", GatherBuddy.GameData.Fishes.Values, DrawFishDebug, (ImGuiTableFlags)8256, "ItemId", "FishId", "Name", "Restrictions", "Folklore", "InLog", "Big", "Fishing Spots");
		ImGuiTable.DrawTabbedTable($"Fishing Spots ({GatherBuddy.GameData.FishingSpots.Count})", GatherBuddy.GameData.FishingSpots.Values, DrawFishingSpotDebug, (ImGuiTableFlags)8256, "Id", "Name", "Data", "Territory", "Aetheryte", "Coords", "Shadow", "Fishes");
		DrawUptimeManagerTable();
		DrawOceanTab();
		DrawCosmicTab();
		DrawWaymarkTab();
		if (ImGui.CollapsingHeader(ImU8String.op_Implicit("GatheringTree"), (ImGuiTreeNodeFlags)0))
		{
			id.Push("GatheringTree");
			PrintNode(GatherBuddy.GameData.GatherablesTrie.Root);
			id.Pop();
		}
		if (ImGui.CollapsingHeader(ImU8String.op_Implicit("FishingTree"), (ImGuiTreeNodeFlags)0))
		{
			id.Push("FishingTree");
			PrintNode(GatherBuddy.GameData.FishTrie.Root);
			id.Pop();
		}
		if (ImGui.CollapsingHeader(ImU8String.op_Implicit("IPC"), (ImGuiTreeNodeFlags)0))
		{
			bool flag = Dalamud.PluginInterface.GetIpcSubscriber<bool>("GatherBuddyReborn.IsAutoGatherEnabled").InvokeFunc();
			bool flag2 = Dalamud.PluginInterface.GetIpcSubscriber<bool>("GatherBuddyReborn.IsAutoGatherWaiting").InvokeFunc();
			string text = Dalamud.PluginInterface.GetIpcSubscriber<string>("GatherBuddyReborn.GetAutoGatherStatusText").InvokeFunc();
			string text2 = Dalamud.PluginInterface.GetIpcSubscriber<int>("GatherBuddyReborn.Version").InvokeFunc().ToString();
			using ImRaii.IEndObject endObject3 = ImRaii.Table("##IPCTable", 2, (ImGuiTableFlags)8256);
			if (endObject3)
			{
				ImGui.TableNextRow();
				ImGui.TableNextColumn();
				ImU8String val = new ImU8String(14, 1);
				((ImU8String)(ref val)).AppendLiteral("int ");
				((ImU8String)(ref val)).AppendFormatted<string>("GatherBuddyReborn");
				((ImU8String)(ref val)).AppendLiteral(".Version()");
				ImGui.Text(val);
				ImGui.TableNextColumn();
				ImGui.Text(ImU8String.op_Implicit(text2));
				ImGui.TableNextRow();
				ImGui.TableNextColumn();
				ImU8String val2 = new ImU8String(22, 1);
				((ImU8String)(ref val2)).AppendLiteral("uint ");
				((ImU8String)(ref val2)).AppendFormatted<string>("GatherBuddyReborn");
				((ImU8String)(ref val2)).AppendLiteral(".Identify(string)");
				ImGui.Text(val2);
				ImGui.SameLine();
				ImGui.TableNextColumn();
				ImU8String val3 = new ImU8String(0, 1);
				((ImU8String)(ref val3)).AppendFormatted<uint>(_lastItemIdentified, -6);
				ImGui.Text(val3);
				ImGui.SameLine();
				ImGui.SetNextItemWidth(200f);
				if (ImGui.InputTextWithHint(ImU8String.op_Implicit("##IPCIdentifyTest"), ImU8String.op_Implicit("Identify..."), ref _identifyTest, 64, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null))
				{
					_lastItemIdentified = Dalamud.PluginInterface.GetIpcSubscriber<string, uint>("GatherBuddyReborn.Identify").InvokeFunc(_identifyTest);
				}
				ImGui.TableNextRow();
				ImGui.TableNextColumn();
				ImU8String val4 = new ImU8String(27, 1);
				((ImU8String)(ref val4)).AppendLiteral("bool ");
				((ImU8String)(ref val4)).AppendFormatted<string>("GatherBuddyReborn");
				((ImU8String)(ref val4)).AppendLiteral(".IsAutoGatherEnabled()");
				ImGui.Text(val4);
				ImGui.TableNextColumn();
				ImGui.Text(ImU8String.op_Implicit(flag.ToString()));
				ImGui.TableNextRow();
				ImGui.TableNextColumn();
				ImU8String val5 = new ImU8String(27, 1);
				((ImU8String)(ref val5)).AppendLiteral("bool ");
				((ImU8String)(ref val5)).AppendFormatted<string>("GatherBuddyReborn");
				((ImU8String)(ref val5)).AppendLiteral(".IsAutoGatherWaiting()");
				ImGui.Text(val5);
				ImGui.TableNextColumn();
				ImGui.Text(ImU8String.op_Implicit(flag2.ToString()));
				ImGui.TableNextRow();
				ImGui.TableNextColumn();
				ImU8String val6 = new ImU8String(33, 1);
				((ImU8String)(ref val6)).AppendLiteral("string ");
				((ImU8String)(ref val6)).AppendFormatted<string>("GatherBuddyReborn");
				((ImU8String)(ref val6)).AppendLiteral(".GetAutoGatherStatusText()");
				ImGui.Text(val6);
				ImGui.TableNextColumn();
				ImGui.Text(ImU8String.op_Implicit(text));
				ImGui.TableNextRow();
				ImGui.TableNextColumn();
				ImU8String val7 = new ImU8String(32, 1);
				((ImU8String)(ref val7)).AppendLiteral("void ");
				((ImU8String)(ref val7)).AppendFormatted<string>("GatherBuddyReborn");
				((ImU8String)(ref val7)).AppendLiteral(".SetAutoGatherEnabled(bool)");
				ImGui.Text(val7);
				ImGui.TableNextColumn();
				if (ImGui.Button(ImU8String.op_Implicit("Toggle"), default(Vector2)))
				{
					Dalamud.PluginInterface.GetIpcSubscriber<bool, object>("GatherBuddyReborn.SetAutoGatherEnabled").InvokeAction(!flag);
				}
				ImGui.TableNextRow();
				ImGui.TableNextColumn();
				ImU8String val8 = new ImU8String(31, 1);
				((ImU8String)(ref val8)).AppendLiteral("Subscribe to ");
				((ImU8String)(ref val8)).AppendFormatted<string>("GatherBuddyReborn");
				((ImU8String)(ref val8)).AppendLiteral(".AutoGatherWaiting");
				if (ImGui.Checkbox(val8, ref _subscribeToAutoGatherWaiting))
				{
					if (_subscribeToAutoGatherWaiting)
					{
						_autoGatherWaitingHandler = delegate
						{
							_lastAutoGatherWaitingTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
						};
						Dalamud.PluginInterface.GetIpcSubscriber<Action>("GatherBuddyReborn.AutoGatherWaiting").Subscribe(_autoGatherWaitingHandler);
					}
					else if (_autoGatherWaitingHandler != null)
					{
						Dalamud.PluginInterface.GetIpcSubscriber<Action>("GatherBuddyReborn.AutoGatherWaiting").Unsubscribe(_autoGatherWaitingHandler);
						_autoGatherWaitingHandler = null;
						_lastAutoGatherWaitingTime = 0L;
					}
				}
				ImGui.TableNextColumn();
				int num = (int)((_lastAutoGatherWaitingTime > 0) ? (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - _lastAutoGatherWaitingTime) : (-1));
				ImU8String val9 = new ImU8String(0, 1);
				((ImU8String)(ref val9)).AppendFormatted<string>((num >= 0) ? $"{num}s ago" : "Never");
				ImGui.Text(val9);
				ImGui.TableNextRow();
				ImGui.TableNextColumn();
				ImU8String val10 = new ImU8String(44, 1);
				((ImU8String)(ref val10)).AppendLiteral("Subscribe to ");
				((ImU8String)(ref val10)).AppendFormatted<string>("GatherBuddyReborn");
				((ImU8String)(ref val10)).AppendLiteral(".AutoGatherEnabledChanged(bool)");
				if (ImGui.Checkbox(val10, ref _subscribeToAutoGatherEnabledChanged))
				{
					if (_subscribeToAutoGatherEnabledChanged)
					{
						_autoGatherEnabledChangedHandler = delegate(bool lastAutoGatherEnabledValue)
						{
							_lastAutoGatherEnabledChangedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
							_lastAutoGatherEnabledValue = lastAutoGatherEnabledValue;
						};
						Dalamud.PluginInterface.GetIpcSubscriber<bool, object>("GatherBuddyReborn.AutoGatherEnabledChanged").Subscribe(_autoGatherEnabledChangedHandler);
					}
					else if (_autoGatherEnabledChangedHandler != null)
					{
						Dalamud.PluginInterface.GetIpcSubscriber<bool, object>("GatherBuddyReborn.AutoGatherEnabledChanged").Unsubscribe(_autoGatherEnabledChangedHandler);
						_autoGatherEnabledChangedHandler = null;
						_lastAutoGatherEnabledValue = false;
						_lastAutoGatherEnabledChangedTime = 0L;
					}
				}
				ImGui.TableNextColumn();
				int num2 = (int)((_lastAutoGatherEnabledChangedTime > 0) ? (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - _lastAutoGatherEnabledChangedTime) : (-1));
				ImU8String val11 = new ImU8String(0, 1);
				((ImU8String)(ref val11)).AppendFormatted<string>((num2 >= 0) ? $"{num2}s ago (value: {_lastAutoGatherEnabledValue})" : "Never");
				ImGui.Text(val11);
			}
		}
		if (ImGui.CollapsingHeader(ImU8String.op_Implicit("World Objects"), (ImGuiTreeNodeFlags)0))
		{
			using (ImRaii.Group())
			{
				ImGui.Text(ImU8String.op_Implicit("Gatherables within 200 yalms"));
				foreach (IGameObject item in ((IEnumerable<IGameObject>)Dalamud.Objects).Where((IGameObject o) => (int)o.ObjectKind == 6))
				{
					ImGui.PushID(ImU8String.op_Implicit(item.GameObjectId.ToString()));
					GatherBuddy.GameData.GatheringNodes.TryGetValue((uint)item.GameObjectId, out GatheringNode _);
					ImU8String val12 = new ImU8String(13, 3);
					((ImU8String)(ref val12)).AppendFormatted<ulong>(item.GameObjectId);
					((ImU8String)(ref val12)).AppendLiteral(": ");
					((ImU8String)(ref val12)).AppendFormatted<SeString>(item.Name ?? SeString.op_Implicit("Unknown"));
					((ImU8String)(ref val12)).AppendLiteral(" - BaseId: ");
					((ImU8String)(ref val12)).AppendFormatted<uint>(item.BaseId);
					ImGui.Text(val12);
					ImGui.SameLine();
					if (ImGui.SmallButton(ImU8String.op_Implicit("NavTo")))
					{
						VNavmesh.SimpleMove.PathfindAndMoveTo(item.Position, arg2: true);
					}
					ImGui.SameLine();
					ImGui.PopID();
				}
			}
		}
		if (!ImGui.CollapsingHeader(ImU8String.op_Implicit("Saved World Objects"), (ImGuiTreeNodeFlags)0))
		{
			return;
		}
		using (ImRaii.Group())
		{
			ImGui.Text(ImU8String.op_Implicit("Saved Gatherables"));
			foreach (KeyValuePair<uint, List<Vector3>> item2 in WorldData.WorldLocationsByNodeId)
			{
				ImGui.PushID(ImU8String.op_Implicit(item2.Key.ToString()));
				ImU8String val13 = new ImU8String(0, 1);
				((ImU8String)(ref val13)).AppendFormatted<uint>(item2.Key);
				ImGui.Text(val13);
				foreach (Vector3 item3 in item2.Value)
				{
					ImGui.Indent();
					ImU8String val14 = new ImU8String(0, 1);
					((ImU8String)(ref val14)).AppendFormatted<Vector3>(item3);
					ImGui.Text(val14);
					ImGui.Unindent();
				}
				ImGui.PopID();
			}
		}
	}

	private unsafe void DrawAutoGatherDebug()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_006d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f4: Unknown result type (might be due to invalid IL or missing references)
		//IL_0122: Unknown result type (might be due to invalid IL or missing references)
		//IL_0150: Unknown result type (might be due to invalid IL or missing references)
		//IL_017e: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e3: Unknown result type (might be due to invalid IL or missing references)
		//IL_0216: Unknown result type (might be due to invalid IL or missing references)
		//IL_0249: Unknown result type (might be due to invalid IL or missing references)
		//IL_0277: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_02d3: Unknown result type (might be due to invalid IL or missing references)
		//IL_0301: Unknown result type (might be due to invalid IL or missing references)
		//IL_032f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0371: Unknown result type (might be due to invalid IL or missing references)
		//IL_0383: Unknown result type (might be due to invalid IL or missing references)
		//IL_04de: Unknown result type (might be due to invalid IL or missing references)
		//IL_05a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_0604: Unknown result type (might be due to invalid IL or missing references)
		//IL_03dc: Unknown result type (might be due to invalid IL or missing references)
		//IL_040c: Unknown result type (might be due to invalid IL or missing references)
		//IL_043f: Unknown result type (might be due to invalid IL or missing references)
		//IL_046f: Unknown result type (might be due to invalid IL or missing references)
		//IL_04a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_04d2: Unknown result type (might be due to invalid IL or missing references)
		//IL_0664: Unknown result type (might be due to invalid IL or missing references)
		//IL_0809: Unknown result type (might be due to invalid IL or missing references)
		//IL_0522: Unknown result type (might be due to invalid IL or missing references)
		//IL_0527: Unknown result type (might be due to invalid IL or missing references)
		//IL_057e: Unknown result type (might be due to invalid IL or missing references)
		//IL_05cf: Unknown result type (might be due to invalid IL or missing references)
		//IL_05d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_05df: Unknown result type (might be due to invalid IL or missing references)
		//IL_062f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0634: Unknown result type (might be due to invalid IL or missing references)
		//IL_063f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b93: Unknown result type (might be due to invalid IL or missing references)
		//IL_0696: Unknown result type (might be due to invalid IL or missing references)
		//IL_069b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0753: Unknown result type (might be due to invalid IL or missing references)
		//IL_079b: Unknown result type (might be due to invalid IL or missing references)
		//IL_07a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_07c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a42: Unknown result type (might be due to invalid IL or missing references)
		if (!ImGui.CollapsingHeader(ImU8String.op_Implicit("AutoGather"), (ImGuiTreeNodeFlags)0))
		{
			return;
		}
		if (ImGui.Button(ImU8String.op_Implicit("Clear Timed Node Memory"), default(Vector2)))
		{
			GatherBuddy.Log.Information("Timed node memory cleared manually!");
			GatherBuddy.AutoGather.DebugClearVisited();
		}
		ImU8String val = default(ImU8String);
		((ImU8String)(ref val))._002Ector(9, 1);
		((ImU8String)(ref val)).AppendLiteral("Enabled: ");
		((ImU8String)(ref val)).AppendFormatted<bool>(GatherBuddy.AutoGather.Enabled);
		ImGui.Text(val);
		ImU8String val2 = default(ImU8String);
		((ImU8String)(ref val2))._002Ector(8, 1);
		((ImU8String)(ref val2)).AppendLiteral("Status: ");
		((ImU8String)(ref val2)).AppendFormatted<string>(GatherBuddy.AutoGather.AutoStatus);
		ImGui.Text(val2);
		ImU8String val3 = default(ImU8String);
		((ImU8String)(ref val3))._002Ector(21, 1);
		((ImU8String)(ref val3)).AppendLiteral("Current Destination: ");
		((ImU8String)(ref val3)).AppendFormatted<Vector3>(GatherBuddy.AutoGather.CurrentDestination);
		ImGui.Text(val3);
		ImU8String val4 = default(ImU8String);
		((ImU8String)(ref val4))._002Ector(13, 1);
		((ImU8String)(ref val4)).AppendLiteral("IsGathering: ");
		((ImU8String)(ref val4)).AppendFormatted<bool>(GatherBuddy.AutoGather.IsGathering);
		ImGui.Text(val4);
		ImU8String val5 = default(ImU8String);
		((ImU8String)(ref val5))._002Ector(11, 1);
		((ImU8String)(ref val5)).AppendLiteral("IsPathing: ");
		((ImU8String)(ref val5)).AppendFormatted<bool>(GatherBuddy.AutoGather.IsPathing);
		ImGui.Text(val5);
		ImU8String val6 = default(ImU8String);
		((ImU8String)(ref val6))._002Ector(18, 1);
		((ImU8String)(ref val6)).AppendLiteral("IsPathGenerating: ");
		((ImU8String)(ref val6)).AppendFormatted<bool>(GatherBuddy.AutoGather.IsPathGenerating);
		ImGui.Text(val6);
		ImU8String val7 = default(ImU8String);
		((ImU8String)(ref val7))._002Ector(10, 1);
		((ImU8String)(ref val7)).AppendLiteral("NavReady: ");
		((ImU8String)(ref val7)).AppendFormatted<bool>(GatherBuddy.AutoGather.NavReady);
		ImGui.Text(val7);
		ImU8String val8 = default(ImU8String);
		((ImU8String)(ref val8))._002Ector(8, 1);
		((ImU8String)(ref val8)).AppendLiteral("CanAct: ");
		((ImU8String)(ref val8)).AppendFormatted<bool>(GatherBuddy.AutoGather.CanAct);
		ImGui.Text(val8);
		ImU8String val9 = default(ImU8String);
		((ImU8String)(ref val9))._002Ector(18, 1);
		((ImU8String)(ref val9)).AppendLiteral("BlacklistedNodes: ");
		((ImU8String)(ref val9)).AppendFormatted<int>(GatherBuddy.Config.AutoGatherConfig.BlacklistedNodesByTerritoryId.Count);
		ImGui.Text(val9);
		ImU8String val10 = default(ImU8String);
		((ImU8String)(ref val10))._002Ector(21, 1);
		((ImU8String)(ref val10)).AppendLiteral("ItemsToGatherInZone: ");
		((ImU8String)(ref val10)).AppendFormatted<int>(GatherBuddy.AutoGather.ItemsToGatherInZone.Count());
		ImGui.Text(val10);
		ImU8String val11 = default(ImU8String);
		((ImU8String)(ref val11))._002Ector(15, 1);
		((ImU8String)(ref val11)).AppendLiteral("ItemsToGather: ");
		((ImU8String)(ref val11)).AppendFormatted<int>(GatherBuddy.AutoGather.ItemsToGather.Count());
		ImGui.Text(val11);
		ImU8String val12 = default(ImU8String);
		((ImU8String)(ref val12))._002Ector(15, 1);
		((ImU8String)(ref val12)).AppendLiteral("ShouldUseFlag: ");
		((ImU8String)(ref val12)).AppendFormatted<bool>(GatherBuddy.AutoGather.ShouldUseFlag);
		ImGui.Text(val12);
		ImU8String val13 = default(ImU8String);
		((ImU8String)(ref val13))._002Ector(15, 1);
		((ImU8String)(ref val13)).AppendLiteral("LastIntegrity: ");
		((ImU8String)(ref val13)).AppendFormatted<int>(GatherBuddy.AutoGather.LastIntegrity);
		ImGui.Text(val13);
		ImU8String val14 = default(ImU8String);
		((ImU8String)(ref val14))._002Ector(18, 1);
		((ImU8String)(ref val14)).AppendLiteral("LastCollectScore: ");
		((ImU8String)(ref val14)).AppendFormatted<int>(GatherBuddy.AutoGather.LastCollectability);
		ImGui.Text(val14);
		ImU8String val15 = default(ImU8String);
		((ImU8String)(ref val15))._002Ector(21, 1);
		((ImU8String)(ref val15)).AppendLiteral("IsCordialOnCooldown: ");
		((ImU8String)(ref val15)).AppendFormatted<bool>(GatherBuddy.AutoGather.IsCordialOnCooldown);
		ImGui.Text(val15);
		ImU8String val16 = default(ImU8String);
		((ImU8String)(ref val16))._002Ector(16, 1);
		((ImU8String)(ref val16)).AppendLiteral("IsManualBuffUp: ");
		((ImU8String)(ref val16)).AppendFormatted<bool>(GatherBuddy.AutoGather.IsManualBuffUp);
		ImGui.Text(val16);
		ImU8String val17 = default(ImU8String);
		((ImU8String)(ref val17))._002Ector(19, 1);
		((ImU8String)(ref val17)).AppendLiteral("SortingMethodType: ");
		((ImU8String)(ref val17)).AppendFormatted<string>(GatherBuddy.Config.AutoGatherConfig.SortingMethod.ToString());
		ImGui.Text(val17);
		AddonGatheringMasterpiece* ptr = (AddonGatheringMasterpiece*)AtkUnitBasePtr.op_Implicit(Dalamud.GameGui.GetAddonByName("GatheringMasterpiece", 1));
		if (ptr != null && ((AddonGatheringMasterpiece)ptr).IsFullyLoaded() && ((AddonGatheringMasterpiece)ptr).IsReady)
		{
			ImU8String val18 = default(ImU8String);
			((ImU8String)(ref val18))._002Ector(21, 2);
			((ImU8String)(ref val18)).AppendLiteral("Min collectability: ");
			((ImU8String)(ref val18)).AppendFormatted<Utf8String>(((AtkTextNode)((AtkTextNode)((AtkComponentBase)((AddonGatheringMasterpiece)ptr).GetComponentByNodeId(13u)).GetTextNodeById(3u)).GetAsAtkTextNode()).NodeText);
			((ImU8String)(ref val18)).AppendLiteral(" ");
			((ImU8String)(ref val18)).AppendFormatted<bool>(((AtkResNode)((AtkUnitBase)(&((AddonGatheringMasterpiece)ptr).AtkUnitBase)).GetNodeById(13u)).IsVisible());
			ImGui.Text(val18);
			ImU8String val19 = default(ImU8String);
			((ImU8String)(ref val19))._002Ector(21, 2);
			((ImU8String)(ref val19)).AppendLiteral("Med collectability: ");
			((ImU8String)(ref val19)).AppendFormatted<Utf8String>(((AtkTextNode)((AtkTextNode)((AtkComponentBase)((AddonGatheringMasterpiece)ptr).GetComponentByNodeId(14u)).GetTextNodeById(3u)).GetAsAtkTextNode()).NodeText);
			((ImU8String)(ref val19)).AppendLiteral(" ");
			((ImU8String)(ref val19)).AppendFormatted<bool>(((AtkResNode)((AtkUnitBase)(&((AddonGatheringMasterpiece)ptr).AtkUnitBase)).GetNodeById(14u)).IsVisible());
			ImGui.Text(val19);
			ImU8String val20 = default(ImU8String);
			((ImU8String)(ref val20))._002Ector(21, 2);
			((ImU8String)(ref val20)).AppendLiteral("Max collectability: ");
			((ImU8String)(ref val20)).AppendFormatted<Utf8String>(((AtkTextNode)((AtkTextNode)((AtkComponentBase)((AddonGatheringMasterpiece)ptr).GetComponentByNodeId(15u)).GetTextNodeById(3u)).GetAsAtkTextNode()).NodeText);
			((ImU8String)(ref val20)).AppendLiteral(" ");
			((ImU8String)(ref val20)).AppendFormatted<bool>(((AtkResNode)((AtkUnitBase)(&((AddonGatheringMasterpiece)ptr).AtkUnitBase)).GetNodeById(15u)).IsVisible());
			ImGui.Text(val20);
		}
		if (ImGui.CollapsingHeader(ImU8String.op_Implicit("Timed Node Memory"), (ImGuiTreeNodeFlags)0))
		{
			foreach (KeyValuePair<GatheringNode, TimeInterval> debugVisitedTimedLocation in GatherBuddy.AutoGather.DebugVisitedTimedLocations)
			{
				debugVisitedTimedLocation.Deconstruct(out var key, out var value);
				GatheringNode gatheringNode = key;
				TimeInterval timeInterval = value;
				ImU8String val21 = new ImU8String(4, 2);
				((ImU8String)(ref val21)).AppendFormatted<string>(gatheringNode.Name);
				((ImU8String)(ref val21)).AppendLiteral(" ");
				((ImU8String)(ref val21)).AppendFormatted<string>(timeInterval.End.ConvertToEorzea().DateTime.ToString("HH:mm", CultureInfo.InvariantCulture));
				((ImU8String)(ref val21)).AppendLiteral(" ET");
				ImGui.Text(val21);
			}
		}
		if (ImGui.CollapsingHeader(ImU8String.op_Implicit("Visited Nodes"), (ImGuiTreeNodeFlags)0))
		{
			foreach (uint visitedNode in GatherBuddy.AutoGather.VisitedNodes)
			{
				ImU8String val22 = new ImU8String(0, 1);
				((ImU8String)(ref val22)).AppendFormatted<uint>(visitedNode);
				ImGui.Text(val22);
			}
		}
		if (ImGui.CollapsingHeader(ImU8String.op_Implicit("Far Nodes Seen So Far"), (ImGuiTreeNodeFlags)0))
		{
			foreach (Vector3 item in GatherBuddy.AutoGather.FarNodesSeenSoFar)
			{
				ImU8String val23 = new ImU8String(0, 1);
				((ImU8String)(ref val23)).AppendFormatted<Vector3>(item);
				ImGui.Text(val23);
			}
		}
		if (ImGui.CollapsingHeader(ImU8String.op_Implicit("Items to Gather"), (ImGuiTreeNodeFlags)0))
		{
			foreach (GatherTarget item2 in GatherBuddy.AutoGather.ItemsToGather)
			{
				ImU8String val24 = new ImU8String(48, 4);
				((ImU8String)(ref val24)).AppendLiteral("Item: ");
				((ImU8String)(ref val24)).AppendFormatted<MultiString>(item2.Item.Name);
				((ImU8String)(ref val24)).AppendLiteral("; Location: ");
				((ImU8String)(ref val24)).AppendFormatted<string>(item2.Location.Name);
				((ImU8String)(ref val24)).AppendLiteral("; Valid until: ");
				((ImU8String)(ref val24)).AppendFormatted<string>((item2.Time == TimeInterval.Always) ? "Always" : item2.Time.End.ConvertToEorzea().DateTime.ToString("HH:mm", CultureInfo.InvariantCulture));
				((ImU8String)(ref val24)).AppendLiteral(" ET; Quantity: ");
				((ImU8String)(ref val24)).AppendFormatted<uint>(item2.Quantity);
				ImGui.Text(val24);
				if (item2.Time == TimeInterval.Always || item2.Node == null)
				{
					continue;
				}
				NodeType nodeType = item2.Node.NodeType;
				if (nodeType == NodeType.Unspoiled || nodeType == NodeType.Legendary || nodeType == NodeType.Clouded)
				{
					ImGui.SameLine();
					ImU8String val25 = new ImU8String(14, 1);
					((ImU8String)(ref val25)).AppendLiteral("Mark Visited##");
					((ImU8String)(ref val25)).AppendFormatted<uint>(item2.Item.ItemId);
					if (ImGui.Button(val25, default(Vector2)))
					{
						GatherBuddy.AutoGather.DebugMarkVisited(item2);
					}
				}
			}
		}
		GatheringReader gatheringWindowReader = GatherBuddy.AutoGather.GatheringWindowReader;
		if (ImGui.CollapsingHeader(ImU8String.op_Implicit("Gather Window Reader"), (ImGuiTreeNodeFlags)0))
		{
			StringBuilder stringBuilder = new StringBuilder();
			if (gatheringWindowReader != null)
			{
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder3 = stringBuilder2;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(9, 1, stringBuilder2);
				handler.AppendLiteral("Touched: ");
				handler.AppendFormatted(gatheringWindowReader.Touched);
				stringBuilder3.AppendLine(ref handler);
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder4 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder2);
				handler.AppendLiteral("HasUnhidden: ");
				handler.AppendFormatted(gatheringWindowReader.HasUnhidden);
				stringBuilder4.AppendLine(ref handler);
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder5 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(11, 2, stringBuilder2);
				handler.AppendLiteral("Integrty: ");
				handler.AppendFormatted(gatheringWindowReader.IntegrityRemaining);
				handler.AppendLiteral("/");
				handler.AppendFormatted(gatheringWindowReader.IntegrityMax);
				stringBuilder5.AppendLine(ref handler);
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder6 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(25, 1, stringBuilder2);
				handler.AppendLiteral("Quick gathering: ");
				handler.AppendFormatted((!gatheringWindowReader.QuickGatheringAllowed) ? "not" : "");
				handler.AppendLiteral(" allowed");
				stringBuilder6.Append(ref handler);
				if (gatheringWindowReader.QuickGatheringAllowed)
				{
					stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder7 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder2);
					handler.AppendLiteral(", ");
					handler.AppendFormatted((!gatheringWindowReader.QuickGatheringEnabled) ? "not" : "");
					handler.AppendLiteral(" checked");
					stringBuilder7.Append(ref handler);
				}
				if (gatheringWindowReader.QuickGatheringInProgress)
				{
					stringBuilder.Append(", in progress");
				}
				stringBuilder.AppendLine();
				for (int i = 0; i < 8; i++)
				{
					ItemSlot itemSlot = gatheringWindowReader.ItemSlots[i];
					stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder8 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder2);
					handler.AppendLiteral("Slot ");
					handler.AppendFormatted(i);
					handler.AppendLiteral(":");
					stringBuilder8.Append(ref handler);
					if (itemSlot.IsEmpty)
					{
						stringBuilder.AppendLine(" empty;");
						continue;
					}
					stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder9 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(2, 1, stringBuilder2);
					handler.AppendLiteral(" ");
					handler.AppendFormatted((!itemSlot.IsEmpty) ? itemSlot.Item.Name[GatherBuddy.Language] : "None");
					handler.AppendLiteral(";");
					stringBuilder9.Append(ref handler);
					stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder10 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(36, 5, stringBuilder2);
					handler.AppendLiteral(" level: ");
					handler.AppendFormatted(itemSlot.ItemLevel);
					handler.AppendLiteral("; yield: ");
					handler.AppendFormatted(itemSlot.Yield);
					handler.AppendFormatted(itemSlot.HasGivingLandBuff ? "+?" : "");
					handler.AppendLiteral("; chance: ");
					handler.AppendFormatted(itemSlot.GatherChance);
					handler.AppendLiteral("; boon: ");
					handler.AppendFormatted(itemSlot.BoonChance);
					handler.AppendLiteral(";");
					stringBuilder10.Append(ref handler);
					if (itemSlot.IsHidden)
					{
						stringBuilder.Append(" hidden;");
					}
					if (itemSlot.IsRare)
					{
						stringBuilder.Append(" rare;");
					}
					if (itemSlot.HasBonus)
					{
						stringBuilder.Append(" bonus;");
					}
					if (itemSlot.IsCollectable)
					{
						stringBuilder.Append(" collectable;");
					}
					stringBuilder.AppendLine();
				}
			}
			else
			{
				stringBuilder.AppendLine("Not ready");
			}
			ImGui.TextWrapped(ImU8String.op_Implicit(stringBuilder.ToString()));
		}
		AutoGatherUI.DrawDebugTables();
	}

	private void DrawReflectionDebug()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_0072: Unknown result type (might be due to invalid IL or missing references)
		if (ImGui.CollapsingHeader(ImU8String.op_Implicit("Reflection"), (ImGuiTreeNodeFlags)0))
		{
			Reflection.ArtisanExporter artisanExporter = GatherBuddy.AutoGather.ArtisanExporter;
			ImU8String val = default(ImU8String);
			((ImU8String)(ref val))._002Ector(26, 1);
			((ImU8String)(ref val)).AppendLiteral("Artisan Assembly Enabled: ");
			((ImU8String)(ref val)).AppendFormatted<bool>(artisanExporter.ArtisanAssemblyEnabled);
			ImGui.Text(val);
			if (artisanExporter.TouchArtisanAssembly)
			{
				ImU8String val2 = default(ImU8String);
				((ImU8String)(ref val2))._002Ector(18, 1);
				((ImU8String)(ref val2)).AppendLiteral("Artisan Instance: ");
				((ImU8String)(ref val2)).AppendFormatted<IDalamudPlugin>(artisanExporter.ArtisanAssemblyInstance);
				ImGui.Text(val2);
			}
			DrawCosmicFishDataButton();
		}
	}

	private static void DrawCosmicFishDataButton()
	{
		//IL_0348: Unknown result type (might be due to invalid IL or missing references)
		//IL_0217: Unknown result type (might be due to invalid IL or missing references)
		//IL_021c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0220: Unknown result type (might be due to invalid IL or missing references)
		//IL_0225: Unknown result type (might be due to invalid IL or missing references)
		ImGui.PushItemWidth(100f);
		bool shouldAppend;
		Utf8StringHandler<LabelStringHandlerBuffer> label = new Utf8StringHandler<LabelStringHandlerBuffer>(20, 1, out shouldAppend);
		if (shouldAppend && label.AppendLiteral("Start ID: ") && label.AppendFormatted(GatherBuddy.GameData.FishingSpots.GetValueOrDefault(_startId)?.Name))
		{
			label.AppendLiteral("###startid");
		}
		else
			_ = 0;
		ImUtf8.InputScalar(ref label, ref _startId, 0u, 0u, (ImGuiInputTextFlags)0);
		Utf8StringHandler<LabelStringHandlerBuffer> label2 = new Utf8StringHandler<LabelStringHandlerBuffer>(16, 1, out shouldAppend);
		if (shouldAppend && label2.AppendLiteral("End ID: ") && label2.AppendFormatted(GatherBuddy.GameData.FishingSpots.GetValueOrDefault(_endId)?.Name))
		{
			label2.AppendLiteral("###endid");
		}
		else
			_ = 0;
		ImUtf8.InputScalar(ref label2, ref _endId, 0u, 0u, (ImGuiInputTextFlags)0);
		ImGui.PopItemWidth();
		if (!ImUtf8.Button("Copy Most Recent Unknown Fish Data"u8))
		{
			return;
		}
		string value = $"{"Patch"}.{Enum.GetValues<Patch>().Last()}";
		string text = "";
		ImmutableArray<FishingSpot>.Enumerator enumerator = GatherBuddy.GameData.FishingSpots.Values.GetEnumerator();
		while (enumerator.MoveNext())
		{
			FishingSpot current = enumerator.Current;
			if (current.Id < _startId || current.Id > _endId || current.Items.Length == 0)
			{
				continue;
			}
			Match match = CosmicMissionRegex().Match(current.Name);
			uint num = 0u;
			string text2 = current.Name;
			if (match.Success)
			{
				string value2 = match.Groups[1].Value;
				num = uint.Parse(match.Groups[2].Value);
				WKSMissionUnit? rowOrDefault = Dalamud.GameData.GetExcelSheet<WKSMissionUnit>((ClientLanguage?)null, (string)null).GetRowOrDefault(num);
				object obj;
				if (!rowOrDefault.HasValue)
				{
					obj = null;
				}
				else
				{
					WKSMissionUnit valueOrDefault = rowOrDefault.GetValueOrDefault();
					ReadOnlySeString name = ((WKSMissionUnit)(ref valueOrDefault)).Name;
					obj = ((ReadOnlySeString)(ref name)).ExtractText();
				}
				if (obj == null)
				{
					obj = "Unknown";
				}
				text2 = value2 + " " + (string?)obj;
			}
			text = text + "\n        // " + text2 + "\n";
			Fish[] items = current.Items;
			foreach (Fish fish in items)
			{
				text += $"        data.Apply({fish.ItemId}, {value}) // {fish.Name}\n";
				text += "            .Bait(data)\n";
				if (num != 0)
				{
					text += $"            .Mission(data, {num})\n";
				}
				text += "            .Bite(data, HookSet.Unknown, BiteType.Unknown);\n";
			}
		}
		ImGui.SetClipboardText(ImU8String.op_Implicit(text));
	}

	private void DrawFishTab()
	{
		using (ImRaii.PushId("Fish"))
		{
			using ImRaii.IEndObject endObject = ImRaii.TabItem("Fish");
			ImGuiUtil.HoverTooltip("There are plenty of fish in the sea. And the air. And the sand. And the lava. And space, for some reason.\n Gotta catch'em all!\nEnough information about fish to get you started, and for everything else there's TeamCraft!", (ImGuiHoveredFlags)0);
			if (!(!endObject))
			{
				_fishTable.ExtraHeight = (GatherBuddy.Config.ShowStatusLine ? ImGui.GetTextLineHeight() : 0f);
				_fishTable.Draw(ImGui.GetTextLineHeightWithSpacing());
				DrawStatusLine(_fishTable, "Fish");
				DrawClippy();
			}
		}
	}

	private void DrawTimeInput(string label, float width, int value, Action<int> setter)
	{
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0092: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a6: Unknown result type (might be due to invalid IL or missing references)
		int num = value / 60;
		int num2 = value % 60;
		using (ImRaii.Group())
		{
			using (ImRaii.PushId(label))
			{
				ImGui.SetNextItemWidth(width);
				using ImRaii.Style style = ImRaii.PushStyle((ImGuiStyleVar)13, Vector2.One * 2f * ImGuiHelpers.GlobalScale);
				bool num3 = ImGui.DragInt(ImU8String.op_Implicit("##hour"), ref num, 0.05f, 0, 23, ImU8String.op_Implicit("%02d"), (ImGuiSliderFlags)16);
				ImGui.SameLine();
				ImGui.Text(ImU8String.op_Implicit(":"));
				ImGui.SameLine();
				style.Pop();
				ImGui.SetNextItemWidth(width);
				if (num3 | ImGui.DragInt(ImU8String.op_Implicit("##minute"), ref num2, 0.2f, 0, 59, ImU8String.op_Implicit("%02d"), (ImGuiSliderFlags)16))
				{
					int num4 = System.Math.Clamp(num * 60 + num2, 0, 1439);
					if (num4 != value)
					{
						setter(num4);
					}
				}
			}
		}
	}

	private void DrawTimeInput(int fromValue, int toValue, Action<int, int> setter)
	{
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		float width = 20f * ImGuiHelpers.GlobalScale;
		using (ImRaii.Group())
		{
			ImGui.Text(ImU8String.op_Implicit(" from "));
			ImGui.SameLine();
			DrawTimeInput("##from", width, fromValue, delegate(int v)
			{
				setter(v, toValue);
			});
			ImGui.SameLine();
			ImGui.Text(ImU8String.op_Implicit(" to "));
			ImGui.SameLine();
			DrawTimeInput("##to", width, toValue, delegate(int v)
			{
				setter(fromValue, v);
			});
			ImGui.SameLine();
			ImGui.Text(ImU8String.op_Implicit(" Eorzea Time"));
		}
	}

	private static void DrawLocationTooltip(ILocation? loc)
	{
		//IL_00cb: Unknown result type (might be due to invalid IL or missing references)
		if (loc != null && ImGui.IsItemHovered())
		{
			string text = string.Join("\n", loc.Gatherables.Select((IGatherable g) => g.Name[GatherBuddy.Language])) ?? "";
			if (loc is GatheringNode gatheringNode)
			{
				text = $"{loc.Territory.Name}\n{loc.GatheringType}\n{gatheringNode.Times.PrintHours()}\n{text}";
			}
			ImGui.SetTooltip(ImU8String.op_Implicit(text));
		}
	}

	private static void DrawLocationInput(TimedGroup group, int nodeIdx, TimedGroupNode node)
	{
		if (DrawLocationInput(node.Item, node.PreferLocation, out ILocation ret) && _plugin.GatherGroupManager.ChangeGroupNodeLocation(group, nodeIdx, ret))
		{
			_plugin.GatherGroupManager.Save();
		}
	}

	private void DrawGatherGroupNode(TimedGroup group, ref int idx, int minutes)
	{
		//IL_00db: Unknown result type (might be due to invalid IL or missing references)
		//IL_0165: Unknown result type (might be due to invalid IL or missing references)
		//IL_0310: Unknown result type (might be due to invalid IL or missing references)
		//IL_031a: Unknown result type (might be due to invalid IL or missing references)
		//IL_02cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_02d6: Unknown result type (might be due to invalid IL or missing references)
		TimedGroupNode timedGroupNode = group.Nodes[idx];
		using (ImRaii.PushId(idx))
		{
			int i = idx;
			int annotationEditIdx = _gatherGroupCache.AnnotationEditIdx;
			ImGui.TableNextColumn();
			if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61944), IconButtonSize, "Delete this item.", disabled: false, icon: true) && _plugin.GatherGroupManager.ChangeGroupNode(group, i, null, null, null, null, delete: true))
			{
				idx--;
				_plugin.GatherGroupManager.Save();
				_gatherGroupCache.SetDirty();
			}
			ImGui.TableNextColumn();
			if (_gatherGroupCache.GatherableSelector.Draw(timedGroupNode.Item.Name[GatherBuddy.Language], out var newIdx, (ImGuiComboFlags)0) && _plugin.GatherGroupManager.ChangeGroupNode(group, i, GatherGroupCache.AllGatherables[newIdx], null, null, null, delete: false))
			{
				_plugin.GatherGroupManager.Save();
			}
			_gatherGroupCache.Selector.CreateDropSource(new GatherGroupDragDropData(group, timedGroupNode, i), timedGroupNode.Item.Name[GatherBuddy.Language]);
			_gatherGroupCache.Selector.CreateDropTarget(delegate(GatherGroupDragDropData d)
			{
				_plugin.GatherGroupManager.MoveNode(group, d.NodeIdx, i);
			});
			ImGui.TableNextColumn();
			DrawTimeInput(timedGroupNode.EorzeaStartMinute, timedGroupNode.EorzeaEndMinute, delegate(int from, int to)
			{
				if (_plugin.GatherGroupManager.ChangeGroupNode(group, i, null, from, to, null, delete: false))
				{
					_plugin.GatherGroupManager.Save();
					_gatherGroupCache.SetDirty();
				}
			});
			ImGui.TableNextColumn();
			DrawLocationInput(group, i, timedGroupNode);
			ImGui.TableNextColumn();
			int num = timedGroupNode.Length();
			ImGuiUtil.DrawTextButton($"{num} minutes", Vector2.Zero, (minutes < num) ? ColorId.WarningBg.Value() : ImGui.GetColorU32((ImGuiCol)7));
			if (minutes < num)
			{
				HoverTooltip($"{num - minutes} minutes are overwritten by overlap with earlier items.");
			}
			ImGui.TableNextColumn();
			string annotation = timedGroupNode.Annotation;
			if (_gatherGroupCache.AnnotationEditIdx != i)
			{
				ImGuiComponents.HelpMarker((annotation.Length > 0) ? annotation : "No annotation. Right-click to edit.");
				if (ImGui.IsItemClicked((ImGuiMouseButton)1))
				{
					_gatherGroupCache.AnnotationEditIdx = i;
					ImGui.SetKeyboardFocusHere();
				}
				ImGui.SameLine();
				using (ImRaii.PushStyle((ImGuiStyleVar)0, 0f))
				{
					ImGui.SetNextItemWidth(0f);
					ImGui.InputTextWithHint(ImU8String.op_Implicit("##annotation"), ImU8String.op_Implicit(string.Empty), ref annotation, 256, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
					return;
				}
			}
			ImGui.SetNextItemWidth(400f * ImGuiHelpers.GlobalScale);
			if (ImGui.InputTextWithHint(ImU8String.op_Implicit("##annotation"), ImU8String.op_Implicit("Annotation..."), ref annotation, 256, (ImGuiInputTextFlags)32, (ImGuiInputTextCallbackDelegate)null) && _plugin.GatherGroupManager.ChangeGroupNode(group, i, null, null, null, annotation, delete: false))
			{
				_plugin.GatherGroupManager.Save();
			}
			if (annotationEditIdx == _gatherGroupCache.AnnotationEditIdx && !ImGui.IsItemActive())
			{
				_gatherGroupCache.AnnotationEditIdx = -1;
			}
		}
	}

	private static void DrawMissingTimesHint(bool missingTimes)
	{
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		if (missingTimes)
		{
			ImGuiStylePtr style = ImGui.GetStyle();
			ImGuiUtil.DrawTextButton("Not all minutes have a corresponding item.", new Vector2(0f - ((ImGuiStylePtr)(ref style)).WindowPadding.X, 0f), ColorId.WarningBg.Value());
		}
	}

	private void DrawGatherGroupNodeTable(TimedGroup group)
	{
		List<short> list = _gatherGroupCache.UpdateItemPerMinute(group);
		DrawMissingTimesHint(list[0] > 0);
		using ImRaii.IEndObject endObject = ImRaii.Table("##nodes", 6, (ImGuiTableFlags)16785408);
		if (!endObject)
		{
			return;
		}
		for (int i = 0; i < group.Nodes.Count; i++)
		{
			DrawGatherGroupNode(group, ref i, list[i + 1]);
		}
		int newIdx = _gatherGroupCache.NewItemIdx;
		ImGui.TableNextColumn();
		if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61543), IconButtonSize, "Add new item...", disabled: false, icon: true))
		{
			IGatherable gatherable = GatherGroupCache.AllGatherables[newIdx];
			if (gatherable.InternalLocationId > 0)
			{
				IReadOnlyList<ILocation> locations = gatherable.Locations;
				if (locations.Count == 1 && locations[0] is GatheringNode gatheringNode)
				{
					bool flag = false;
					foreach (var item3 in gatheringNode.Times.AllUptimes())
					{
						uint item = item3.StartHour;
						uint item2 = item3.EndHour;
						flag |= _plugin.GatherGroupManager.ChangeGroupNode(group, group.Nodes.Count, gatherable, (int)(item * 60), (int)(item2 * 60), null, delete: false);
					}
					if (flag)
					{
						_gatherGroupCache.SetDirty();
						_plugin.GatherGroupManager.Save();
					}
				}
			}
			else if (_plugin.GatherGroupManager.ChangeGroupNode(group, group.Nodes.Count, gatherable, null, null, null, delete: false))
			{
				_gatherGroupCache.SetDirty();
				_plugin.GatherGroupManager.Save();
			}
		}
		ImGui.TableNextColumn();
		if (_gatherGroupCache.GatherableSelector.Draw(newIdx, out newIdx, (ImGuiComboFlags)0))
		{
			_gatherGroupCache.NewItemIdx = newIdx;
		}
		ImGui.TableNextColumn();
		ImGui.TableNextColumn();
	}

	private void DrawNameField(TimedGroup group)
	{
		string newText;
		bool flag = ImGuiUtil.DrawEditButtonText(0, group.Name, out newText, ref _gatherGroupCache.NameEdit, IconButtonSize, SetInputWidth, 64);
		if (newText.Length == 0)
		{
			ImGui.SameLine();
			ImGuiUtil.DrawTextButton("Name can not be empty.", Vector2.Zero, ColorId.WarningBg.Value());
			flag = false;
		}
		else if (newText != group.Name && _plugin.GatherGroupManager.Groups.ContainsKey(newText.ToLowerInvariant().Trim()))
		{
			ImGui.SameLine();
			ImGuiUtil.DrawTextButton("Name is already in use.", Vector2.Zero, ColorId.WarningBg.Value());
			flag = false;
		}
		if (flag && _plugin.GatherGroupManager.RenameGroup(group, newText))
		{
			_plugin.GatherGroupManager.Save();
		}
	}

	private void DrawDescField(TimedGroup group)
	{
		if (ImGuiUtil.DrawEditButtonText(1, group.Description, out string newText, ref _gatherGroupCache.DescriptionEdit, IconButtonSize, 2f * SetInputWidth, 128) && !(newText == group.Description) && _plugin.GatherGroupManager.ChangeDescription(group, newText))
		{
			_plugin.GatherGroupManager.Save();
		}
	}

	private void DrawGatherGroup(TimedGroup group)
	{
		using (ImRaii.PushId(group.Name))
		{
			DrawNameField(group);
			DrawDescField(group);
			ImGui.NewLine();
			DrawGatherGroupNodeTable(group);
		}
	}

	private void DrawGatherGroupHeaderLine()
	{
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0178: Unknown result type (might be due to invalid IL or missing references)
		//IL_017d: Unknown result type (might be due to invalid IL or missing references)
		//IL_019b: Unknown result type (might be due to invalid IL or missing references)
		if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61637), IconButtonSize, "Copy current Gather Group to clipboard.", _gatherGroupCache.Selector.Current == null, icon: true))
		{
			TimedGroup current = _gatherGroupCache.Selector.Current;
			try
			{
				ImGui.SetClipboardText(ImU8String.op_Implicit(current.ToConfig().ToBase64()));
				Communicator.PrintClipboardMessage("Gather Group ", current.Name);
			}
			catch (Exception e)
			{
				Communicator.PrintClipboardMessage("Gather Group ", current.Name, e);
			}
		}
		if (ImGuiUtil.DrawDisabledButton("Create Auto-Gather List", Vector2.Zero, "Create a new Auto-Gather List from this gather group.", _gatherGroupCache.Selector.Current == null))
		{
			AutoGatherList list = new AutoGatherList(_gatherGroupCache.Selector.Current);
			_plugin.AutoGatherListsManager.AddList(list);
		}
		if (ImGuiUtil.DrawDisabledButton("Create Window Preset", Vector2.Zero, "Create a new Gather Window Preset from this gather group.", _gatherGroupCache.Selector.Current == null))
		{
			GatherWindowPreset preset = new GatherWindowPreset(_gatherGroupCache.Selector.Current);
			_plugin.GatherWindowManager.AddPreset(preset);
		}
		if (ImGuiUtil.DrawDisabledButton("Create Alarms", Vector2.Zero, "Create a new Alarm Group from this gather group.", _gatherGroupCache.Selector.Current == null))
		{
			AlarmGroup alarmGroup = new AlarmGroup(_gatherGroupCache.Selector.Current);
			_plugin.AlarmManager.AddGroup(alarmGroup);
		}
		ImGuiIOPtr iO = ImGui.GetIO();
		bool keyCtrl = ((ImGuiIOPtr)(ref iO)).KeyCtrl;
		using ImRaii.Color color = ImRaii.PushColor((ImGuiCol)22, 2147524608u, keyCtrl);
		if (ImGui.Button(ImU8String.op_Implicit("Restore Default Groups"), default(Vector2)) && keyCtrl && _plugin.GatherGroupManager.SetDefaults(restore: true))
		{
			_gatherGroupCache.Selector.TryRestoreCurrent();
			_plugin.GatherGroupManager.Save();
		}
		color.Pop();
		ImGuiUtil.HoverTooltip(_gatherGroupCache.DefaultGroupTooltip, (ImGuiHoveredFlags)0);
		ImGui.SameLine();
		ImGuiComponents.HelpMarker("Use /gathergroup [name] [optional:minute offset] to call a group.\nThis will /gather the item that is up currently (or [minute offset] eorzea minutes in the future).\nIf times for multiple items overlap, the first item from top to bottom will be gathered.");
	}

	private void DrawGatherGroupTab()
	{
		using (ImRaii.PushId("Gather Groups"))
		{
			using ImRaii.IEndObject endObject = ImRaii.TabItem("Gather Groups");
			ImGuiUtil.HoverTooltip("Do you really need to catch a Dirty Herry from 8PM to 10PM but gather mythril ore otherwise?\nSet up your own gather groups! You can even share them with others!", (ImGuiHoveredFlags)0);
			if (!endObject)
			{
				return;
			}
			_gatherGroupCache.Selector.Draw(SelectorWidth);
			ImGui.SameLine();
			ItemDetailsWindow.Draw("Group Details", DrawGatherGroupHeaderLine, delegate
			{
				if (_gatherGroupCache.Selector.Current != null)
				{
					DrawGatherGroup(_gatherGroupCache.Selector.Current);
				}
			});
		}
	}

	private void DrawGatherWindowPresetHeaderLine()
	{
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61637), IconButtonSize, "Copy current gather window preset to clipboard.", _gatherWindowCache.Selector.Current == null, icon: true))
		{
			GatherWindowPreset current = _gatherWindowCache.Selector.Current;
			try
			{
				ImGui.SetClipboardText(ImU8String.op_Implicit(new GatherWindowPreset.Config(current).ToBase64()));
				Communicator.PrintClipboardMessage("Gather window preset ", current.Name);
			}
			catch (Exception e)
			{
				Communicator.PrintClipboardMessage("Gather window preset ", current.Name, e);
			}
		}
		if (ImGuiUtil.DrawDisabledButton("Create Alarms", Vector2.Zero, "Create a new Alarm Group from this gather window preset.", _gatherWindowCache.Selector.Current == null))
		{
			AlarmGroup alarmGroup = new AlarmGroup(_gatherWindowCache.Selector.Current);
			_plugin.AlarmManager.AddGroup(alarmGroup);
		}
		ImGuiComponents.HelpMarker("If not sorting the Gather Window by uptimes, items are uniquely added in order of enabled preset, then order of item in preset.\nYou can drag and draw presets in the list to move them.\nYou can drag and draw items in a specific preset to move them.\nYou can drag and draw an item onto a different preset from the selector to add it to that preset and remove it from the current.\nIn the Gather Window itself, you can hold Control and Right-Click an item to delete it from the preset it comes from. If this removes the last item in a preset, the preset will also be removed.");
	}

	private void DrawGatherWindowPreset(GatherWindowPreset preset)
	{
		//IL_00b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ea: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_010d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0112: Unknown result type (might be due to invalid IL or missing references)
		//IL_01bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0211: Unknown result type (might be due to invalid IL or missing references)
		if (ImGuiUtil.DrawEditButtonText(0, _gatherWindowCache.EditName ? preset.Name : CheckUnnamed(preset.Name), out string newText, ref _gatherWindowCache.EditName, IconButtonSize, SetInputWidth, 64))
		{
			_plugin.GatherWindowManager.ChangeName(preset, newText);
		}
		if (ImGuiUtil.DrawEditButtonText(1, _gatherWindowCache.EditDesc ? preset.Description : CheckUndescribed(preset.Description), out string newText2, ref _gatherWindowCache.EditDesc, IconButtonSize, 2f * SetInputWidth, 128))
		{
			_plugin.GatherWindowManager.ChangeDescription(preset, newText2);
		}
		bool enabled = preset.Enabled;
		if (ImGui.Checkbox(ImU8String.op_Implicit("Enabled##preset"), ref enabled) && enabled != preset.Enabled)
		{
			_plugin.GatherWindowManager.TogglePreset(preset);
		}
		ImGui.NewLine();
		float cursorPosX = ImGui.GetCursorPosX();
		ImGuiStylePtr style = ImGui.GetStyle();
		ImGui.SetCursorPosX(cursorPosX - ((ImGuiStylePtr)(ref style)).ItemInnerSpacing.X);
		style = ImGui.GetStyle();
		using ImRaii.IEndObject endObject = ImRaii.ListBox("##gatherWindowList", new Vector2(-1.5f * ((ImGuiStylePtr)(ref style)).ItemSpacing.X, -1f));
		if (!endObject)
		{
			return;
		}
		for (int i = 0; i < preset.Items.Count; i++)
		{
			using (ImRaii.PushId(i))
			{
				using ImRaii.IEndObject endObject2 = ImRaii.Group();
				IGatherable gatherable = preset.Items[i];
				if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61944), IconButtonSize, "Delete this item from the preset...", disabled: false, icon: true))
				{
					_plugin.GatherWindowManager.RemoveItem(preset, i--);
				}
				ImGui.SameLine();
				if (_gatherGroupCache.GatherableSelector.Draw(gatherable.Name[GatherBuddy.Language], out var newIdx, (ImGuiComboFlags)0))
				{
					_plugin.GatherWindowManager.ChangeItem(preset, GatherGroupCache.AllGatherables[newIdx], i);
				}
				endObject2.Dispose();
				_gatherWindowCache.Selector.CreateDropSource(new GatherWindowDragDropData(preset, gatherable, i), gatherable.Name[GatherBuddy.Language]);
				int localIdx = i;
				_gatherWindowCache.Selector.CreateDropTarget(delegate(GatherWindowDragDropData d)
				{
					_plugin.GatherWindowManager.MoveItem(d.Preset, d.ItemIdx, localIdx);
				});
			}
		}
		if (ImGuiUtil.DrawDisabledButton(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61543), IconButtonSize, "Add this item at the end of the preset, if it is not already included...", preset.Items.Contains(GatherGroupCache.AllGatherables[_gatherWindowCache.NewGatherableIdx]), icon: true))
		{
			_plugin.GatherWindowManager.AddItem(preset, GatherGroupCache.AllGatherables[_gatherWindowCache.NewGatherableIdx]);
		}
		ImGui.SameLine();
		if (_gatherGroupCache.GatherableSelector.Draw(_gatherWindowCache.NewGatherableIdx, out var newIdx2, (ImGuiComboFlags)0))
		{
			_gatherWindowCache.NewGatherableIdx = newIdx2;
		}
	}

	private void DrawGatherWindowTab()
	{
		using (ImRaii.PushId("GatherWindow"))
		{
			using ImRaii.IEndObject endObject = ImRaii.TabItem("Gather Window");
			ImGuiUtil.HoverTooltip("Config window too big? Why can't you hold all this information?\nPrepare a small window with only those items that actually interest you!", (ImGuiHoveredFlags)0);
			if (!endObject)
			{
				return;
			}
			_gatherWindowCache.Selector.Draw(SelectorWidth);
			ImGui.SameLine();
			ItemDetailsWindow.Draw("Preset Details", DrawGatherWindowPresetHeaderLine, delegate
			{
				if (_gatherWindowCache.Selector.Current != null)
				{
					DrawGatherWindowPreset(_gatherWindowCache.Selector.Current);
				}
			});
		}
	}

	private void DrawLastAlarm(bool which, string failureText)
	{
		//IL_007e: Unknown result type (might be due to invalid IL or missing references)
		(Alarm, ILocation, TimeInterval)? tuple = (which ? _plugin.AlarmManager.LastItemAlarm : _plugin.AlarmManager.LastFishAlarm);
		if (!tuple.HasValue)
		{
			ImGuiUtil.DrawDisabledButton(failureText, _headerCache.AlarmButtonSize, "Click to /gather this alarm.", disabled: true);
			return;
		}
		var (alarm, location, timeInterval) = tuple.Value;
		if (ImGuiUtil.DrawDisabledButton((alarm.Name.Any() ? alarm.Name : alarm.Item.Name[GatherBuddy.Language]) + "###" + (which ? "itemAlarm" : "fishAlarm"), description: $"Click to /gather this alarm.\n{location.Name} - {location.ClosestAetheryte?.Name ?? "None"}\n{timeInterval.Start.LocalTime}\n{timeInterval.End.LocalTime}", size: _headerCache.AlarmButtonSize, disabled: false))
		{
			if (which)
			{
				_plugin.Executor.GatherItemByName("alarm");
			}
			else
			{
				_plugin.Executor.GatherFishByName("alarm");
			}
		}
	}

	private void DrawLastItemAlarm()
	{
		DrawLastAlarm(which: true, "No Item Alarm Triggered");
	}

	private void DrawLastFishAlarm()
	{
		DrawLastAlarm(which: false, "No Fish Alarm Triggered");
	}

	private void DrawAlarmRow()
	{
		using (ImRaii.Group())
		{
			ImGui.SameLine();
			ConfigFunctions.DrawAlarmToggle();
			ImGui.SameLine();
			_headerCache.AlarmButtonSize = (ImGui.GetContentRegionAvail().X - ItemSpacing.X) / 2f * Vector2.UnitX;
			DrawLastItemAlarm();
			ImGui.SameLine();
			DrawLastFishAlarm();
		}
	}

	private static void DrawEorzeaTime(string time)
	{
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0073: Unknown result type (might be due to invalid IL or missing references)
		//IL_0092: Unknown result type (might be due to invalid IL or missing references)
		ImGuiUtil.DrawTextButton(time, Vector2.UnitY * WeatherIconSize.Y, ColorId.HeaderEorzeaTime.Value());
		if (ImGui.IsItemHovered())
		{
			using (ImRaii.Tooltip())
			{
				ImGui.TextUnformatted(ImU8String.op_Implicit("If this does not correspond to your in-game Eorzea Time, verify that your windows system time is accurate."));
				ImU8String val = new ImU8String(27, 1);
				((ImU8String)(ref val)).AppendLiteral("Next Aldenard Ocean Route: ");
				((ImU8String)(ref val)).AppendFormatted<OceanRoute>(OceanUptime.NextOceanRoute(OceanArea.Aldenard, TimeStamp.UtcNow));
				ImGui.TextUnformatted(val);
				ImU8String val2 = new ImU8String(25, 1);
				((ImU8String)(ref val2)).AppendLiteral("Next Othard Ocean Route: ");
				((ImU8String)(ref val2)).AppendFormatted<OceanRoute>(OceanUptime.NextOceanRoute(OceanArea.Othard, TimeStamp.UtcNow));
				ImGui.TextUnformatted(val2);
			}
		}
	}

	private static void DrawNextEorzeaHour(string hour, Vector2 size)
	{
		ImGuiUtil.DrawTextButton(hour, size, ColorId.HeaderNextHour.Value());
	}

	private static void DrawIconTint(global::GatherBuddy.Structs.Weather weather, ISharedImmediateTexture? icon, Vector2 size, Vector4 tint)
	{
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		IDalamudTextureWrap val = default(IDalamudTextureWrap);
		Exception ex = default(Exception);
		if (icon != null && icon.TryGetWrap(ref val, ref ex))
		{
			ImGui.Image(val.Handle, size, Vector2.Zero, Vector2.One, tint);
			bool isEnabled;
			HoverTooltipStringHandler tooltip = new HoverTooltipStringHandler(3, 2, out isEnabled);
			if (isEnabled)
			{
				tooltip.AppendFormatted(weather.Name);
				tooltip.AppendLiteral(" (");
				tooltip.AppendFormatted(weather.Id);
				tooltip.AppendLiteral(")");
			}
			ImGuiUtil.HoverTooltip(tooltip);
		}
		else
		{
			ImGui.Dummy(size);
		}
	}

	private static void DrawIcon(global::GatherBuddy.Structs.Weather weather, ISharedImmediateTexture? wrap, Vector2 size)
	{
		DrawIconTint(weather, wrap, size, Vector4.One);
	}

	private void DrawNextWeather(string nextWeather)
	{
		using ImRaii.Style style = ImRaii.PushStyle((ImGuiStyleVar)13, Vector2.Zero);
		DrawIconTint(_headerCache.LastWeather, _headerCache.LastWeatherIcon, WeatherIconSize, _headerCache.LastWeatherTint);
		ImGui.SameLine();
		DrawIcon(_headerCache.CurrentWeather, _headerCache.CurrentWeatherIcon, WeatherIconSize);
		style.Pop();
		ImGui.SameLine();
		ImGuiUtil.DrawTextButton(nextWeather, Vector2.UnitY * WeatherIconSize.Y, ColorId.HeaderWeather.Value());
		ImGui.SameLine();
		DrawIcon(_headerCache.NextWeather, _headerCache.NextWeatherIcon, WeatherIconSize);
	}

	private void DrawTimeRow()
	{
		//IL_00c0: Unknown result type (might be due to invalid IL or missing references)
		TimeStamp serverTime = GatherBuddy.Time.ServerTime;
		long num = (serverTime.SyncToEorzeaHour().AddEorzeaHours(1L) - GatherBuddy.Time.ServerTime) / 1000;
		long num2 = num / 60;
		long num3 = (serverTime.SyncToEorzeaWeather().AddEorzeaHours(8L) - GatherBuddy.Time.ServerTime) / 1000;
		long num4 = num3 / 60;
		num -= num2 * 60;
		num3 -= num4 * 60;
		string text = $"  {num4:D2}:{num3:D2} Min.  ";
		float x = 0f - (ImGui.CalcTextSize(ImU8String.op_Implicit(text), false, -1f).X + (WeatherIconSize.X + ItemSpacing.X + FramePadding.X) * 3f);
		_headerCache.UpdateCurrentTerritory();
		using (ImRaii.Group())
		{
			DrawEorzeaTime($"ET {GatherBuddy.Time.EorzeaHourOfDay:D2}:{GatherBuddy.Time.EorzeaMinuteOfHour:D2}");
			ImGui.SameLine();
			DrawNextEorzeaHour($"{num2:D2}:{num:D2} Min to next hour.", new Vector2(x, WeatherIconSize.Y));
			ImGui.SameLine();
			DrawNextWeather(text);
		}
	}

	private void DrawHeader()
	{
		DrawAlarmRow();
		ImGui.Dummy(HorizontalSpace);
		DrawTimeRow();
		ImGui.Dummy(HorizontalSpace);
	}

	private void DrawItemTab()
	{
		using (ImRaii.PushId("Gatherables"))
		{
			using ImRaii.IEndObject endObject = ImRaii.TabItem("Gatherables");
			ImGuiUtil.HoverTooltip("Breaking rocks with a pickaxe or felling trees counts as gathering, why do you ask?\nFind all information about botanist and miner items you could ever need.", (ImGuiHoveredFlags)0);
			if (!(!endObject))
			{
				_itemTable.ExtraHeight = (GatherBuddy.Config.ShowStatusLine ? ImGui.GetTextLineHeight() : 0f);
				_itemTable.Draw(ImGui.GetTextLineHeightWithSpacing());
				DrawStatusLine(_itemTable, "Items");
				DrawClippy();
			}
		}
	}

	private void DrawLocationsTab()
	{
		using (ImRaii.PushId("Locations"))
		{
			using ImRaii.IEndObject endObject = ImRaii.TabItem("Locations");
			ImGuiUtil.HoverTooltip("Default locations getting you down?\nSet up custom aetherytes or map marker locations for specific nodes.", (ImGuiHoveredFlags)0);
			if (!(!endObject))
			{
				_locationTable.Draw(ImGui.GetFrameHeightWithSpacing());
			}
		}
	}

	private void DrawRecordTab()
	{
		//IL_0214: Unknown result type (might be due to invalid IL or missing references)
		//IL_0263: Unknown result type (might be due to invalid IL or missing references)
		//IL_038d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0181: Unknown result type (might be due to invalid IL or missing references)
		using (ImUtf8.PushId("Fish Records"u8))
		{
			using TabItem tabItem = ImUtf8.TabItem("Fish Records"u8, (ImGuiTabItemFlags)0);
			ImUtf8.HoverTooltip("The records of my fishing prowess have been greatly exaggerated.\nFind, cleanup and share all data you have collected while fishing."u8);
			if (!tabItem)
			{
				return;
			}
			_recordTable.Draw(ImGui.GetTextLineHeightWithSpacing());
			Vector2 vector = ImUtf8.CalcTextSize("00000000"u8);
			vector.Y = 0f;
			Vector2 size = vector;
			if (_recordTable.CurrentItems != _recordTable.TotalItems)
			{
				ImGuiUtil.DrawTextButton($"{_recordTable.CurrentItems}", size, ImGui.GetColorU32((ImGuiCol)21), ColorId.AvailableItem.Value());
			}
			else
			{
				ImGuiUtil.DrawTextButton($"{_recordTable.CurrentItems}", size, ImGui.GetColorU32((ImGuiCol)21));
			}
			ImGui.SameLine();
			if (ImUtf8.Button("Cleanup"u8))
			{
				_plugin.FishRecorder.RemoveDuplicates();
				_plugin.FishRecorder.RemoveInvalid();
			}
			ImUtf8.HoverTooltip("Delete all entries that were marked as invalid for some reason,\nas well as all entries that have a duplicate (with the same content id and timestamp).\nUsually, there should be none such entries.\nUse at your own risk, no backup will be created automatically."u8);
			ImGui.SameLine();
			try
			{
				if (ImUtf8.Button("Copy to Clipboard"u8))
				{
					ImGui.SetClipboardText(ImU8String.op_Implicit(_plugin.FishRecorder.ExportBase64()));
				}
				ImUtf8.HoverTooltip("Export all fish records to your clipboard, to share them with other people. This may be a lot"u8);
			}
			catch
			{
			}
			ImGui.SameLine();
			try
			{
				if (ImUtf8.Button("Import from Clipboard"u8))
				{
					_plugin.FishRecorder.ImportBase64(ImGui.GetClipboardText());
				}
				ImUtf8.HoverTooltip("Import a set of fish records shared with you from your clipboard. Should automatically skip duplicates."u8);
			}
			catch
			{
			}
			ImGui.SameLine();
			try
			{
				if (ImUtf8.Button("Export JSON"u8))
				{
					ImGui.OpenPopup(ImU8String.op_Implicit("FileNamePopup"), (ImGuiPopupFlags)0);
					WriteJson = true;
				}
				ImUtf8.HoverTooltip("Given a path, export all records as a single JSON file."u8);
			}
			catch
			{
			}
			ImGui.SameLine();
			try
			{
				if (ImUtf8.Button("Export TSV"u8))
				{
					ImGui.OpenPopup(ImU8String.op_Implicit("FileNamePopup"), (ImGuiPopupFlags)0);
					WriteTsv = true;
				}
				ImUtf8.HoverTooltip("Given a path, export all records as a single TSV file."u8);
			}
			catch
			{
			}
			ImGui.SameLine();
			try
			{
				if (ImUtf8.Button("Copy Caught Fish JSON"u8))
				{
					Fish[] array = GatherBuddy.GameData.Fishes.Values.Where((Fish f) => f.InLog && f.FishingSpots.Count > 0).ToArray();
					uint[] array2 = (from f in array
						where GatherBuddy.FishLog.IsUnlocked(f)
						select f.ItemId).ToArray();
					Communicator.PrintClipboardMessage("List of ", $"{array2.Length}/{array.Length} caught fish ");
					ImGui.SetClipboardText(ImU8String.op_Implicit(JsonConvert.SerializeObject((object)array2, (Formatting)1)));
				}
			}
			catch
			{
			}
			string newName = string.Empty;
			if (!ImGuiUtil.OpenNameField("FileNamePopup", ref newName) || newName.Length <= 0)
			{
				return;
			}
			if (WriteJson)
			{
				try
				{
					FileInfo file = new FileInfo(newName);
					_plugin.FishRecorder.ExportJson(file);
				}
				catch
				{
				}
				WriteJson = false;
			}
			if (!WriteTsv)
			{
				return;
			}
			bool isEnabled;
			try
			{
				string contents = _recordTable.CreateTsv();
				File.WriteAllText(newName, contents);
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(27, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Exported ");
					builder.AppendFormatted(_recordTable.TotalItems);
					builder.AppendLiteral(" fish records to ");
					builder.AppendFormatted(newName);
					builder.AppendLiteral(".");
				}
				logger.Information(builder);
			}
			catch (Exception t)
			{
				Logger log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.WarningInterpolatedStringHandler builder2 = new Logger.WarningInterpolatedStringHandler(31, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("Could not export tsv file to ");
					builder2.AppendFormatted(newName);
					builder2.AppendLiteral(":\n");
					builder2.AppendFormatted(t);
				}
				logger2.Warning(builder2);
			}
			WriteTsv = false;
		}
	}

	private static string CosmicHandler(FishingSpot spot)
	{
		ReadOnlySpan<char> readOnlySpan = spot.Name.AsSpan();
		if (readOnlySpan.EndsWith(')'))
		{
			int length = readOnlySpan.Length;
			int num = length - 5;
			if (ushort.TryParse(readOnlySpan.Slice(num, length - 1 - num), out var result))
			{
				readOnlySpan = readOnlySpan.Slice(0, readOnlySpan.Length - 8);
				return $"{readOnlySpan} ({Missions[result].Name})";
			}
		}
		return $"{readOnlySpan}";
	}

	private void DrawSelectorDropdown()
	{
		if (_fishingSpotCombo == null)
		{
			List<FishingSpot> items = Locations.Values.ToList();
			_fishingSpotCombo = new ClippedSelectableCombo<FishingSpot>("FishingSpotSelector", "Fishing Spot", 500f, items, CosmicHandler);
		}
		if (_fishingSpotCombo.Draw(_selectedFishingSpotIdx, out var newIdx, (ImGuiComboFlags)0))
		{
			_selectedFishingSpotIdx = newIdx;
			_selectedSpot = Locations.Values[_selectedFishingSpotIdx];
			GatherBuddy.Config.FishStatsSelectedIdx = _selectedFishingSpotIdx;
			GatherBuddy.Config.Save();
		}
	}

	private void DrawCopier()
	{
		string text = GenerateSpotReport();
		bool shouldAppend;
		Utf8StringHandler<LabelStringHandlerBuffer> label = new Utf8StringHandler<LabelStringHandlerBuffer>(20, 1, out shouldAppend);
		if (shouldAppend && label.AppendLiteral("Copy Fish Stats for "))
		{
			label.AppendFormatted(CosmicHandler(_selectedSpot));
		}
		else
			_ = 0;
		if (ImUtf8.Button(ref label))
		{
			ImUtf8.SetClipboardText(text.AsSpan());
		}
		ImUtf8.HoverTooltip(text.AsSpan());
	}

	private string GenerateSpotReport()
	{
		//IL_01b6: Unknown result type (might be due to invalid IL or missing references)
		List<IGrouping<uint, FishRecord>> list = (from r in _records
			where r.SpotId == _selectedSpot.Id && r != null && r.HasCatch && r.HasBait
			group r by r.BaitId into g
			orderby g.First().Bait
			select g).ToList();
		StringBuilder stringBuilder = new StringBuilder();
		ReadOnlySpan<char> readOnlySpan = _selectedSpot.Name.AsSpan();
		ushort num = 0;
		if (readOnlySpan.EndsWith(')'))
		{
			int length = readOnlySpan.Length;
			int num2 = length - 5;
			if (ushort.TryParse(readOnlySpan.Slice(num2, length - 1 - num2), out var result))
			{
				num = result;
				readOnlySpan = readOnlySpan.Slice(0, readOnlySpan.Length - 8);
			}
		}
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(10, 1, stringBuilder2);
		handler.AppendLiteral("Location: ");
		handler.AppendFormatted(readOnlySpan);
		stringBuilder3.AppendLine(ref handler);
		if (num > 0)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(9, 1, stringBuilder2);
			handler.AppendLiteral("Mission: ");
			handler.AppendFormatted(Missions[num].Name);
			stringBuilder4.AppendLine(ref handler);
		}
		stringBuilder.AppendLine("Collection Method: GatherBuddy Report Generator");
		stringBuilder.AppendLine("");
		foreach (IGrouping<uint, FishRecord> item2 in list)
		{
			List<FishRecord> list2 = item2.ToList();
			uint baitId = list2[0].BaitId;
			Bait value2;
			Fish value3;
			string value = (GatherBuddy.GameData.Bait.TryGetValue(baitId, out value2) ? value2.Name : (GatherBuddy.GameData.Fishes.TryGetValue(baitId, out value3) ? ("Mooch - " + new Bait(value3.ItemData).Name) : Bait.Unknown.Name));
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder2);
			handler.AppendLiteral("Bait: ");
			handler.AppendFormatted(value);
			stringBuilder5.AppendLine(ref handler);
			Dictionary<uint, int> fishIdToIndex = _selectedSpot.Items.Select((Fish fish2, int index) => new { fish2.FishId, index }).ToDictionary(x => x.FishId, x => x.index);
			foreach (IGrouping<uint, FishRecord> item3 in (from r in list2
				group r by r.CatchId).OrderBy(delegate(IGrouping<uint, FishRecord> g)
			{
				uint fishId = g.First().Catch.FishId;
				return fishIdToIndex.GetValueOrDefault(fishId, int.MaxValue);
			}).ToList())
			{
				List<FishRecord> list3 = item3.ToList();
				Fish fish = list3[0].Catch;
				if (list3.Count == 0)
				{
					stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder6 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder2);
					handler.AppendFormatted(fish.Name);
					handler.AppendLiteral(":\n- (0 Caught)");
					stringBuilder6.AppendLine(ref handler);
					continue;
				}
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder7 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(1, 1, stringBuilder2);
				handler.AppendFormatted(fish.Name);
				handler.AppendLiteral(":");
				stringBuilder7.AppendLine(ref handler);
				if (GatherBuddy.Config.EnableReportTime)
				{
					List<FishRecord> list4 = list3.Where((FishRecord r) => (!r.Flags.HasLure() || r.Flags.HasValidLure()) && !r.Flags.HasFlag(Effects.Chum)).ToList();
					if (list4.Count == 0)
					{
						stringBuilder.AppendLine("- No valid time data.");
					}
					else
					{
						float num3 = (float)(int)list4.Min((FishRecord r) => r.Bite) / 1000f;
						float value4 = (float)(int)list4.Max((FishRecord r) => r.Bite) / 1000f;
						List<FishRecord> list5 = list4.Where((FishRecord r) => r.Flags.HasFlag(Effects.ValidLure)).ToList();
						bool num4 = list5.Count != 0 && (float)(int)list5.Min((FishRecord r) => r.Bite) / 1000f == num3;
						string text = $"- Times: {num3} - {value4} ({list4.Count} caught)";
						if (num4)
						{
							text += " (Lure Min!)";
						}
						stringBuilder.AppendLine(text);
					}
				}
				Effects[] filterFlags;
				if (GatherBuddy.Config.EnableReportSize)
				{
					filterFlags = new Effects[3]
					{
						Effects.Patience,
						Effects.Patience2,
						Effects.PrizeCatch
					};
					(string, List<ushort>, Dictionary<Effects, int>, int) tuple = Classify(list3.Where((FishRecord r) => !r.Flags.HasFlag(Effects.Large) && !r.Flags.HasFlag(Effects.BigGameFishing)), "Average");
					(string, List<ushort>, Dictionary<Effects, int>, int) tuple2 = Classify(list3.Where((FishRecord r) => r.Flags.HasFlag(Effects.Large) && !r.Flags.HasFlag(Effects.BigGameFishing)), "Large");
					(string, List<ushort>, Dictionary<Effects, int>, int) tuple3 = Classify(list3.Where((FishRecord r) => r.Flags.HasFlag(Effects.BigGameFishing)), "BGF");
					List<string> values = new List<string>
					{
						Format(tuple),
						Format(tuple2),
						Format(tuple3)
					};
					stringBuilder.AppendLine("- Sizes: " + string.Join(" | ", values));
				}
				if (GatherBuddy.Config.EnableReportMulti)
				{
					List<FishRecord> list6 = list3.Where((FishRecord r) => r.Hook == HookSet.DoubleHook).ToList();
					double num5 = ((list6.Count != 0) ? list6.Average((FishRecord r) => r.Amount) : 0.0);
					List<FishRecord> list7 = list3.Where((FishRecord r) => r.Hook == HookSet.TripleHook).ToList();
					double num6 = ((list7.Count != 0) ? list7.Average((FishRecord r) => r.Amount) : 0.0);
					List<string> list8 = new List<string>();
					if (num5 > 0.0)
					{
						list8.Add($"Double Hook Yield: {num5}");
					}
					if (num6 > 0.0)
					{
						list8.Add($"Triple Hook Yield: {num6}");
					}
					if (list8.Count != 0)
					{
						stringBuilder2 = stringBuilder;
						StringBuilder stringBuilder8 = stringBuilder2;
						handler = new StringBuilder.AppendInterpolatedStringHandler(2, 1, stringBuilder2);
						handler.AppendLiteral("- ");
						handler.AppendFormatted(string.Join(" | ", list8));
						stringBuilder8.AppendLine(ref handler);
					}
				}
				(string label, List<ushort> sizes, Dictionary<Effects, int> effectCounts, int count) Classify(IEnumerable<FishRecord> records, string label)
				{
					List<FishRecord> list9 = records.ToList();
					List<ushort> item = list9.Select((FishRecord r) => r.Size).ToList();
					Dictionary<Effects, int> dictionary = new Dictionary<Effects, int>();
					Effects[] array = filterFlags;
					foreach (Effects flag in array)
					{
						dictionary[flag] = list9.Count((FishRecord r) => r.Flags.HasFlag(flag));
					}
					return (label: label, sizes: item, effectCounts: dictionary, count: list9.Count);
				}
				string Format((string label, List<ushort> sizes, Dictionary<Effects, int> effects, int count) group)
				{
					if (group.sizes.Count == 0)
					{
						return "No " + group.label + " Fish";
					}
					float value5 = (float)(int)group.sizes.Min() / 10f;
					float value6 = (float)(int)group.sizes.Max() / 10f;
					string text2 = string.Join(", ", from f in filterFlags
						where @group.effects[f] > 0
						select $"{f}: {@group.effects[f]}");
					return $"{value5} - {value6} ({group.count}" + ((text2 != "") ? (" | [" + text2 + "])") : ")");
				}
			}
			stringBuilder.AppendLine("");
		}
		return stringBuilder.ToString().TrimEnd();
	}

	private void DrawFishingSpotInfo()
	{
		//IL_0157: Unknown result type (might be due to invalid IL or missing references)
		bool shouldAppend;
		Utf8StringHandler<TextStringHandlerBuffer> text = new Utf8StringHandler<TextStringHandlerBuffer>(17, 2, out shouldAppend);
		if (shouldAppend && text.AppendLiteral("Coordinates: (") && text.AppendFormatted(_selectedSpot.IntegralXCoord) && text.AppendLiteral(", ") && text.AppendFormatted(_selectedSpot.IntegralYCoord))
		{
			text.AppendLiteral(")");
		}
		else
			_ = 0;
		ImUtf8.Text(ref text);
		Utf8StringHandler<TextStringHandlerBuffer> text2 = new Utf8StringHandler<TextStringHandlerBuffer>(11, 1, out shouldAppend);
		if (shouldAppend && text2.AppendLiteral("Territory: "))
		{
			text2.AppendFormatted(_selectedSpot.Territory.Name);
		}
		else
			_ = 0;
		ImUtf8.Text(ref text2);
		ImGui.Separator();
		if (_selectedSpot.ClosestAetheryte != null)
		{
			Utf8StringHandler<TextStringHandlerBuffer> text3 = new Utf8StringHandler<TextStringHandlerBuffer>(19, 1, out shouldAppend);
			if (shouldAppend && text3.AppendLiteral("Closest Aetheryte: "))
			{
				text3.AppendFormatted(_selectedSpot.ClosestAetheryte.Name);
			}
			else
				_ = 0;
			ImUtf8.Text(ref text3);
		}
		else
		{
			ImUtf8.Text("No Aetheryte found nearby.".AsSpan());
		}
		ImGui.Separator();
		if (_selectedSpot.Items.Any())
		{
			ImUtf8.Text("Available Fish:".AsSpan());
			Fish[] items = _selectedSpot.Items;
			foreach (Fish fish in items)
			{
				ImUtf8.Text(("- " + fish.Name[GatherBuddy.Language]).AsSpan());
			}
		}
		else
		{
			ImUtf8.Text("No fish available.".AsSpan());
		}
	}

	private void DrawFishInfo()
	{
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		List<FishRecord> source = _records.Where((FishRecord r) => r.HasSpot && r.SpotId == _selectedSpot.Id && r.HasCatch && r.HasBait).ToList();
		foreach (KeyValuePair<uint, List<FishRecord>> item in (from r in source
			group r by r.CatchId).ToDictionary((IGrouping<uint, FishRecord> g) => g.Key, (IGrouping<uint, FishRecord> g) => g.ToList()))
		{
			item.Deconstruct(out var key, out var value);
			uint key2 = key;
			List<FishRecord> list = value;
			Fish valueOrDefault = GatherBuddy.GameData.Fishes.GetValueOrDefault(key2);
			if (valueOrDefault == null)
			{
				continue;
			}
			ImUtf8.Text(valueOrDefault.Name[GatherBuddy.Language].AsSpan(), 4291624806u);
			DrawSizeDistribution(list);
			DrawBiteTimeHistogram(list);
			ImGui.Spacing();
			foreach (KeyValuePair<uint, List<FishRecord>> item2 in (from r in list
				group r by r.BaitId).ToDictionary((IGrouping<uint, FishRecord> g) => g.Key, (IGrouping<uint, FishRecord> g) => g.ToList()))
			{
				item2.Deconstruct(out key, out value);
				uint baitId = key;
				List<FishRecord> list2 = value;
				Bait valueOrDefault2 = GatherBuddy.GameData.Bait.GetValueOrDefault(baitId);
				bool shouldAppend;
				Utf8StringHandler<TextStringHandlerBuffer> text = new Utf8StringHandler<TextStringHandlerBuffer>(6, 1, out shouldAppend);
				if (shouldAppend && text.AppendLiteral("Bait: "))
				{
					text.AppendFormatted(valueOrDefault2?.Name ?? "Unknown");
				}
				else
					_ = 0;
				ImUtf8.BulletText(ref text);
				DrawAmountCaught(list2.Count);
				DrawCatchPercentage(list2, source.Count((FishRecord r) => r.BaitId == baitId));
				ImGui.Separator();
			}
			ImGui.Separator();
		}
	}

	private static void DrawSizeDistribution(List<FishRecord> entries)
	{
		//IL_0242: Unknown result type (might be due to invalid IL or missing references)
		//IL_0247: Unknown result type (might be due to invalid IL or missing references)
		//IL_0350: Unknown result type (might be due to invalid IL or missing references)
		//IL_04a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_04f7: Unknown result type (might be due to invalid IL or missing references)
		//IL_0508: Unknown result type (might be due to invalid IL or missing references)
		//IL_0536: Unknown result type (might be due to invalid IL or missing references)
		//IL_05ec: Unknown result type (might be due to invalid IL or missing references)
		if (entries.Count == 0)
		{
			return;
		}
		float x = new Vector2(ImGui.GetWindowSize().X / 2f, ImGui.GetWindowSize().Y).X;
		int num = int.Min(10, entries.Count);
		float num2 = x * 0.1f;
		float num3 = x - num2;
		float barWidth = num3 / (float)num;
		float num4 = num2 / (float)(num - 1);
		float num5 = 5f * ImGuiHelpers.GlobalScale;
		List<Vector4> list = new List<Vector4>
		{
			new Vector4(0.5f, 0.5f, 0.5f, 1f),
			new Vector4(1f, 1f, 0.3f, 1f),
			new Vector4(0.4f, 0.6f, 1f, 1f)
		};
		float num6 = entries.Min((FishRecord r) => (float)(int)r.Size / 10f);
		float num7 = entries.Max((FishRecord r) => (float)(int)r.Size / 10f);
		float num8 = num7 - num6;
		if (num8 == 0f)
		{
			num6 -= 1f;
			num7 += 1f;
			num8 = num7;
		}
		float num9 = num8 / (float)num;
		(int, int, int)[] array = new(int, int, int)[num];
		foreach (FishRecord entry in entries)
		{
			int num10 = (int)(((float)(int)entry.Size / 10f - num6) / num9);
			if (num10 >= num)
			{
				num10 = num - 1;
			}
			ref(int, int, int) reference = ref array[num10];
			if (entry.Flags.HasFlag(Effects.BigGameFishing))
			{
				reference.Item3++;
			}
			else if (entry.Flags.HasFlag(Effects.Large))
			{
				reference.Item2++;
			}
			else
			{
				reference.Item1++;
			}
		}
		int maxCount = array.Max(((int normal, int large, int bgf) b) => b.normal + b.large + b.bgf);
		ImDrawListPtr drawList = ImGui.GetWindowDrawList();
		Vector2 cursorScreenPos = ImGui.GetCursorScreenPos();
		float textLineHeight = ImGui.GetTextLineHeight();
		Vector2 vector = new Vector2(cursorScreenPos.X + 40f, cursorScreenPos.Y + 150f + textLineHeight * 1.5f);
		ImU8String val = default(ImU8String);
		for (int num11 = 0; num11 <= 5; num11++)
		{
			float num12 = (float)(maxCount * num11) / 5f;
			float num13 = vector.Y - num12 / (float)maxCount * 150f;
			((ImDrawListPtr)(ref drawList)).AddLine(new Vector2(vector.X, num13), new Vector2(vector.X + x, num13), ImGui.GetColorU32((ImGuiCol)5));
			ref ImDrawListPtr reference2 = ref drawList;
			float x2 = vector.X;
			bool shouldAppend;
			Utf8StringHandler<TextStringHandlerBuffer> text = new Utf8StringHandler<TextStringHandlerBuffer>(0, 1, out shouldAppend);
			if (shouldAppend)
			{
				text.AppendFormatted(num12);
			}
			else
				_ = 0;
			Vector2 vector2 = new Vector2(x2 - (ImUtf8.CalcTextSize(ref text).X + num5), num13 - textLineHeight / 2f);
			uint colorU = ImGui.GetColorU32((ImGuiCol)0);
			((ImU8String)(ref val))._002Ector(0, 1);
			((ImU8String)(ref val)).AppendFormatted<float>(num12);
			((ImDrawListPtr)(ref reference2)).AddText(vector2, colorU, val);
		}
		for (int num14 = 0; num14 < num; num14++)
		{
			float x3 = vector.X + (float)num14 * (barWidth + num4);
			float yPos = vector.Y;
			var (count, count2, count3) = array[num14];
			DrawStack(ref yPos, count, list[0]);
			DrawStack(ref yPos, count2, list[1]);
			DrawStack(ref yPos, count3, list[2]);
			float num15 = num6 + (float)num14 * num9;
			string obj = $"{num15:F1}";
			string text2 = $"{num15 + num9:F1}";
			string text3 = obj + "-" + text2;
			Vector2 vector3 = ImUtf8.CalcTextSize(text3.AsSpan());
			float x4 = x3 + (barWidth - vector3.X) * 0.5f;
			((ImDrawListPtr)(ref drawList)).AddText(new Vector2(x4, vector.Y + 4f), ImGui.GetColorU32((ImGuiCol)0), ImU8String.op_Implicit(text3));
			void DrawStack(ref float reference3, int num19, Vector4 color)
			{
				if (num19 > 0)
				{
					float num20 = (float)num19 / (float)maxCount * 150f;
					((ImDrawListPtr)(ref drawList)).AddRectFilled(new Vector2(x3, reference3 - num20), new Vector2(x3 + barWidth, reference3), ImGui.ColorConvertFloat4ToU32(color));
					reference3 -= num20;
				}
			}
		}
		((ImDrawListPtr)(ref drawList)).AddText(new Vector2(cursorScreenPos.X + 40f + x * 0.5f - 20f, vector.Y + 20f), ImGui.GetColorU32((ImGuiCol)0), ImU8String.op_Implicit("Size"));
		((ImDrawListPtr)(ref drawList)).AddText(ImGui.GetFont(), ImGui.GetFontSize(), new Vector2(cursorScreenPos.X + 5f, cursorScreenPos.Y), ImGui.GetColorU32((ImGuiCol)0), ImU8String.op_Implicit("Count"), 0f);
		float num16 = vector.X + x + 10f;
		float num17 = cursorScreenPos.Y;
		for (int num18 = 0; num18 < list.Count; num18++)
		{
			string text4 = new List<string> { "Average", "Large", "Big Game Fishing" }[num18] ?? "";
			((ImDrawListPtr)(ref drawList)).AddRectFilled(new Vector2(num16, num17), new Vector2(num16 + textLineHeight, num17 + textLineHeight), ImGui.ColorConvertFloat4ToU32(list[num18]));
			((ImDrawListPtr)(ref drawList)).AddText(new Vector2(num16 + textLineHeight, num17), ImGui.GetColorU32((ImGuiCol)0), ImU8String.op_Implicit(text4));
			num17 += textLineHeight + 4f;
		}
		ImGui.Dummy(new Vector2(40f + x + 100f, 200f));
	}

	private static void DrawAmountCaught(int count)
	{
		bool shouldAppend;
		Utf8StringHandler<TextStringHandlerBuffer> text = new Utf8StringHandler<TextStringHandlerBuffer>(14, 1, out shouldAppend);
		if (shouldAppend && text.AppendLiteral("Caught: ") && text.AppendFormatted(count))
		{
			text.AppendLiteral(" times");
		}
		else
			_ = 0;
		ImUtf8.Text(ref text);
	}

	private static void DrawCatchPercentage(List<FishRecord> entries, int baitTotal)
	{
		float value = (float)entries.Count / (float)baitTotal * 100f;
		bool shouldAppend;
		Utf8StringHandler<TextStringHandlerBuffer> text = new Utf8StringHandler<TextStringHandlerBuffer>(27, 1, out shouldAppend);
		if (shouldAppend && text.AppendLiteral("Percent of baited catches: "))
		{
			text.AppendFormatted(value, "F2");
		}
		else
			_ = 0;
		ImUtf8.Text(ref text);
	}

	private static void DrawBiteTimeHistogram(List<FishRecord> entries)
	{
		//IL_043d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0442: Unknown result type (might be due to invalid IL or missing references)
		//IL_04fe: Unknown result type (might be due to invalid IL or missing references)
		//IL_052f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0abb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ac7: Unknown result type (might be due to invalid IL or missing references)
		//IL_0af5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a25: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a69: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b6d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bd3: Unknown result type (might be due to invalid IL or missing references)
		//IL_0cc2: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c93: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ce8: Unknown result type (might be due to invalid IL or missing references)
		//IL_08bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_091a: Unknown result type (might be due to invalid IL or missing references)
		//IL_091f: Unknown result type (might be due to invalid IL or missing references)
		//IL_092a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0989: Unknown result type (might be due to invalid IL or missing references)
		//IL_098e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0999: Unknown result type (might be due to invalid IL or missing references)
		//IL_08de: Unknown result type (might be due to invalid IL or missing references)
		//IL_0906: Unknown result type (might be due to invalid IL or missing references)
		if (entries.Count == 0)
		{
			return;
		}
		float x = new Vector2(ImGui.GetWindowSize().X / 2f, ImGui.GetWindowSize().Y).X;
		int num = System.Math.Min(10, entries.Count);
		float num2 = x * 0.1f;
		float num3 = (x - num2) / (float)num;
		float num4 = num2 / (float)(num - 1);
		float num5 = 5f * ImGuiHelpers.GlobalScale;
		List<uint> list = (from id in entries.Select((FishRecord e) => e.BaitId).Distinct()
			orderby id
			select id).ToList();
		Dictionary<uint, Vector4> dictionary = new Dictionary<uint, Vector4>();
		Vector4[] array = new Vector4[7]
		{
			new Vector4(0.4f, 0.6f, 1f, 1f),
			new Vector4(1f, 0.7f, 0.2f, 1f),
			new Vector4(0.6f, 1f, 0.6f, 1f),
			new Vector4(1f, 0.4f, 0.4f, 1f),
			new Vector4(1f, 1f, 0.3f, 1f),
			new Vector4(0.7f, 0.5f, 1f, 1f),
			new Vector4(0.4f, 1f, 0.9f, 1f)
		};
		for (int num6 = 0; num6 < list.Count; num6++)
		{
			dictionary[list[num6]] = array[num6 % array.Length];
		}
		List<uint> list2 = new List<uint>
		{
			ImGui.ColorConvertFloat4ToU32(new Vector4(0f, 0.5f, 1f, 1f)),
			ImGui.ColorConvertFloat4ToU32(new Vector4(1f, 0.6f, 0.6f, 1f)),
			ImGui.ColorConvertFloat4ToU32(new Vector4(1f, 0.3f, 0.3f, 1f)),
			ImGui.ColorConvertFloat4ToU32(new Vector4(0.6f, 0f, 0f, 1f)),
			ImGui.ColorConvertFloat4ToU32(new Vector4(0.6f, 1f, 0.6f, 1f)),
			ImGui.ColorConvertFloat4ToU32(new Vector4(0.3f, 1f, 0.3f, 1f)),
			ImGui.ColorConvertFloat4ToU32(new Vector4(0f, 0.5f, 0f, 1f))
		};
		float num7 = entries.Min((FishRecord e) => (float)(int)e.Bite / 1000f);
		float num8 = (entries.Max((FishRecord e) => (float)(int)e.Bite / 1000f) - num7) / (float)num;
		List<Dictionary<uint, List<FishRecord>>> list3 = new List<Dictionary<uint, List<FishRecord>>>();
		for (int num9 = 0; num9 < num; num9++)
		{
			list3.Add(new Dictionary<uint, List<FishRecord>>());
		}
		foreach (FishRecord entry in entries)
		{
			int num10 = (int)(((float)(int)entry.Bite / 1000f - num7) / num8);
			if (num10 < 0)
			{
				num10 = 0;
			}
			else if (num10 >= num)
			{
				num10 = num - 1;
			}
			Dictionary<uint, List<FishRecord>> dictionary2 = list3[num10];
			if (!dictionary2.TryGetValue(entry.BaitId, out var value))
			{
				value = new List<FishRecord>();
				dictionary2[entry.BaitId] = value;
			}
			value.Add(entry);
		}
		int num11 = (from dict in list3
			where dict.Count > 0
			select dict.Values.Sum((List<FishRecord> e) => e.Count)).DefaultIfEmpty(0).Max();
		ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
		Vector2 cursorScreenPos = ImGui.GetCursorScreenPos();
		float textLineHeight = ImGui.GetTextLineHeight();
		Vector2 vector = new Vector2(cursorScreenPos.X + 40f, cursorScreenPos.Y + 150f + textLineHeight * 1.5f);
		for (int num12 = 0; num12 <= 5; num12++)
		{
			float num13 = (float)(num11 * num12) / 5f;
			float num14 = vector.Y - num13 / (float)num11 * 150f;
			((ImDrawListPtr)(ref windowDrawList)).AddLine(new Vector2(vector.X, num14), new Vector2(vector.X + x, num14), ImGui.GetColorU32((ImGuiCol)5));
			string text = $"{num13:0}";
			((ImDrawListPtr)(ref windowDrawList)).AddText(new Vector2(vector.X - (ImGui.CalcTextSize(ImU8String.op_Implicit(text), false, -1f).X + num5), num14 - textLineHeight / 2f), ImGui.GetColorU32((ImGuiCol)0), ImU8String.op_Implicit(text));
		}
		for (int num15 = 0; num15 < num; num15++)
		{
			float num16 = vector.X + (float)num15 * (num3 + num4);
			float num17 = vector.Y;
			foreach (uint item in list)
			{
				if (!list3[num15].ContainsKey(item) || !list3[num15].TryGetValue(item, out var value2) || value2.Count == 0)
				{
					continue;
				}
				float num18 = (float)value2.Count / (float)num11 * 150f;
				uint num19 = ImGui.ColorConvertFloat4ToU32(dictionary[item]);
				Vector2 vector2 = new Vector2(num16 + num3, num17);
				List<int> list4 = new List<int>
				{
					value2.Count((FishRecord e) => !e.Flags.HasFlag(Effects.Chum) && !e.Flags.HasFlag(Effects.AmbitiousLure1) && !e.Flags.HasFlag(Effects.AmbitiousLure2) && !e.Flags.HasFlag(Effects.ModestLure1) && !e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => e.Flags.HasFlag(Effects.Chum) && !e.Flags.HasFlag(Effects.AmbitiousLure1) && !e.Flags.HasFlag(Effects.AmbitiousLure2) && !e.Flags.HasFlag(Effects.ModestLure1) && !e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => e.Flags.HasFlag(Effects.Chum) && e.Flags.HasFlag(Effects.AmbitiousLure1) && !e.Flags.HasFlag(Effects.AmbitiousLure2) && !e.Flags.HasFlag(Effects.ModestLure1) && !e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => e.Flags.HasFlag(Effects.Chum) && !e.Flags.HasFlag(Effects.AmbitiousLure1) && e.Flags.HasFlag(Effects.AmbitiousLure2) && !e.Flags.HasFlag(Effects.ModestLure1) && !e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => e.Flags.HasFlag(Effects.Chum) && e.Flags.HasFlag(Effects.AmbitiousLure1) && e.Flags.HasFlag(Effects.AmbitiousLure2) && !e.Flags.HasFlag(Effects.ModestLure1) && !e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => e.Flags.HasFlag(Effects.Chum) && !e.Flags.HasFlag(Effects.AmbitiousLure1) && !e.Flags.HasFlag(Effects.AmbitiousLure2) && e.Flags.HasFlag(Effects.ModestLure1) && !e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => e.Flags.HasFlag(Effects.Chum) && !e.Flags.HasFlag(Effects.AmbitiousLure1) && !e.Flags.HasFlag(Effects.AmbitiousLure2) && !e.Flags.HasFlag(Effects.ModestLure1) && e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => e.Flags.HasFlag(Effects.Chum) && !e.Flags.HasFlag(Effects.AmbitiousLure1) && !e.Flags.HasFlag(Effects.AmbitiousLure2) && e.Flags.HasFlag(Effects.ModestLure1) && e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => !e.Flags.HasFlag(Effects.Chum) && e.Flags.HasFlag(Effects.AmbitiousLure1) && !e.Flags.HasFlag(Effects.AmbitiousLure2) && !e.Flags.HasFlag(Effects.ModestLure1) && !e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => !e.Flags.HasFlag(Effects.Chum) && !e.Flags.HasFlag(Effects.AmbitiousLure1) && e.Flags.HasFlag(Effects.AmbitiousLure2) && !e.Flags.HasFlag(Effects.ModestLure1) && !e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => !e.Flags.HasFlag(Effects.Chum) && e.Flags.HasFlag(Effects.AmbitiousLure1) && e.Flags.HasFlag(Effects.AmbitiousLure2) && !e.Flags.HasFlag(Effects.ModestLure1) && !e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => !e.Flags.HasFlag(Effects.Chum) && !e.Flags.HasFlag(Effects.AmbitiousLure1) && !e.Flags.HasFlag(Effects.AmbitiousLure2) && e.Flags.HasFlag(Effects.ModestLure1) && !e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => !e.Flags.HasFlag(Effects.Chum) && !e.Flags.HasFlag(Effects.AmbitiousLure1) && !e.Flags.HasFlag(Effects.AmbitiousLure2) && !e.Flags.HasFlag(Effects.ModestLure1) && e.Flags.HasFlag(Effects.ModestLure2)),
					value2.Count((FishRecord e) => !e.Flags.HasFlag(Effects.Chum) && !e.Flags.HasFlag(Effects.AmbitiousLure1) && !e.Flags.HasFlag(Effects.AmbitiousLure2) && e.Flags.HasFlag(Effects.ModestLure1) && e.Flags.HasFlag(Effects.ModestLure2))
				};
				for (int num20 = 0; num20 < list4.Count; num20++)
				{
					int num21 = list4[num20];
					if (num21 > 0)
					{
						Vector2 vector3 = new Vector2(num16, vector2.Y);
						vector2.Y -= (float)num21 / (float)num11 * 150f;
						((ImDrawListPtr)(ref windowDrawList)).AddRectFilled(vector3, vector2, num19);
						if (num20 >= 1 && num20 <= 7)
						{
							DrawHatchedRectDown(vector3, vector2, 10f, windowDrawList, list2[0]);
						}
						if (num20 >= 2 && num20 <= 7)
						{
							DrawHatchedRectUp(vector3, vector2, 10f, windowDrawList, list2[num20 - 1]);
						}
						else if (num20 >= 8 && num20 <= 13)
						{
							DrawHatchedRectUp(vector3, vector2, 10f, windowDrawList, list2[num20 - 7]);
						}
						ImU8String val = new ImU8String(0, 1);
						((ImU8String)(ref val)).AppendFormatted<int>(num21);
						Vector2 vector4 = ImGui.CalcTextSize(val, false, -1f);
						Vector2 vector5 = new Vector2(num16 + num3 / 2f - vector4.X / 2f, vector3.Y - (float)num21 / (float)num11 * 150f / 2f - vector4.Y / 2f);
						uint colorU = ImGui.GetColorU32((ImGuiCol)0);
						ImU8String val2 = new ImU8String(0, 1);
						((ImU8String)(ref val2)).AppendFormatted<int>(num21);
						((ImDrawListPtr)(ref windowDrawList)).AddText(vector5, colorU, val2);
					}
				}
				num17 -= num18;
			}
			float num22 = num7 + (float)num15 * num8;
			float value3 = num22 + num8;
			string text2 = $"{num22:F1}-{value3:F1}";
			float x2 = num16 + (num3 - ImGui.CalcTextSize(ImU8String.op_Implicit(text2), false, -1f).X) * 0.5f;
			((ImDrawListPtr)(ref windowDrawList)).AddText(new Vector2(x2, vector.Y + 4f), ImGui.GetColorU32((ImGuiCol)0), ImU8String.op_Implicit(text2));
		}
		((ImDrawListPtr)(ref windowDrawList)).AddText(new Vector2(cursorScreenPos.X + 40f + x * 0.5f - 20f, vector.Y + 20f), ImGui.GetColorU32((ImGuiCol)0), ImU8String.op_Implicit("Bite Time"));
		((ImDrawListPtr)(ref windowDrawList)).AddText(ImGui.GetFont(), ImGui.GetFontSize(), new Vector2(cursorScreenPos.X + 5f, cursorScreenPos.Y), ImGui.GetColorU32((ImGuiCol)0), ImU8String.op_Implicit("Count"), 0f);
		float num23 = vector.X + x + 10f;
		float num24 = cursorScreenPos.Y;
		foreach (uint item2 in list)
		{
			Bait value4;
			Fish value5;
			string text3 = (GatherBuddy.GameData.Bait.TryGetValue(item2, out value4) ? value4.Name : (GatherBuddy.GameData.Fishes.TryGetValue(item2, out value5) ? new Bait(value5.ItemData).Name : Bait.Unknown.Name)) ?? "";
			((ImDrawListPtr)(ref windowDrawList)).AddRectFilled(new Vector2(num23, num24), new Vector2(num23 + textLineHeight, num24 + textLineHeight), ImGui.ColorConvertFloat4ToU32(dictionary[item2]));
			((ImDrawListPtr)(ref windowDrawList)).AddText(new Vector2(num23 + textLineHeight, num24), ImGui.GetColorU32((ImGuiCol)0), ImU8String.op_Implicit(text3));
			num24 += textLineHeight + 4f;
		}
		for (int num25 = 0; num25 < list2.Count; num25++)
		{
			string text4 = new List<string> { "Chum", "AmbitiousLure1", "AmbitiousLure2", "AmbitiousLure3", "ModestLure1", "ModestLure2", "ModestLure3" }[num25] ?? "";
			if (num25 == 0)
			{
				DrawHatchedRectDown(new Vector2(num23, num24), new Vector2(num23 + textLineHeight, num24 + textLineHeight), 4f, windowDrawList, list2[num25]);
			}
			else
			{
				DrawHatchedRectUp(new Vector2(num23, num24), new Vector2(num23 + textLineHeight, num24 + textLineHeight), 4f, windowDrawList, list2[num25]);
			}
			((ImDrawListPtr)(ref windowDrawList)).AddText(new Vector2(num23 + textLineHeight, num24), ImGui.GetColorU32((ImGuiCol)0), ImU8String.op_Implicit(text4));
			num24 += textLineHeight + 4f;
		}
		ImGui.Dummy(new Vector2(40f + x + 100f, 200f));
	}

	private void DrawStatsPageTab()
	{
		if (!GatherBuddy.Config.EnableFishStats)
		{
			return;
		}
		_records = _plugin.FishRecorder.Records;
		using (ImUtf8.PushId("Fishing Spots Stats"u8))
		{
			using TabItem tabItem = ImUtf8.TabItem("Fishing Spots Stats"u8, (ImGuiTabItemFlags)0);
			ImUtf8.HoverTooltip("Aggregator of Fish Record data in a presentable format"u8);
			if (!tabItem)
			{
				return;
			}
			using Child child = ImUtf8.Child(""u8, Vector2.Zero, border: false, (ImGuiWindowFlags)0);
			if (!(!child))
			{
				DrawSelectorDropdown();
				DrawCopier();
				DrawFishingSpotInfo();
				if (GatherBuddy.Config.EnableFishStatsGraphs)
				{
					DrawFishInfo();
				}
			}
		}
	}

	private static void DrawHatchedRectUp(Vector2 from, Vector2 to, float thickness, ImDrawListPtr drawList, uint colorFlag)
	{
		Vector2 vector = new Vector2(System.Math.Min(from.X, to.X), System.Math.Min(from.Y, to.Y));
		Vector2 vector2 = new Vector2(System.Math.Max(from.X, to.X), System.Math.Max(from.Y, to.Y));
		((ImDrawListPtr)(ref drawList)).AddRectFilled(vector, vector2, 0u);
		((ImDrawListPtr)(ref drawList)).PushClipRect(vector, vector2, true);
		float num = vector2.Y - vector.Y;
		float num2 = vector2.X - vector.X;
		int num3 = (int)((num + num2) / thickness);
		float num4 = thickness / 2f;
		Vector2 vector3 = new Vector2(vector.X, vector.Y + num4);
		Vector2 vector4 = new Vector2(vector2.X, vector.Y + num4 - num2);
		for (int i = 0; i < num3; i++)
		{
			((ImDrawListPtr)(ref drawList)).AddQuadFilled(vector3, new Vector2(vector3.X, vector3.Y - num4), vector4, new Vector2(vector4.X, vector4.Y + num4), colorFlag);
			vector3.Y += thickness;
			vector4.Y += thickness;
		}
		((ImDrawListPtr)(ref drawList)).PopClipRect();
		((ImDrawListPtr)(ref drawList)).AddRect(vector, vector2, colorFlag);
	}

	private static void DrawHatchedRectDown(Vector2 from, Vector2 to, float thickness, ImDrawListPtr drawList, uint colorFlag)
	{
		Vector2 vector = new Vector2(System.Math.Min(from.X, to.X), System.Math.Min(from.Y, to.Y));
		Vector2 vector2 = new Vector2(System.Math.Max(from.X, to.X), System.Math.Max(from.Y, to.Y));
		((ImDrawListPtr)(ref drawList)).AddRectFilled(vector, vector2, 0u);
		((ImDrawListPtr)(ref drawList)).PushClipRect(vector, vector2, true);
		float num = vector2.Y - vector.Y;
		float num2 = vector2.X - vector.X;
		int num3 = (int)((num + num2) / thickness);
		float num4 = thickness / 2f;
		Vector2 vector3 = new Vector2(vector.X, vector.Y + num4 - num2);
		Vector2 vector4 = new Vector2(vector2.X, vector.Y + num4);
		for (int i = -1; i < num3; i++)
		{
			((ImDrawListPtr)(ref drawList)).AddQuadFilled(vector3, new Vector2(vector3.X, vector3.Y - num4), vector4, new Vector2(vector4.X, vector4.Y + num4), colorFlag);
			vector3.Y += thickness;
			vector4.Y += thickness;
		}
		((ImDrawListPtr)(ref drawList)).PopClipRect();
		((ImDrawListPtr)(ref drawList)).AddRect(vector, vector2, colorFlag);
	}

	private static void SetupValues()
	{
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		Scale = ImGuiHelpers.GlobalScale;
		ImGuiStylePtr style = ImGui.GetStyle();
		ItemSpacing = ((ImGuiStylePtr)(ref style)).ItemSpacing;
		style = ImGui.GetStyle();
		FramePadding = ((ImGuiStylePtr)(ref style)).FramePadding;
		SelectorWidth = System.Math.Max(ImGui.GetWindowSize().X * 0.15f, 225f * Scale);
		SetInputWidth = 200f * ImGuiHelpers.GlobalScale;
		TextHeight = ImGui.GetTextLineHeight();
		TextHeightSpacing = ImGui.GetTextLineHeightWithSpacing();
		IconSize = ImGuiHelpers.ScaledVector2(40f, 40f);
		WeatherIconSize = ImGuiHelpers.ScaledVector2(30f, 30f);
		SmallIconSize = ImGuiHelpers.ScaledVector2(20f, 20f);
		LineIconSize = new Vector2(TextHeight, TextHeight);
		IconButtonSize = new Vector2(ImGui.GetFrameHeight(), 0f);
	}

	private static float TextWidth(string text)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		return ImGui.CalcTextSize(ImU8String.op_Implicit(text), false, -1f).X + ItemSpacing.X;
	}

	private void DrawWeatherTab()
	{
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		using (ImRaii.PushId("Weather"))
		{
			using ImRaii.IEndObject endObject = ImRaii.TabItem("Weather");
			ImGuiUtil.HoverTooltip("Yes, 'Gloom' is weather.\nSee the weather forecast in all zones for the following days, as well as the last one.", (ImGuiHoveredFlags)0);
			if (!(!endObject))
			{
				WeatherTable weatherTable = _weatherTable;
				float y = WeatherIconSize.Y;
				ImGuiStylePtr style = ImGui.GetStyle();
				weatherTable.Draw(y + ((ImGuiStylePtr)(ref style)).ItemSpacing.Y);
			}
		}
	}

	internal static bool DrawLocationInput(IGatherable item, ILocation? current, out ILocation? ret)
	{
		//IL_00db: Unknown result type (might be due to invalid IL or missing references)
		float num = SetInputWidth * 0.85f;
		ret = current;
		if (item.Locations.Count == 1)
		{
			using (ImRaii.PushStyle((ImGuiStyleVar)22, new Vector2(0f, 0.5f)))
			{
				ImUtf8.TextFramed(item.Locations[0].Name.AsSpan(), ImGui.GetColorU32((ImGuiCol)7), new Vector2(num, 0f));
				DrawLocationTooltip(item.Locations[0]);
				return false;
			}
		}
		string text = current?.Name ?? "No Preferred Location";
		ImGui.SetNextItemWidth(num);
		using Combo combo = ImUtf8.Combo("##Location"u8, text.AsSpan(), (ImGuiComboFlags)0);
		DrawLocationTooltip(current);
		if (!combo)
		{
			return false;
		}
		bool result = false;
		if (ImGui.Selectable(ImU8String.op_Implicit("No Preferred Location"), current == null, (ImGuiSelectableFlags)0, default(Vector2)))
		{
			ret = null;
			result = true;
		}
		int num2 = 0;
		foreach (ILocation location in item.Locations)
		{
			using (ImUtf8.PushId(num2++))
			{
				if (ImUtf8.Selectable(location.Name.AsSpan(), location.Id == (current?.Id ?? 0), (ImGuiSelectableFlags)0))
				{
					ret = location;
					result = true;
				}
				DrawLocationTooltip(location);
			}
		}
		return result;
	}

	internal static void DrawTimeInterval(TimeInterval uptime, bool uptimeDependency = false, bool rightAligned = true)
	{
		string timeString;
		uint num = (uptime.ToTimeString(GatherBuddy.Time.ServerTime, shortString: false, out timeString) ? ((!uptimeDependency) ? ColorId.AvailableItem.Value() : ColorId.DependentAvailableFish.Value()) : ((!uptimeDependency) ? ColorId.UpcomingItem.Value() : ColorId.DependentUpcomingFish.Value()));
		uint color = num;
		using ImRaii.Color color2 = ImRaii.PushColor((ImGuiCol)0, color);
		if (rightAligned)
		{
			ImUtf8.TextRightAligned(timeString.AsSpan());
		}
		else
		{
			ImUtf8.Text(timeString.AsSpan());
		}
		color2.Pop();
		if ((!uptimeDependency && char.IsLetter(timeString[0])) || !ImGui.IsItemHovered())
		{
			return;
		}
		using (ImRaii.Tooltip())
		{
			if (uptimeDependency)
			{
				ImUtf8.TextFramed("Uptime Dependency"u8, 4280295552u);
			}
			if (!char.IsLetter(timeString[0]))
			{
				bool shouldAppend;
				Utf8StringHandler<TextStringHandlerBuffer> text = new Utf8StringHandler<TextStringHandlerBuffer>(2, 3, out shouldAppend);
				if (shouldAppend && text.AppendFormatted(uptime.Start) && text.AppendLiteral("\n") && text.AppendFormatted(uptime.End) && text.AppendLiteral("\n"))
				{
					text.AppendFormatted(uptime.DurationString());
				}
				else
					_ = 0;
				ImUtf8.Text(ref text);
			}
		}
	}

	internal static void HoverTooltip(string text)
	{
		if (!text.StartsWith('\0'))
		{
			ImUtf8.HoverTooltip(text.AsSpan());
		}
	}

	public static void AlignTextToSize(string text, Vector2 size)
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		Vector2 cursorPos = ImGui.GetCursorPos();
		Vector2 obj = cursorPos;
		ImGuiStylePtr style = ImGui.GetStyle();
		ImGui.SetCursorPos(obj + new Vector2(((ImGuiStylePtr)(ref style)).ItemSpacing.X / 2f, (size.Y - ImGui.GetTextLineHeight()) / 2f));
		ImUtf8.Text(text.AsSpan());
		ImGui.SameLine();
		ImGui.SetCursorPosY(cursorPos.Y);
		ImGui.NewLine();
	}

	private static void DrawFormatInput(string label, string tooltip, string oldValue, string defaultValue, Action<string> setValue)
	{
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0098: Unknown result type (might be due to invalid IL or missing references)
		string text = oldValue;
		using (ImRaii.PushId(label))
		{
			ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 50f * Scale);
			if (ImGui.InputText(ImU8String.op_Implicit(string.Empty), ref text, 256, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null) && text != oldValue)
			{
				setValue(text);
				GatherBuddy.Config.Save();
			}
			ImGuiUtil.HoverTooltip(tooltip, (ImGuiHoveredFlags)0);
			if (ImGuiUtil.DrawDisabledButton("Default", Vector2.Zero, defaultValue, defaultValue == oldValue))
			{
				setValue(defaultValue);
				GatherBuddy.Config.Save();
			}
			ImGui.SameLine();
			ImGui.AlignTextToFramePadding();
			ImGui.Text(ImU8String.op_Implicit(label));
		}
	}

	private static void DrawStatusLine<T>(Table<T> table, string name)
	{
		if (!GatherBuddy.Config.ShowStatusLine)
		{
			return;
		}
		ImGui.SameLine();
		using (ImRaii.PushStyle((ImGuiStyleVar)13, Vector2.Zero))
		{
			ImGui.NewLine();
			bool shouldAppend;
			Utf8StringHandler<TextStringHandlerBuffer> text = new Utf8StringHandler<TextStringHandlerBuffer>(12, 3, out shouldAppend);
			if (shouldAppend && text.AppendFormatted(table.CurrentItems) && text.AppendLiteral(" / ") && text.AppendFormatted(table.TotalItems) && text.AppendLiteral(" ") && text.AppendFormatted(name))
			{
				text.AppendLiteral(" Visible");
			}
			else
				_ = 0;
			ImUtf8.Text(ref text);
			if (table.TotalColumns != table.VisibleColumns)
			{
				ImGui.SameLine(0f, 50f * ImGuiHelpers.GlobalScale);
				Utf8StringHandler<TextStringHandlerBuffer> text2 = new Utf8StringHandler<TextStringHandlerBuffer>(15, 1, out shouldAppend);
				if (shouldAppend && text2.AppendFormatted(table.TotalColumns - table.VisibleColumns))
				{
					text2.AppendLiteral(" Columns Hidden");
				}
				else
					_ = 0;
				ImUtf8.Text(ref text2);
			}
			if (!(typeof(T) == typeof(ExtendedFish)))
			{
				return;
			}
			if (File.Exists(GatherBuddy.GameData.OverrideFile))
			{
				ImGui.SameLine(0f, 50f * ImGuiHelpers.GlobalScale);
				if (ImUtf8.SmallButton("Reimport Fish Overrides".AsSpan()) && GatherBuddy.GameData.ReimportOverrides())
				{
					GatherBuddy.UptimeManager.ResetModifiedUptimes();
					foreach (ExtendedFish item in ExtendedFishList.Where((ExtendedFish f) => f.Data.HasOverridenData))
					{
						item.Update();
					}
				}
			}
			using (PopupContextItem popupContextItem = ImUtf8.PopupContextItem("##Context"u8, (ImGuiPopupFlags)1))
			{
				if ((bool)popupContextItem && ImUtf8.MenuItem("Move to Backup"u8))
				{
					try
					{
						File.Move(GatherBuddy.GameData.OverrideFile, Path.ChangeExtension(GatherBuddy.GameData.OverrideFile, ".json.bak"), overwrite: true);
					}
					catch (Exception t)
					{
						Logger log = GatherBuddy.Log;
						Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(50, 1, log, out shouldAppend);
						if (shouldAppend)
						{
							builder.AppendLiteral("Could not move fish data override file to backup:\n");
							builder.AppendFormatted(t);
						}
						log.Error(builder);
					}
				}
			}
			if (GatherBuddy.GameData.OverriddenFish > 0)
			{
				ImGui.SameLine(0f, 50f * ImGuiHelpers.GlobalScale);
				Utf8StringHandler<TextStringHandlerBuffer> text3 = new Utf8StringHandler<TextStringHandlerBuffer>(16, 1, out shouldAppend);
				if (shouldAppend && text3.AppendFormatted(GatherBuddy.GameData.OverriddenFish))
				{
					text3.AppendLiteral(" Fish Overridden");
				}
				else
					_ = 0;
				ImUtf8.Text(ref text3);
			}
		}
	}

	private static void DrawClippy()
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_009e: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b0: Unknown result type (might be due to invalid IL or missing references)
		//IL_013d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0142: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d9: Unknown result type (might be due to invalid IL or missing references)
		//IL_018a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0199: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b7: Unknown result type (might be due to invalid IL or missing references)
		//IL_01cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_01da: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_020c: Unknown result type (might be due to invalid IL or missing references)
		//IL_021b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0232: Unknown result type (might be due to invalid IL or missing references)
		//IL_0237: Unknown result type (might be due to invalid IL or missing references)
		//IL_0250: Unknown result type (might be due to invalid IL or missing references)
		if (GatherBuddy.Config.HideClippy)
		{
			return;
		}
		float x = ImGui.CalcTextSize(ImU8String.op_Implicit("Can't find something?"), false, -1f).X;
		Vector2 vector = new Vector2(System.Math.Max(200f, x) * ImGuiHelpers.GlobalScale, ImGui.GetFrameHeight());
		Vector2 vector2 = ImGuiHelpers.ScaledVector2(9f, 9f);
		ImGui.SetCursorPos(ImGui.GetWindowSize() - vector - vector2);
		using ImRaii.IEndObject endObject = ImRaii.Child("##clippyChild", vector, border: false, (ImGuiWindowFlags)171);
		if (!endObject)
		{
			return;
		}
		using ImRaii.Color color = ImRaii.PushColor((ImGuiCol)21, 4288700448u);
		if (ImGui.Button(ImU8String.op_Implicit("Can't find something?"), vector))
		{
			ImGui.OpenPopup(ImU8String.op_Implicit("GatherClippy###ClippyPopup"), (ImGuiPopupFlags)0);
		}
		ImGuiIOPtr iO;
		if (ImGui.IsItemClicked((ImGuiMouseButton)1))
		{
			iO = ImGui.GetIO();
			if (((ImGuiIOPtr)(ref iO)).KeyCtrl)
			{
				iO = ImGui.GetIO();
				if (((ImGuiIOPtr)(ref iO)).KeyShift)
				{
					GatherBuddy.Config.HideClippy = true;
					GatherBuddy.Config.Save();
				}
			}
		}
		ImGuiUtil.HoverTooltip("Click for some help navigating this table.\nControl + Shift + Right-Click to permanently hide this button.", (ImGuiHoveredFlags)0);
		color.Pop();
		Vector2 vector3 = new Vector2(1024f * ImGuiHelpers.GlobalScale, ImGui.GetTextLineHeightWithSpacing() * 13f + 2f * ImGui.GetFrameHeightWithSpacing());
		ImGui.SetNextWindowSize(vector3);
		iO = ImGui.GetIO();
		ImGui.SetNextWindowPos((((ImGuiIOPtr)(ref iO)).DisplaySize - vector3) / 2f);
		using ImRaii.IEndObject endObject2 = ImRaii.Popup("GatherClippy###ClippyPopup", (ImGuiWindowFlags)134217798);
		if (!(!endObject2))
		{
			ImGui.BulletText(ImU8String.op_Implicit("You can use text filters like \"Item Name...\" to only show entries that contain the given string. They are case-insensitive and are not stored for your next session."));
			ImGui.BulletText(ImU8String.op_Implicit("Text filters also support regular expressions, e.g. \"(blue|green)\" matches all entries that contain either blue or green."));
			ImGui.BulletText(ImU8String.op_Implicit("Button filters like \"Next Uptime\", \"Node Type\" or \"Fish Type\" allow you to filter specific types on click."));
			ImGui.BulletText(ImU8String.op_Implicit("Those filters are stored across sessions. For columns with active filters, the filter buttons are tinted red."));
			ImGui.NewLine();
			ImGui.BulletText(ImU8String.op_Implicit("You can click in the blank space of a header to sort the table in this column, ascending or descending. This is signified with a little triangle pointing up or down."));
			ImGui.BulletText(ImU8String.op_Implicit("You can right-click in the blank space of a header to open the table context menu, in which you can hide columns you are not interested in."));
			ImGui.BulletText(ImU8String.op_Implicit("You can resize text columns by dragging the small separation markers of the column. It highlights the line in blue. Size is stored across sessions."));
			ImGui.BulletText(ImU8String.op_Implicit("You can reorder most columns by left-clicking in the blank space, holding the mouse button and dragging them. Ordering is stored across sessions."));
			ImGui.NewLine();
			ImGui.BulletText(ImU8String.op_Implicit("You can right-click item names and a few other columns (like bait and fishing spot) to open further context menus with object-specific options."));
			ImGui.BulletText(ImU8String.op_Implicit("You can also re-order the tabs themselves, though that is not stored across sessions."));
			float num = vector3.Y - ImGui.GetFrameHeight();
			ImGuiStylePtr style = ImGui.GetStyle();
			ImGui.SetCursorPosY(num - ((ImGuiStylePtr)(ref style)).WindowPadding.Y);
			if (ImGui.Button(ImU8String.op_Implicit("Understood"), -Vector2.UnitX))
			{
				ImGui.CloseCurrentPopup();
			}
		}
	}
}
