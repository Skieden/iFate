using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using ElliLib;
using ElliLib.Classes;
using ElliLib.Raii;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Enums;
using GatherBuddy.SeFunctions;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace GatherBuddy.Spearfishing;

public class SpearfishingHelper : Window
{
	public readonly Dictionary<uint, FishingSpot> SpearfishingSpots;

	private FishingSpot? _currentSpot;

	private bool _isOpen;

	private const ImGuiWindowFlags WindowFlags = (ImGuiWindowFlags)791275;

	private float _uiScale = 1f;

	private Vector2 _uiPos = Vector2.Zero;

	private Vector2 _uiSize = Vector2.Zero;

	private unsafe SpearfishWindow* _addon = null;

	private Vector2 _listSizeText = Vector2.Zero;

	private Vector2 _listSizeIcons = Vector2.Zero;

	private const float _iconSize = 30f;

	private Vector2 ListSize => ImGuiHelpers.GlobalScale * (GatherBuddy.Config.ShowSpearfishListIconsAsText ? _listSizeText : _listSizeIcons);

	public unsafe SpearfishingHelper(GameData gameData)
		: base("SpearfishingHelper", (ImGuiWindowFlags)791275, true)
	{
		//IL_00e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ee: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0101: Unknown result type (might be due to invalid IL or missing references)
		ExcelSheet<GatheringPoint> excelSheet = Dalamud.GameData.GetExcelSheet<GatheringPoint>((ClientLanguage?)null, (string)null);
		FrozenDictionary<uint, FishingSpot> frozenDictionary = gameData.FishingSpots.Values.Where((FishingSpot fs) => fs.Spearfishing).ToFrozenDictionary(delegate(FishingSpot fs)
		{
			//IL_0009: Unknown result type (might be due to invalid IL or missing references)
			//IL_000e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0011: Unknown result type (might be due to invalid IL or missing references)
			//IL_0016: Unknown result type (might be due to invalid IL or missing references)
			SpearfishingNotebook value2 = fs.SpearfishingSpotData.Value;
			return ((SpearfishingNotebook)(ref value2)).GatheringPointBase.RowId;
		}, (FishingSpot fs) => fs);
		SpearfishingSpots = new Dictionary<uint, FishingSpot>(frozenDictionary.Count);
		Enumerator<GatheringPoint> enumerator = excelSheet.GetEnumerator();
		try
		{
			while (enumerator.MoveNext())
			{
				GatheringPoint current = enumerator.Current;
				if (frozenDictionary.TryGetValue(((GatheringPoint)(ref current)).GatheringPointBase.RowId, out var value))
				{
					SpearfishingSpots.Add(((GatheringPoint)(ref current)).RowId, value);
				}
			}
		}
		finally
		{
			((IDisposable)enumerator/*cast due to .constrained prefix*/).Dispose();
		}
		((Window)this).IsOpen = GatherBuddy.Config.ShowSpearfishHelper;
		((Window)this).RespectCloseHotkey = false;
		((Window)this).Namespace = "SpearfishingHelper";
	}

	private FishingSpot? GetTargetFishingSpot()
	{
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Invalid comparison between Unknown and I4
		if (Dalamud.Targets.Target == null)
		{
			return null;
		}
		if ((int)Dalamud.Targets.Target.ObjectKind != 6)
		{
			return null;
		}
		uint baseId = Dalamud.Targets.Target.BaseId;
		return SpearfishingSpots.GetValueOrDefault(baseId);
	}

	private static string Identify(FishingSpot? spot, SpearfishWindow.Info info)
	{
		if (spot == null)
		{
			return "Unknown Fish";
		}
		List<Fish> list = spot.Items.Where((Fish f) => (f.Speed == info.Speed || f.Speed == SpearfishSpeed.Unknown) && (f.Size == info.Size || f.Size == SpearfishSize.Unknown)).ToList();
		if (list.Count != 0)
		{
			return string.Join("\n", list.Select((Fish f) => f.Name[GatherBuddy.Language]));
		}
		return "Unknown Fish";
	}

