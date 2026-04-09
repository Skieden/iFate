using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using ElliLib;
using ElliLib.Classes;
using ElliLib.Raii;
using GatherBuddy.AutoGather.Extensions;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Enums;
using GatherBuddy.Gui;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.Structs;
using GatherBuddy.Time;
using Lumina.Excel.Sheets;

namespace GatherBuddy.GatherHelper;

public class GatherWindow : Window
{
	private readonly GatherBuddy _plugin;

	private int _deleteSet = -1;

	private int _deleteItemIdx = -1;

	private bool _deleteAutoGather;

	private AutoGatherList? _deleteListObj;

	private TimeStamp _earliestKeyboardToggle = TimeStamp.Epoch;

	private Vector2 _lastSize = Vector2.Zero;

	private Vector2 _newPosition = Vector2.Zero;

	private readonly List<(IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity)> _data = new List<(IGatherable, ILocation, TimeInterval, uint)>();

	public GatherWindow(GatherBuddy plugin)
		: base("##GatherHelperReborn", (ImGuiWindowFlags)528457, false)
	{
		//IL_009e: Unknown result type (might be due to invalid IL or missing references)
		_plugin = plugin;
		((Window)this).IsOpen = GatherBuddy.Config.ShowGatherWindow;
		((Window)this).RespectCloseHotkey = false;
		((Window)this).Namespace = "GatherHelperReborn";
		WindowSizeConstraints value = default(WindowSizeConstraints);
		((WindowSizeConstraints)(ref value))._002Ector();
		((WindowSizeConstraints)(ref value)).MinimumSize = Vector2.Zero;
		((WindowSizeConstraints)(ref value)).MaximumSize = Vector2.One * 10000f;
		((Window)this).SizeConstraints = value;
	}

	private static void DrawTime(ILocation? loc, TimeInterval time, bool uptimeDependency)
	{
		//IL_0097: Unknown result type (might be due to invalid IL or missing references)
		if (!GatherBuddy.Config.ShowGatherWindowTimers || !ImGui.TableNextColumn() || time.Equals(TimeInterval.Always))
		{
			return;
		}
		bool flag = time.Start <= GatherBuddy.Time.ServerTime;
		uint num = (flag ? ((!uptimeDependency) ? ColorId.AvailableItem.Value() : ColorId.DependentAvailableFish.Value()) : ((!uptimeDependency) ? ColorId.UpcomingItem.Value() : ColorId.DependentUpcomingFish.Value()));
		uint color = num;
		using ImRaii.Color color2 = ImRaii.PushColor((ImGuiCol)0, color);
		ImGui.Text(ImU8String.op_Implicit(TimeInterval.DurationString(flag ? time.End : time.Start, GatherBuddy.Time.ServerTime, shortString: false)));
		color2.Pop();
		CreateTooltip(null, loc, time);
	}