	private unsafe void DrawFish(FishingSpot? spot, SpearfishWindow.Info info, AtkResNode* node, AtkResNode* fishLines, int idx)
	{
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0090: Unknown result type (might be due to invalid IL or missing references)
		//IL_0095: Unknown result type (might be due to invalid IL or missing references)
		//IL_0143: Unknown result type (might be due to invalid IL or missing references)
		if (info.Available)
		{
			string text = Identify(spot, info);
			Vector2 vector = ImGui.CalcTextSize(ImU8String.op_Implicit(text), false, -1f);
			float y2;
			float x;
			if (!GatherBuddy.Config.FixNamesOnPosition)
			{
				float num = ((AtkResNode)node).X * _uiScale + (float)(int)((AtkResNode)node).Width * ((AtkResNode)node).ScaleX * _uiScale / 2f - vector.X / 2f;
				float num2 = (((AtkResNode)node).Y + ((AtkResNode)fishLines).Y + (float)(int)((AtkResNode)node).Height / 2f) * _uiScale;
				float y = vector.Y;
				ImGuiStylePtr style = ImGui.GetStyle();
				float num3 = num2 - (y + ((ImGuiStylePtr)(ref style)).FramePadding.Y) / 2f;
				y2 = num3;
				x = num;
			}
			else
			{
				float num4 = _uiSize.X * (float)(int)GatherBuddy.Config.FixNamesPercentage / 100f;
				float num3 = (((AtkResNode)fishLines).Y + (float)(((AtkResNode)fishLines).Height * idx) / 7f) * _uiScale - ImGui.GetFrameHeight() / 2f;
				y2 = num3;
				x = num4;
			}
			ImGui.SetCursorPos(new Vector2(x, y2));
			ImGuiUtil.DrawTextButton(text, Vector2.Zero, ColorId.SpearfishHelperBackgroundFish.Value(), ColorId.SpearfishHelperTextFish.Value());
			if (GatherBuddy.Config.ShowSpearfishSpeed)
			{
				ImGui.SameLine();
				ImGui.Text(ImU8String.op_Implicit(info.Speed.ToName()));
			}
		}
	}

	private void DrawList()
	{
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_0149: Unknown result type (might be due to invalid IL or missing references)
		//IL_0199: Unknown result type (might be due to invalid IL or missing references)
		//IL_019e: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b2: Unknown result type (might be due to invalid IL or missing references)
		//IL_017a: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ee: Unknown result type (might be due to invalid IL or missing references)
		if (!GatherBuddy.Config.ShowAvailableSpearfish || _currentSpot == null || _currentSpot.Items.Length == 0)
		{
			return;
		}
		ImGui.SetCursorPos(_uiSize * Vector2.UnitX);
		using (ImRaii.PushColor((ImGuiCol)3, ColorId.SpearfishHelperBackgroundList.Value()))
		{
			using (ImRaii.PushStyle((ImGuiStyleVar)6, 5f * ImGuiHelpers.GlobalScale))
			{
				using ImRaii.IEndObject endObject = ImRaii.Child("##ListChild", ListSize, border: true, (ImGuiWindowFlags)8);
				if (!endObject)
				{
					return;
				}
				Vector2 vector = ImGuiHelpers.ScaledVector2(30f, 30f);
				Fish[] items = _currentSpot.Items;
				IDalamudTextureWrap val = default(IDalamudTextureWrap);
				Exception ex = default(Exception);
				IDalamudTextureWrap val2 = default(IDalamudTextureWrap);
				foreach (Fish fish in items)
				{
					string text = fish.Name[GatherBuddy.Language];
					if (GatherBuddy.Config.ShowSpearfishListIconsAsText)
					{
						text = $"{text} ({fish.Size.ToName()} and {fish.Speed.ToName()})";
					}
					else
					{
						if (Icons.FromSpeed(fish.Speed).TryGetWrap(ref val, ref ex))
						{
							ImGui.Image(val.Handle, vector);
						}
						else
						{
							ImGui.Dummy(vector);
						}
						ImGui.SameLine();
						if (Icons.FromSize(fish.Size).TryGetWrap(ref val2, ref ex))
						{
							ImGui.Image(val2.Handle, vector);
						}
						else
						{
							ImGui.Dummy(vector);
						}
						ImGui.SameLine();
					}
					TextureCache defaultStorage = Icons.DefaultStorage;
					Item itemData = fish.ItemData;
					if (defaultStorage.TryLoadIcon(((Item)(ref itemData)).Icon, out IDalamudTextureWrap wrap))
					{
						ImGui.Image(wrap.Handle, vector);
					}
					else
					{
						ImGui.Dummy(vector);
					}
					Vector2 cursorPos = ImGui.GetCursorPos();
					ImGui.SameLine();
					ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (vector.Y - ImGui.GetTextLineHeight()) / 2f);
					ImGui.Text(ImU8String.op_Implicit(text));
					ImGui.SetCursorPos(cursorPos);
				}
			}
		}
	}

	private unsafe void DrawFishOverlay()
	{
		if (GatherBuddy.Config.ShowSpearfishNames)
		{
			DrawFish(_currentSpot, _addon->Fish1, _addon->Fish1Node, _addon->FishLines, 5);
			DrawFish(_currentSpot, _addon->Fish2, _addon->Fish2Node, _addon->FishLines, 3);
			DrawFish(_currentSpot, _addon->Fish3, _addon->Fish3Node, _addon->FishLines, 1);
		}
	}

	private unsafe void DrawFishCenterLine()
	{
		//IL_006f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0074: Unknown result type (might be due to invalid IL or missing references)
		if (GatherBuddy.Config.ShowSpearfishCenterLine)
		{
			Vector2 vector = _uiPos + new Vector2(_uiSize.X / 2f, ((AtkResNode)_addon->FishLines).Y * _uiScale);
			Vector2 vector2 = vector + new Vector2(0f, (float)(int)((AtkResNode)_addon->FishLines).Height * _uiScale);
			ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
			((ImDrawListPtr)(ref windowDrawList)).AddLine(vector, vector2, ColorId.SpearfishHelperCenterLine.Value(), 3f * ImGuiHelpers.GlobalScale);
		}
	}

	private void ComputeListSize()
	{
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		if (_currentSpot == null)
		{
			_listSizeIcons = Vector2.Zero;
			_listSizeText = Vector2.Zero;
			return;
		}
		ImGuiStylePtr style = ImGui.GetStyle();
		Vector2 vector = ((ImGuiStylePtr)(ref style)).WindowPadding / ImGuiHelpers.GlobalScale;
		style = ImGui.GetStyle();
		Vector2 vector2 = ((ImGuiStylePtr)(ref style)).ItemSpacing / ImGuiHelpers.GlobalScale;
		float y = vector.Y * 1.5f + (vector2.Y + 30f) * (float)_currentSpot.Items.Length;
		float x = vector.X * 2f + (vector2.X + 30f) * 3f + _currentSpot.Items.Max((Fish i) => ImGui.CalcTextSize(ImU8String.op_Implicit(i.Name[GatherBuddy.Language]), false, -1f).X) / ImGuiHelpers.GlobalScale;
		float x2 = vector.X * 2f + vector2.X + 30f + _currentSpot.Items.Max(delegate(Fish i)
		{
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			//IL_006b: Unknown result type (might be due to invalid IL or missing references)
			ImU8String val = default(ImU8String);
			((ImU8String)(ref val))._002Ector(8, 3);
			((ImU8String)(ref val)).AppendFormatted<string>(i.Name[GatherBuddy.Language]);
			((ImU8String)(ref val)).AppendLiteral(" (");
			((ImU8String)(ref val)).AppendFormatted<string>(i.Size.ToName());
			((ImU8String)(ref val)).AppendLiteral(" and ");
			((ImU8String)(ref val)).AppendFormatted<string>(i.Speed.ToName());
			((ImU8String)(ref val)).AppendLiteral(")");
			return ImGui.CalcTextSize(val, false, -1f).X;
		}) / ImGuiHelpers.GlobalScale;
		_listSizeIcons = new Vector2(x, y);
		_listSizeText = new Vector2(x2, y);
	}

	public unsafe override bool DrawConditions()
	{
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		bool isOpen = _isOpen;
		_addon = (SpearfishWindow*)Dalamud.GameGui.GetAddonByName("SpearFishing", 1).Address;
		_isOpen = _addon != null && ((AtkUnitBase)(&_addon->Base)).WindowNode != null;
		if (!_isOpen)
		{
			return false;
		}
		if (_isOpen != isOpen)
		{
			_currentSpot = GetTargetFishingSpot();
			ComputeListSize();
		}
		if (!GatherBuddy.Config.ShowSpearfishNames && !GatherBuddy.Config.ShowSpearfishCenterLine)
		{
			if (GatherBuddy.Config.ShowAvailableSpearfish && _currentSpot != null)
			{
				return _currentSpot.Items.Length != 0;
			}
			return false;
		}
		return true;
	}

	public override void PreOpenCheck()
	{
		((Window)this).IsOpen = GatherBuddy.Config.ShowSpearfishHelper;
	}

	public unsafe override void PreDraw()
	{
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		_uiScale = ((AtkUnitBase)(&_addon->Base)).Scale;
		_uiPos = new Vector2(((AtkUnitBase)(&_addon->Base)).X, ((AtkUnitBase)(&_addon->Base)).Y);
		_uiSize = new Vector2((float)(int)((AtkResNode)(&((AtkComponentNode)((AtkUnitBase)(&_addon->Base)).WindowNode).AtkResNode)).Width * _uiScale, (float)(int)((AtkResNode)(&((AtkComponentNode)((AtkUnitBase)(&_addon->Base)).WindowNode).AtkResNode)).Height * _uiScale);
		((Window)this).Position = _uiPos;
		WindowSizeConstraints value = default(WindowSizeConstraints);
		((WindowSizeConstraints)(ref value))._002Ector();
		((WindowSizeConstraints)(ref value)).MinimumSize = _uiSize;
		((WindowSizeConstraints)(ref value)).MaximumSize = Vector2.One * 10000f;
		((Window)this).SizeConstraints = value;
	}

	public override void Draw()
	{
		DrawFishOverlay();
		DrawFishCenterLine();
		DrawList();
	}
}