	private static string TooltipText(ILocation? loc, TimeInterval time)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append((loc == null) ? "Unknown Location\nUnknown Territory\nUnknown Aetheryte\n" : $"{loc.Name}\n{loc.Territory.Name}\n{loc.ClosestAetheryte?.Name ?? "No Aetheryte"}\n");
		stringBuilder.Append(time.Equals(TimeInterval.Always) ? "Always Up" : $"{time.Start}\n{time.End}\n{time.DurationString()}\n{TimeInterval.DurationString((time.Start > GatherBuddy.Time.ServerTime) ? time.Start : time.End, GatherBuddy.Time.ServerTime, shortString: false)}");
		return stringBuilder.ToString();
	}

	private static void CreateTooltip(IGatherable? item, ILocation? loc, TimeInterval time)
	{
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_006d: Unknown result type (might be due to invalid IL or missing references)
		if (!ImGui.IsItemHovered())
		{
			return;
		}
		Fish fish = item as Fish;
		if (fish == null)
		{
			ImGui.SetTooltip(ImU8String.op_Implicit(TooltipText(loc, time)));
			return;
		}
		Interface.ExtendedFish extendedFish = Interface.ExtendedFishList.FirstOrDefault((Interface.ExtendedFish f) => f.Data == fish);
		if (extendedFish == null)
		{
			ImGui.SetTooltip(ImU8String.op_Implicit(TooltipText(loc, time)));
			return;
		}
		using (ImRaii.Tooltip())
		{
			ImGui.Text(ImU8String.op_Implicit(TooltipText(loc, time)));
			ImGui.NewLine();
			extendedFish.SetTooltip(loc?.Territory ?? Territory.Invalid, ImGuiHelpers.ScaledVector2(40f, 40f), ImGuiHelpers.ScaledVector2(20f, 20f), ImGuiHelpers.ScaledVector2(30f, 30f), printName: false);
		}
	}

	private static bool HasPredatorTimerIssue(IGatherable item)
	{
		if (!(item is Fish fish) || fish.Predators.Length == 0)
		{
			return false;
		}
		(Fish, int)[] predators = fish.Predators;
		for (int i = 0; i < predators.Length; i++)
		{
			if (CheckRestrictions(predators[i].Item1, fish))
			{
				return true;
			}
		}
		return false;
		static bool CheckRestrictions(Fish predator, Fish target)
		{
			if (predator.FishRestrictions.HasFlag(FishRestrictions.Time))
			{
				if (!target.FishRestrictions.HasFlag(FishRestrictions.Time))
				{
					return true;
				}
				if (!predator.Interval.Contains(target.Interval))
				{
					return true;
				}
			}
			if (predator.FishRestrictions.HasFlag(FishRestrictions.Weather))
			{
				if (!target.FishRestrictions.HasFlag(FishRestrictions.Weather))
				{
					return true;
				}
				if (predator.CurrentWeather.Length != 0 && target.CurrentWeather.Any((global::GatherBuddy.Structs.Weather w) => !MemoryExtensions.Contains(predator.CurrentWeather, w, null)))
				{
					return true;
				}
				if (predator.PreviousWeather.Length != 0 && target.PreviousWeather.Any((global::GatherBuddy.Structs.Weather w) => !MemoryExtensions.Contains(predator.PreviousWeather, w, null)))
				{
					return true;
				}
			}
			return false;
		}
	}

	private void DrawItem(IGatherable item, ILocation loc, TimeInterval time, uint quantity)
	{
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Unknown result type (might be due to invalid IL or missing references)
		//IL_0087: Unknown result type (might be due to invalid IL or missing references)
		//IL_009a: Unknown result type (might be due to invalid IL or missing references)
		//IL_016f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0174: Unknown result type (might be due to invalid IL or missing references)
		//IL_0182: Unknown result type (might be due to invalid IL or missing references)
		//IL_019a: Unknown result type (might be due to invalid IL or missing references)
		if (GatherBuddy.Config.ShowGatherWindowOnlyAvailable && time.Start > GatherBuddy.Time.ServerTime)
		{
			return;
		}
		int totalCount = item.GetTotalCount();
		if (quantity != 0 && totalCount >= quantity && GatherBuddy.Config.HideGatherWindowCompletedItems)
		{
			return;
		}
		bool uptimeDependency = HasPredatorTimerIssue(item);
		if (ImGui.TableNextColumn())
		{
			ImGuiStylePtr style = ImGui.GetStyle();
			using (ImRaii.PushStyle((ImGuiStyleVar)13, ((ImGuiStylePtr)(ref style)).ItemSpacing / 2f))
			{
				TextureCache defaultStorage = Icons.DefaultStorage;
				Item itemData = item.ItemData;
				if (defaultStorage.TryLoadIcon(((Item)(ref itemData)).Icon, out IDalamudTextureWrap wrap))
				{
					ImGuiUtil.HoverIcon(wrap.Handle, wrap.Size, new Vector2(ImGui.GetTextLineHeight()));
				}
				else
				{
					ImGui.Dummy(new Vector2(ImGui.GetTextLineHeight()));
				}
				ImGui.SameLine();
				ColorId color = ((time == TimeInterval.Always) ? ColorId.GatherWindowText : ((time.Start > GatherBuddy.Time.ServerTime) ? ColorId.GatherWindowUpcoming : ColorId.GatherWindowAvailable));
				if (quantity != 0 && totalCount >= quantity)
				{
					color = ColorId.DisabledText;
				}
				using ImRaii.Color color2 = ImRaii.PushColor((ImGuiCol)0, color.Value());
				string text = ((quantity != 0) ? $" ({totalCount}/{quantity})" : "");
				ImU8String val = new ImU8String(0, 2);
				((ImU8String)(ref val)).AppendFormatted<string>(item.Name[GatherBuddy.Language]);
				((ImU8String)(ref val)).AppendFormatted<string>(text);
				if (ImGui.Selectable(val, false, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					if (_plugin.Executor.LastItem != item)
					{
						_plugin.Executor.GatherItem(item);
					}
					else if (item is Gatherable)
					{
						_plugin.Executor.GatherItemByName("next");
					}
					else
					{
						_plugin.Executor.GatherFishByName("next");
					}
				}
				bool flag = ImGui.IsItemClicked((ImGuiMouseButton)1);
				color2.Pop();
				CreateTooltip(item, loc, time);
				if (flag && Dalamud.Keys[(VirtualKey)18])
				{
					if (quantity != 0)
					{
						foreach (AutoGatherList list in _plugin.AutoGatherListsManager.Lists)
						{
							if (list.Enabled && list.Items.IndexOf(item) >= 0)
							{
								_plugin.AutoGatherListsManager.ChangeEnabled(list, item, enabled: false);
								break;
							}
						}
					}
				}
				else if (flag && global::GatherBuddy.Plugin.Functions.CheckModifier(GatherBuddy.Config.GatherWindowDeleteModifier, noKey: false))
				{
					if (quantity != 0)
					{
						foreach (AutoGatherList list2 in _plugin.AutoGatherListsManager.Lists)
						{
							if (list2.Enabled)
							{
								int num = list2.Items.IndexOf(item);
								if (num >= 0)
								{
									_deleteListObj = list2;
									_deleteItemIdx = num;
									_deleteAutoGather = true;
									break;
								}
							}
						}
					}
					else
					{
						for (int i = 0; i < _plugin.GatherWindowManager.Presets.Count; i++)
						{
							GatherWindowPreset gatherWindowPreset = _plugin.GatherWindowManager.Presets[i];
							if (gatherWindowPreset.Enabled)
							{
								int num2 = gatherWindowPreset.Items.IndexOf(item);
								if (num2 >= 0)
								{
									_deleteSet = i;
									_deleteItemIdx = num2;
									_deleteAutoGather = false;
									break;
								}
							}
						}
					}
				}
				else
				{
					Interface.CreateGatherWindowContextMenu(item, flag);
				}
			}
		}
		DrawTime(loc, time, uptimeDependency);
	}

	private void DeleteItem()
	{
		if (_deleteItemIdx >= 0)
		{
			if (_deleteAutoGather && _deleteListObj != null)
			{
				_plugin.AutoGatherListsManager.RemoveItem(_deleteListObj, _deleteItemIdx);
				_deleteListObj = null;
			}
			else if (!_deleteAutoGather && _deleteSet >= 0)
			{
				GatherWindowPreset preset = _plugin.GatherWindowManager.Presets[_deleteSet];
				_plugin.GatherWindowManager.RemoveItem(preset, _deleteItemIdx);
				_deleteSet = -1;
			}
			_deleteItemIdx = -1;
		}
	}

	private void CheckHotkeys()
	{
		if (!(_earliestKeyboardToggle > GatherBuddy.Time.ServerTime) && global::GatherBuddy.Plugin.Functions.CheckKeyState(GatherBuddy.Config.GatherWindowHotkey, noKey: false))
		{
			_earliestKeyboardToggle = GatherBuddy.Time.ServerTime.AddMilliseconds(500L);
			GatherBuddy.Config.ShowGatherWindow = !GatherBuddy.Config.ShowGatherWindow;
			GatherBuddy.Config.Save();
		}
	}

	private static bool CheckHoldKey()
	{
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		if (!GatherBuddy.Config.OnlyShowGatherWindowHoldingKey || (int)GatherBuddy.Config.GatherWindowHoldKey == 0)
		{
			return false;
		}
		return !Dalamud.Keys[GatherBuddy.Config.GatherWindowHoldKey];
	}

	private static bool CheckDuty()
	{
		if (GatherBuddy.Config.HideGatherWindowInDuty)
		{
			return global::GatherBuddy.Plugin.Functions.BoundByDuty();
		}
		return false;
	}

	private bool CheckAvailable()
	{
		_data.Clear();
		IEnumerable<(IGatherable, ILocation, TimeInterval, uint)> enumerable = (from x in _plugin.AutoGatherListsManager.ActiveItems.Select<(IGatherable, uint), (IGatherable, uint)>(((IGatherable Item, uint Quantity) x) => (Item: x.Item, Quantity: x.Quantity)).Concat<(IGatherable, uint)>(_plugin.GatherWindowManager.ActiveItems.Select((IGatherable i) => (Item: i, Quantity: 0u)))
			group x by x.Item).Select(delegate(IGrouping<IGatherable, (IGatherable Item, uint Quantity)> g)
		{
			var (item, item2) = GatherBuddy.UptimeManager.BestLocation(g.Key);
			return (Key: g.Key, loc: item, time: item2, (uint)g.Sum(((IGatherable Item, uint Quantity) x) => x.Quantity));
		});
		if (GatherBuddy.Config.SortGatherWindowByUptime)
		{
			enumerable = enumerable.OrderBy<(IGatherable, ILocation, TimeInterval, uint), TimeInterval>(((IGatherable Key, ILocation loc, TimeInterval time, uint) i) => i.time, Comparer<TimeInterval>.Create((TimeInterval x, TimeInterval y) => x.Compare(y)));
		}
		_data.AddRange(enumerable);
		if (_data.Count != 0)
		{
			if (GatherBuddy.Config.ShowGatherWindowOnlyAvailable)
			{
				return _data.All<(IGatherable, ILocation, TimeInterval, uint)>(((IGatherable Item, ILocation Location, TimeInterval Uptime, uint Quantity) f) => f.Uptime.Start > GatherBuddy.Time.ServerTime);
			}
			return false;
		}
		return true;
	}

	public override void PreOpenCheck()
	{
		CheckHotkeys();
		((Window)this).IsOpen = GatherBuddy.Config.ShowGatherWindow;
	}

	public override bool DrawConditions()
	{
		if (!CheckHoldKey() && !CheckDuty() && !CheckAvailable())
		{
			return Dalamud.ClientState.IsLoggedIn;
		}
		return false;
	}

	public override void PreDraw()
	{
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		ImGui.PushStyleColor((ImGuiCol)2, ColorId.GatherWindowBackground.Value());
		ImGui.PushStyleVar((ImGuiStyleVar)1, Vector2.One * 2f * ImGuiHelpers.GlobalScale);
		if (GatherBuddy.Config.LockGatherWindow)
		{
			((Window)this).Flags = (ImGuiWindowFlags)(((Window)this).Flags | 4);
		}
		else
		{
			((Window)this).Flags = (ImGuiWindowFlags)(((Window)this).Flags & -5);
		}
		if (_newPosition.Y != 0f)
		{
			ImGui.SetNextWindowPos(_newPosition);
			_newPosition = Vector2.Zero;
		}
	}

	public override void PostDraw()
	{
		DeleteItem();
		ImGui.PopStyleVar();
		ImGui.PopStyleColor();
	}

	private void CheckAnchorPosition()
	{
		if (GatherBuddy.Config.GatherWindowBottomAnchor)
		{
			if (_lastSize.X < 50f * ImGuiHelpers.GlobalScale)
			{
				_lastSize = ImGui.GetWindowSize();
			}
			Vector2 windowSize = ImGui.GetWindowSize();
			if (!(_lastSize == windowSize))
			{
				_newPosition = ImGui.GetWindowPos();
				_newPosition.Y += _lastSize.Y - windowSize.Y;
				_lastSize = windowSize;
			}
		}
	}

	public override void Draw()
	{
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		uint color = (GatherBuddy.AutoGather.Enabled ? ColorId.GatherWindowAvailable.Value() : ColorId.GatherWindowText.Value());
		using ImRaii.Color color2 = ImRaii.PushColor((ImGuiCol)0, color);
		ImU8String val = new ImU8String(29, 1);
		((ImU8String)(ref val)).AppendLiteral("Auto-Gather: ");
		((ImU8String)(ref val)).AppendFormatted<string>(GatherBuddy.AutoGather.AutoStatus);
		((ImU8String)(ref val)).AppendLiteral("###toggle-button");
		if (ImGui.Selectable(val, false, (ImGuiSelectableFlags)0, default(Vector2)))
		{
			GatherBuddy.AutoGather.Enabled = !GatherBuddy.AutoGather.Enabled;
		}
		if (ImGui.IsItemClicked((ImGuiMouseButton)1))
		{
			((Window)_plugin.Interface).Toggle();
		}
		color2.Pop();
		ImGuiUtil.HoverTooltip("Click to enable/disable auto-gather. Right click to toggle interface", (ImGuiHoveredFlags)0);
		using ImRaii.IEndObject endObject = ImRaii.Table("##table", (!GatherBuddy.Config.ShowGatherWindowTimers) ? 1 : 2);
		if (!endObject)
		{
			return;
		}
		foreach (var (item, loc, time, quantity) in _data)
		{
			DrawItem(item, loc, time, quantity);
		}
		CheckAnchorPosition();
	}
}
